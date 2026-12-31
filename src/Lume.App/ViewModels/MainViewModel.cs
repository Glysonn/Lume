using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lume.App.Services;
using Lume.Core.Conversion;
using Lume.Core.Editing;
using Lume.Core.Epub;
using Lume.Core.Model;
using Lume.Core.Projects;
using Lume.Core.Reading;

namespace Lume.App.ViewModels;

public enum Step { Home, Import, Organize, Style, Read }

public sealed partial class MainViewModel : ObservableObject
{
    private readonly DispatcherTimer _autosave = new() { Interval = TimeSpan.FromSeconds(1.2) };

    public MainViewModel(ProjectStore store, Dialogs dialogs)
    {
        Store = store;
        Dialogs = dialogs;
        _autosave.Tick += (_, _) => SaveNow();
        Home = new HomeViewModel(this);
        _page = Home;
    }

    public ProjectStore Store { get; }
    public Dialogs Dialogs { get; }
    public HomeViewModel Home { get; }
    public BookEditor? Editor { get; private set; }
    public string? ProjectPath { get; private set; }
    /// <summary>O EPUB que está aberto, se o livro não veio de um PDF.</summary>
    public string? EpubSource => Editor?.Book.SourceEpubPath is { } path && File.Exists(path) ? path : null;
    public bool IsEpub => EpubSource is not null;
    public bool IsPdfBook => !IsEpub;

    [ObservableProperty] private ObservableObject _page;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasHeader), nameof(IsBook), nameof(ShowPanel), nameof(BackText))]
    private Step _step;
    [ObservableProperty] private string _bookTitle = "";
    [ObservableProperty] private string _bookAuthors = "";
    [ObservableProperty] private Bitmap? _bookCover;
    [ObservableProperty] private string _noCoverText = "";
    [ObservableProperty] private string _pendingText = "";
    [ObservableProperty] private string _savedText = "";

    /// <summary>Tela do livro: a página à direita e as ações no painel ao lado.</summary>
    public bool IsBook => Step == Step.Read;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowPanel))]
    private bool _panelOpen = true;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowPanel))]
    private bool _fullScreen;
    public bool ShowPanel => IsBook && PanelOpen && !FullScreen;
    /// <summary>Barra fina, só com o caminho de volta, nas telas que ocupam a janela.</summary>
    public bool HasHeader => Step is Step.Import or Step.Organize or Step.Style;
    public string BackText => Step == Step.Import ? "‹ Meus livros" : "‹ Voltar ao livro";

    /// <summary>Último arquivo gravado sem mudanças desde então: é o que pode ir para o Kindle.</summary>
    public string? LastSavedPath { get; set; }

    [RelayCommand]
    private void GoHome()
    {
        SaveNow();
        Step = Step.Home;
        Home.Refresh();
        Page = Home;
    }

    [RelayCommand]
    private void Back()
    {
        if (Step == Step.Import) GoHome();
        else ShowBook();
    }

    [RelayCommand]
    private void EditText()
    {
        if (Editor is null) return;
        Page = new OrganizeViewModel(this, Editor);
        Step = Step.Organize;
    }

    [RelayCommand]
    private void EditCover()
    {
        if (Editor is null) return;
        Page = new StyleViewModel(this, Editor.Book);
        Step = Step.Style;
    }

    [RelayCommand] private Task SaveBook() => Export(kindle: false);
    [RelayCommand] private Task SendBook() => Export(kindle: true);

    private async Task Export(bool kindle)
    {
        if (Editor is null) return;
        SaveNow();
        await Dialogs.Show(kindle ? "Enviar ao Kindle" : "Salvar o livro", new ExportViewModel(this, Editor.Book, kindle));
    }

    /// <summary>Volta (ou chega) à tela do livro.</summary>
    private void ShowBook()
    {
        if (Editor is null) return;
        SaveNow();
        var book = Editor.Book;
        BookTitle = book.Metadata.Title;
        BookAuthors = string.Join(", ", book.Metadata.Authors);
        BookCover = book.Cover is { } c && c.MediaType != "image/svg+xml" ? Pdf.ToBitmap(c.Data) : null;
        NoCoverText = BookCover is null ? Pdf.NoCoverText(book) : "";
        var listed = book.Suggestions.Where(s => !book.RemovedPages.Contains(s.Page)).ToList();
        var pending = listed.Count(s => s.State == SuggestionState.Pending);
        var automatic = listed.Count(s => s.Automatic && s.State == SuggestionState.Accepted);
        PendingText = string.Join(" · ", new[]
        {
            pending switch { 0 => "", 1 => "1 sugestão de revisão", _ => $"{pending} sugestões de revisão" },
            automatic switch { 0 => "", 1 => "1 correção feita", _ => $"{automatic} correções feitas" },
        }.Where(t => t.Length > 0));
        PanelOpen = Store.LoadSettings().PanelOpen;
        Page = new ReadViewModel(this, book, EpubSource ?? ProjectPath!, new ReadingStore(Store.Folder));
        Step = Step.Read;
    }

    /// <summary>Lê uma imagem escolhida pela pessoa. Se não der para usar, avisa e devolve nulo.</summary>
    public async Task<(byte[] Data, string Type)?> ReadImage(string path)
    {
        try
        {
            var data = await File.ReadAllBytesAsync(path);
            if (BookImage.DetectType(data) is { } type && BookImage.IsReadable(data)) return (data, type);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        await Dialogs.Ask("Imagem com problema", "Não foi possível carregar a imagem. O arquivo pode estar corrompido. Escolha outra.", "OK");
        return null;
    }

    [RelayCommand]
    private void ToggleTheme()
    {
        var app = Application.Current!;
        var settings = Store.LoadSettings();
        settings.DarkTheme = app.ActualThemeVariant != ThemeVariant.Dark;
        app.RequestedThemeVariant = settings.DarkTheme.Value ? ThemeVariant.Dark : ThemeVariant.Light;
        Store.SaveSettings(settings);
    }

    [RelayCommand]
    private async Task ConvertPdf()
    {
        if (await Dialogs.OpenFile("Escolher PDF", "*.pdf") is { } path) await Open(path);
    }

    [RelayCommand]
    private async Task OpenOther()
    {
        if (await Dialogs.OpenFile("Abrir EPUB ou projeto", "*.epub", "*.lume") is { } path) await Open(path);
    }

    [RelayCommand]
    private async Task Open(string path)
    {
        SaveNow();
        try
        {
            switch (Path.GetExtension(path).ToLowerInvariant())
            {
                case ".pdf":
                    Step = Step.Import;
                    BookTitle = Path.GetFileNameWithoutExtension(path);
                    var import = new ImportViewModel(this, path);
                    Page = import;
                    await import.Load();
                    break;
                case ".lume":
                    Start(await Task.Run(() => ProjectStore.Load(path)), path);
                    break;
                case ".epub":
                    await OpenEpub(path);
                    break;
                default:
                    await Dialogs.Ask("Formato não aceito", "O Lume abre arquivos PDF, EPUB e projetos .lume.", "OK");
                    break;
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or System.Text.Json.JsonException or System.Xml.XmlException or UnauthorizedAccessException)
        {
            await Dialogs.Ask("Não foi possível abrir", ex.Message, "OK");
            GoHome();
        }
    }

    /// <summary>EPUB abre direto no leitor, com o texto, a capa e o salvar nas abas.</summary>
    private async Task OpenEpub(string path)
    {
        var book = await Task.Run(() => EpubReader.Read(path));
        book.SourceEpubPath = Path.GetFullPath(path);
        Start(book, null);
        Store.Remember(path, book, "Lendo");
    }

    /// <summary>Passa a trabalhar com um livro, começando pela tela dele.</summary>
    public void Start(Book book, string? projectPath)
    {
        ProjectPath = projectPath;
        Editor = new BookEditor(book);
        Editor.Changed += Touch;
        BookTitle = book.Metadata.Title;
        SavedText = "";
        LastSavedPath = null;
        // um livro novo já vira projeto; um EPUB, só quando algo mudar
        if (!IsEpub) Touch();
        ShowBook();
    }

    /// <summary>Algo mudou: salva sozinho daqui a pouco.</summary>
    public void Touch()
    {
        LastSavedPath = null;
        // num EPUB, o projeto só nasce quando alguma coisa muda
        if (ProjectPath is null && IsEpub) ProjectPath = Store.NewProjectPath();
        if (ProjectPath is null) return;
        SavedText = "Salvando…";
        _autosave.Stop();
        _autosave.Start();
    }

    public void SaveNow()
    {
        (Page as OrganizeViewModel)?.Commit();
        if (!_autosave.IsEnabled || Editor is null || ProjectPath is null) return;
        _autosave.Stop();
        try
        {
            Store.Save(ProjectPath, ProjectStore.Serialize(Editor.Book));
            if (Editor.Book.SourceEpubPath is { } source) Store.Forget(source);
            Store.Remember(ProjectPath, Editor.Book, "Editando");
            BookTitle = Editor.Book.Metadata.Title;
            SavedText = "Salvo";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            SavedText = "Não foi possível salvar: " + ex.Message;
        }
    }
}
