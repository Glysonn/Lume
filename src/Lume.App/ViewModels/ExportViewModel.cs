using System.Diagnostics;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lume.Core.Epub;
using Lume.Core.Model;
using Lume.Core.Reading;

namespace Lume.App.ViewModels;

public sealed partial class ExportViewModel : ObservableObject
{
    private readonly MainViewModel _main;
    private readonly Book _book;

    public ExportViewModel(MainViewModel main, Book book)
    {
        _main = main;
        _book = book;
        Cover = book.Cover is { } c && c.MediaType != "image/svg+xml" ? new Bitmap(new MemoryStream(c.Data)) : null;
        _folder = main.Store.LoadSettings().LastExportFolder ?? "Você escolhe ao salvar";
        var chapters = book.Chapters.Count(c => c.Blocks.Any(book.IsVisible));
        _kindleEmail = main.Store.LoadSettings().KindleEmail ?? "";
        FileSummary = "EPUB · " + (chapters == 1 ? "1 capítulo" : $"{chapters} capítulos");
    }

    public string Title => _book.Metadata.Title;
    public string Authors => string.Join(", ", _book.Metadata.Authors);
    public Bitmap? Cover { get; }
    public string FileSummary { get; }

    [ObservableProperty] private string _folder;
    [ObservableProperty] private string _result = "Ainda não salvo.";
    [ObservableProperty] private string _detail = "O livro é conferido assim que for salvo.";
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(OpenFolderCommand), nameof(GmailCommand), nameof(MailAppCommand))]
    private string? _savedPath;
    [ObservableProperty] private bool _showKindle;
    [ObservableProperty] private string _kindleEmail;
    [ObservableProperty] private string _kindleNote = "Salve o livro primeiro: ele é o arquivo que vai no anexo.";

    [RelayCommand]
    private async Task SaveAs()
    {
        var name = string.Concat(Title.Split(Path.GetInvalidFileNameChars())).Trim();
        if (name.Length == 0) name = "livro";
        var source = _main.MetadataOnlySource;
        // editando um EPUB pronto, o padrão é salvar uma cópia
        if (source is not null) name = Path.GetFileNameWithoutExtension(source) + " - cópia";
        var settings = _main.Store.LoadSettings();
        if (await _main.Dialogs.SaveEpub(name + ".epub", settings.LastExportFolder) is not { } path) return;
        try
        {
            Result = "Salvando…";
            var coverChanged = _main.CoverChanged;
            await Task.Run(() =>
            {
                if (source is null) EpubWriter.Write(_book, path);
                else EpubMetadataEditor.Save(source, path, _book.Metadata,
                    !coverChanged ? EpubMetadataEditor.CoverAction.Keep : _book.Cover is null ? EpubMetadataEditor.CoverAction.Remove : EpubMetadataEditor.CoverAction.Replace, _book.Cover);
            });
            var problems = await Task.Run(() => EpubValidator.Validate(path));
            Result = problems.Count == 0 ? "Nenhum erro encontrado." : $"Salvo, mas há {problems.Count} problema(s).";
            Detail = problems.Count == 0 ? "Conferência do Lume: estrutura, sumário e ligações internas estão certos." : string.Join("\n", problems.Take(6));
            SavedPath = path;
            KindleNote = "O e-mail abre já endereçado. Arraste para dentro dele o arquivo que aparece selecionado na pasta e envie.";
            Folder = Path.GetDirectoryName(path)!;
            settings.LastExportFolder = Folder;
            _main.Store.SaveSettings(settings);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or InvalidDataException)
        {
            Result = "Não consegui salvar.";
            Detail = ex.Message;
        }
    }

    private bool HasSaved() => SavedPath is not null;

    [RelayCommand(CanExecute = nameof(HasSaved))]
    private void OpenFolder()
    {
        var folder = Path.GetDirectoryName(SavedPath)!;
        if (OperatingSystem.IsWindows()) Process.Start("explorer.exe", $"/select,\"{SavedPath}\"");
        else Process.Start("open", ["-R", SavedPath!]);
    }

    [RelayCommand] private void SendToKindle() => ShowKindle = !ShowKindle;

    [RelayCommand(CanExecute = nameof(HasSaved))]
    private void Gmail() => Draft(KindleMail.Gmail(KindleEmail.Trim(), Title), KindleMail.GmailLimit);

    [RelayCommand(CanExecute = nameof(HasSaved))]
    private void MailApp() => Draft(KindleMail.MailTo(KindleEmail.Trim(), Title), long.MaxValue);

    [RelayCommand]
    private void KindleSite() => Browse("https://www.amazon.com/sendtokindle");

    private void Draft(string link, long limit)
    {
        if (!KindleMail.IsAddress(KindleEmail.Trim()))
        {
            KindleNote = "Confira o e-mail do Kindle. Ele se parece com nome@kindle.com.";
            return;
        }
        if (new FileInfo(SavedPath!).Length > limit)
        {
            KindleNote = "O arquivo passa de 25 MB, o limite de anexo do Gmail. Use a página da Amazon.";
            return;
        }
        var settings = _main.Store.LoadSettings();
        settings.KindleEmail = KindleEmail.Trim();
        _main.Store.SaveSettings(settings);
        // primeiro a pasta, depois o e-mail, para o rascunho ficar na frente
        OpenFolder();
        Browse(link);
        KindleNote = "Arraste o arquivo selecionado na pasta para dentro do e-mail e envie. O Lume não envia nada sozinho.";
    }

    private void Browse(string link)
    {
        try { Process.Start(new ProcessStartInfo(link) { UseShellExecute = true }); }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or FileNotFoundException)
        {
            KindleNote = "Não consegui abrir: nenhum programa deste computador aceita esse tipo de link.";
        }
    }
}
