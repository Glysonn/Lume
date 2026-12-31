using System.Diagnostics;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lume.Core.Epub;
using Lume.Core.Model;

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
    [NotifyCanExecuteChangedFor(nameof(OpenFolderCommand))]
    private string? _savedPath;
    [ObservableProperty] private bool _showKindle;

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

    [RelayCommand]
    private void SendToKindle()
    {
        ShowKindle = true;
        Process.Start(new ProcessStartInfo("https://www.amazon.com/sendtokindle") { UseShellExecute = true });
    }
}
