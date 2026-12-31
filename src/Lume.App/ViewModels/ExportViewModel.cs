using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Net.Mail;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lume.App.Services;
using Lume.Core.Epub;
using Lume.Core.Library;
using Lume.Core.Model;
using Lume.Core.Projects;
using Lume.Core.Reading;

namespace Lume.App.ViewModels;

public sealed partial class ExportViewModel : ObservableObject
{
    private readonly MainViewModel _main;
    private readonly Book _book;

    public ExportViewModel(MainViewModel main, Book book, bool kindle)
    {
        IsKindle = kindle;
        _main = main;
        _book = book;
        var settings = main.Store.LoadSettings();
        _folder = settings.LastExportFolder ?? "Você escolhe ao salvar";
        var chapters = book.Chapters.Count(c => c.Blocks.Any(book.IsVisible));
        FileSummary = "EPUB · " + (chapters == 1 ? "1 capítulo" : $"{chapters} capítulos");
        foreach (var device in settings.Kindles) Kindles.Add(device);
        _selectedKindle = Kindles.FirstOrDefault();
        _gmailAddress = settings.GmailAddress ?? "";
        _hasPassword = Secrets.Unprotect(settings.GmailSecret) is not null;

        // já salvo, ou um EPUB sem mudanças: dá para mandar o arquivo de onde veio, se ainda for o mesmo
        var ready = main.LastSavedPath ?? (main.ProjectPath is null && Unchanged(CameFrom) ? CameFrom : null);
        if (ready is not null && File.Exists(ready))
        {
            _savedPath = ready;
            _folder = Path.GetDirectoryName(ready)!;
            _result = main.LastSavedPath is null ? "Nada mudou neste livro." : "Já salvo.";
            _detail = ready;
        }
    }

    public string Title => _book.Metadata.Title;
    public string Authors => string.Join(", ", _book.Metadata.Authors);
    public string FileSummary { get; }
    public bool IsEpub => _main.EpubSource is not null;
    public bool IsNewBook => !IsEpub;
    /// <summary>O EPUB de onde o livro veio, se ainda existir. Só nele dá para salvar por cima.</summary>
    private string? CameFrom
    {
        get
        {
            var path = _main.Current is { } book ? book.Info.SourcePath : _main.EpubSource;
            return IsEpub && path is not null && path.EndsWith(".epub", StringComparison.OrdinalIgnoreCase) && File.Exists(path) ? path : null;
        }
    }
    public bool CanOverwrite => CameFrom is not null;

    /// <summary>O arquivo de fora ainda é o que o Lume conhece?</summary>
    private bool Unchanged(string? path)
    {
        if (path is null) return false;
        if (_main.Current is not { } book) return true;
        try
        {
            var hash = BookLibrary.Hash(path);
            var info = _main.Library.List().FirstOrDefault(b => b.Folder == book.Folder)?.Info ?? book.Info;
            return info.Hash == hash || info.OtherHashes.Contains(hash);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }
    public bool IsKindle { get; }
    public bool IsSave => !IsKindle;
    public bool NeedsSave => SavedPath is null;
    public bool CanSendDirectly => Secrets.Available;

    [ObservableProperty] private string _folder;
    [ObservableProperty] private string _result = "Ainda não salvo.";
    [ObservableProperty] private string _detail = "O livro é conferido assim que for salvo.";
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(OpenFolderCommand), nameof(GmailCommand), nameof(MailAppCommand), nameof(SendCommand))]
    [NotifyPropertyChangedFor(nameof(NeedsSave))]
    private string? _savedPath;
    [ObservableProperty] private string _kindleNote = "";

    [RelayCommand]
    private async Task SaveAs()
    {
        var source = _main.EpubSource;
        var name = string.Concat(Title.Split(Path.GetInvalidFileNameChars())).Trim();
        if (name.Length == 0) name = "livro";
        // editando um EPUB pronto, o padrão é salvar uma cópia
        if (source is not null) name = (CameFrom is { } from ? Path.GetFileNameWithoutExtension(from) : name) + " - cópia";
        var settings = _main.Store.LoadSettings();
        if (await _main.Dialogs.SaveEpub(name + ".epub", settings.LastExportFolder) is not { } path) return;
        await Save(source, path);
    }

    [RelayCommand]
    private async Task Overwrite()
    {
        if (_main.EpubSource is { } source && CameFrom is { } target) await Save(source, target);
    }

    private async Task Save(string? source, string path)
    {
        try
        {
            if (_main.Library.Contains(path))
            {
                Result = "Não foi possível salvar.";
                Detail = "Essa pasta é da biblioteca do Lume. Escolha outra.";
                return;
            }
            var cameFrom = CameFrom;
            var overwrite = cameFrom is not null && BookLibrary.SamePath(cameFrom, path);
            if (source is not null && !await Confirm(source, cameFrom, overwrite)) return;
            Result = "Salvando…";
            string? backup = null;
            var backups = Path.Combine(_main.Store.Folder, "originais");
            await Task.Run(() =>
            {
                if (source is null) EpubWriter.Write(_book, path);
                else backup = EpubSave.Save(_book, source, path, backups, cameFrom);
                // o arquivo salvo por cima continua sendo o mesmo livro da biblioteca
                if (overwrite && _main.Current is { } entry) _main.Library.SameBookAs(entry, path);
            });
            var problems = await Task.Run(() => EpubValidator.Validate(path));
            Result = problems.Count == 0 ? "Nenhum erro encontrado." : $"Salvo, mas há {problems.Count} problema(s).";
            Detail = problems.Count == 0 ? "Conferência do Lume: estrutura, sumário e ligações internas estão certos." : string.Join("\n", problems.Take(6));
            if (backup is not null) Detail += "\nO original de antes ficou guardado em " + backup;
            SavedPath = path;
            _main.LastSavedPath = path;
            KindleNote = "";
            Folder = Path.GetDirectoryName(path)!;
            var settings = _main.Store.LoadSettings();
            settings.LastExportFolder = Folder;
            _main.Store.SaveSettings(settings);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or InvalidDataException or System.Xml.XmlException)
        {
            Result = "Não foi possível salvar.";
            Detail = ex.Message;
        }
    }

    private async Task<bool> Confirm(string source, string? cameFrom, bool overwrite)
    {
        var changed = await Task.Run(() => EpubSave.TextChanged(_book, source));
        if (!changed && !overwrite) return true;
        var message = changed
            ? "Você mudou o texto ou o estilo, então o Lume vai remontar o livro. Estilos e fontes do arquivo original podem se perder."
              + (_book.ImportWarnings.Count > 0 ? "\n\nTambém não é possível manter:\n• " + string.Join("\n• ", _book.ImportWarnings) : "")
            : "Só a capa e os dados mudam; o texto e a aparência ficam como estão.";
        if (overwrite && !Unchanged(cameFrom)) message += "\n\nO arquivo mudou desde que entrou na biblioteca. O que foi mudado nele por fora não vem junto.";
        if (overwrite) message += "\n\nAntes de gravar por cima, o Lume guarda uma cópia do original.";
        return await _main.Dialogs.Ask(overwrite ? "Salvar por cima do original" : "Salvar uma cópia", message, "Cancelar", "Salvar") == 1;
    }

    private bool HasSaved() => SavedPath is not null;

    [RelayCommand(CanExecute = nameof(HasSaved))]
    private void OpenFolder()
    {
        if (OperatingSystem.IsWindows()) Process.Start("explorer.exe", $"/select,\"{SavedPath}\"");
        else Process.Start("open", ["-R", SavedPath!]);
    }

    // ---- Kindle ----

    public ObservableCollection<KindleDevice> Kindles { get; } = [];
    [ObservableProperty] private KindleDevice? _selectedKindle;
    [ObservableProperty] private string _newName = "";
    [ObservableProperty] private string _newEmail = "";
    [ObservableProperty] private string _gmailAddress;
    [ObservableProperty] private string _gmailPassword = "";
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NeedsPassword))]
    private bool _hasPassword;
    public bool NeedsPassword => !HasPassword;
    public bool HasKindles => Kindles.Count > 0;

    [RelayCommand]
    private void AddKindle()
    {
        var email = NewEmail.Trim();
        if (!KindleMail.IsAddress(email))
        {
            KindleNote = "Confira o e-mail do Kindle. Ele se parece com nome@kindle.com.";
            return;
        }
        var device = new KindleDevice(NewName.Trim().Length == 0 ? email : NewName.Trim(), email);
        foreach (var old in Kindles.Where(k => k.Email == email).ToList()) Kindles.Remove(old);
        Kindles.Add(device);
        SelectedKindle = device;
        NewName = NewEmail = KindleNote = "";
        SaveKindles();
    }

    [RelayCommand]
    private void RemoveKindle()
    {
        if (SelectedKindle is null) return;
        Kindles.Remove(SelectedKindle);
        SelectedKindle = Kindles.FirstOrDefault();
        SaveKindles();
    }

    private void SaveKindles()
    {
        var settings = _main.Store.LoadSettings();
        settings.Kindles = Kindles.ToList();
        _main.Store.SaveSettings(settings);
        OnPropertyChanged(nameof(HasKindles));
    }

    private string? Recipient(long limit)
    {
        if (SelectedKindle is null) KindleNote = "Adicione o seu Kindle primeiro.";
        else if (new FileInfo(SavedPath!).Length > limit) KindleNote = "O arquivo passa de 25 MB, o limite de anexo do Gmail. Use a página da Amazon.";
        else return SelectedKindle.Email;
        return null;
    }

    [RelayCommand(CanExecute = nameof(HasSaved))]
    private void Gmail()
    {
        if (Recipient(KindleMail.GmailLimit) is { } to) Draft(KindleMail.Gmail(to, Title));
    }

    [RelayCommand(CanExecute = nameof(HasSaved))]
    private void MailApp()
    {
        if (Recipient(long.MaxValue) is { } to) Draft(KindleMail.MailTo(to, Title));
    }

    [RelayCommand]
    private void KindleSite() => Browse("https://www.amazon.com/sendtokindle");

    private void Draft(string link)
    {
        // primeiro a pasta, depois o e-mail, para o rascunho ficar na frente
        OpenFolder();
        KindleNote = "Arraste o arquivo selecionado na pasta para dentro do e-mail e envie.";
        Browse(link);
    }

    [RelayCommand]
    private void SavePassword()
    {
        var address = GmailAddress.Trim();
        var password = GmailPassword.Replace(" ", "");
        if (!KindleMail.IsAddress(address) || password.Length != 16)
        {
            KindleNote = "Informe o seu Gmail e a senha de app, que tem 16 letras. Não é a senha da conta.";
            return;
        }
        var settings = _main.Store.LoadSettings();
        settings.GmailAddress = address;
        settings.GmailSecret = Secrets.Protect(password);
        _main.Store.SaveSettings(settings);
        GmailPassword = "";
        HasPassword = true;
        KindleNote = "Guardado. Agora é só clicar em Enviar.";
    }

    [RelayCommand]
    private void ForgetPassword()
    {
        var settings = _main.Store.LoadSettings();
        settings.GmailSecret = null;
        _main.Store.SaveSettings(settings);
        HasPassword = false;
        KindleNote = "Senha apagada deste computador.";
    }

    [RelayCommand(CanExecute = nameof(HasSaved))]
    private async Task Send()
    {
        if (Recipient(KindleMail.GmailLimit) is not { } to) return;
        var settings = _main.Store.LoadSettings();
        if (settings.GmailAddress is not { } from || Secrets.Unprotect(settings.GmailSecret) is not { } password)
        {
            HasPassword = false;
            return;
        }
        KindleNote = "Enviando…";
        try
        {
            await KindleSender.Send(from, password, to, Title, SavedPath!);
            KindleNote = $"Enviado para {SelectedKindle!.Name}. O livro aparece no Kindle em alguns minutos; se a Amazon pedir confirmação, ela chega no seu e-mail.";
        }
        catch (Exception ex) when (ex is SmtpException or IOException or InvalidOperationException or FormatException)
        {
            KindleNote = "Não foi possível enviar. Confira a internet, o Gmail e a senha de app.\n" + ex.Message;
        }
    }

    private void Browse(string link)
    {
        try { Process.Start(new ProcessStartInfo(link) { UseShellExecute = true }); }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or FileNotFoundException)
        {
            KindleNote = "Não foi possível abrir: nenhum programa deste computador aceita esse tipo de link.";
        }
    }
}
