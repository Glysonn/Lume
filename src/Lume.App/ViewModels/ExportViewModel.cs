using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Net.Mail;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lume.App.Services;
using Lume.Core.Epub;
using Lume.Core.Model;
using Lume.Core.Projects;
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
        var settings = main.Store.LoadSettings();
        _folder = settings.LastExportFolder ?? "Você escolhe ao salvar";
        var chapters = book.Chapters.Count(c => c.Blocks.Any(book.IsVisible));
        FileSummary = "EPUB · " + (chapters == 1 ? "1 capítulo" : $"{chapters} capítulos");
        foreach (var kindle in settings.Kindles) Kindles.Add(kindle);
        _selectedKindle = Kindles.FirstOrDefault();
        _gmailAddress = settings.GmailAddress ?? "";
        _hasPassword = Secrets.Unprotect(settings.GmailSecret) is not null;

        // EPUB aberto e sem mudanças: já dá para mandar o próprio arquivo
        if (main.EpubSource is { } source && main.ProjectPath is null)
        {
            _savedPath = source;
            _folder = Path.GetDirectoryName(source)!;
            _result = "Nada mudou neste livro.";
            _detail = "O arquivo original já pode ser enviado ao Kindle.";
        }
    }

    public string Title => _book.Metadata.Title;
    public string Authors => string.Join(", ", _book.Metadata.Authors);
    public Bitmap? Cover { get; }
    public string FileSummary { get; }
    public bool IsEpub => _main.EpubSource is not null;
    public bool IsNewBook => !IsEpub;
    public bool CanSendDirectly => Secrets.Available;

    [ObservableProperty] private string _folder;
    [ObservableProperty] private string _result = "Ainda não salvo.";
    [ObservableProperty] private string _detail = "O livro é conferido assim que for salvo.";
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(OpenFolderCommand), nameof(GmailCommand), nameof(MailAppCommand), nameof(SendCommand))]
    private string? _savedPath;
    [ObservableProperty] private bool _showKindle;
    [ObservableProperty] private string _kindleNote = "";

    [RelayCommand]
    private async Task SaveAs()
    {
        var source = _main.EpubSource;
        var name = string.Concat(Title.Split(Path.GetInvalidFileNameChars())).Trim();
        if (name.Length == 0) name = "livro";
        // editando um EPUB pronto, o padrão é salvar uma cópia
        if (source is not null) name = Path.GetFileNameWithoutExtension(source) + " - cópia";
        var settings = _main.Store.LoadSettings();
        if (await _main.Dialogs.SaveEpub(name + ".epub", settings.LastExportFolder) is not { } path) return;
        await Save(source, path);
    }

    [RelayCommand]
    private async Task Overwrite()
    {
        if (_main.EpubSource is { } source) await Save(source, source);
    }

    private async Task Save(string? source, string path)
    {
        try
        {
            var overwrite = source is not null && string.Equals(Path.GetFullPath(source), Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase);
            if (source is not null && !await Confirm(source, overwrite)) return;
            Result = "Salvando…";
            string? backup = null;
            var backups = Path.Combine(_main.Store.Folder, "originais");
            await Task.Run(() =>
            {
                if (source is null) EpubWriter.Write(_book, path);
                else backup = EpubSave.Save(_book, source, path, backups);
            });
            var problems = await Task.Run(() => EpubValidator.Validate(path));
            Result = problems.Count == 0 ? "Nenhum erro encontrado." : $"Salvo, mas há {problems.Count} problema(s).";
            Detail = problems.Count == 0 ? "Conferência do Lume: estrutura, sumário e ligações internas estão certos." : string.Join("\n", problems.Take(6));
            if (backup is not null) Detail += "\nO original de antes ficou guardado em " + backup;
            SavedPath = path;
            Folder = Path.GetDirectoryName(path)!;
            var settings = _main.Store.LoadSettings();
            settings.LastExportFolder = Folder;
            _main.Store.SaveSettings(settings);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or InvalidDataException or System.Xml.XmlException)
        {
            Result = "Não consegui salvar.";
            Detail = ex.Message;
        }
    }

    private async Task<bool> Confirm(string source, bool overwrite)
    {
        var changed = await Task.Run(() => EpubSave.TextChanged(_book, source));
        if (!changed && !overwrite) return true;
        var message = changed
            ? "Você mudou o texto ou o estilo, então o Lume vai remontar o livro. Estilos e fontes do arquivo original podem se perder."
              + (_book.ImportWarnings.Count > 0 ? "\n\nTambém não é possível manter:\n• " + string.Join("\n• ", _book.ImportWarnings) : "")
            : "Só a capa e os dados mudam; o texto e a aparência ficam como estão.";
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
    private void SendToKindle()
    {
        ShowKindle = !ShowKindle;
        KindleNote = SavedPath is null ? "Salve o livro primeiro: é o arquivo salvo que vai no anexo." : "";
    }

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
            KindleNote = "Não consegui enviar. Confira a internet, o Gmail e a senha de app.\n" + ex.Message;
        }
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
