using Avalonia;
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

public enum Step { Home, Import, Organize, Style, Export, Read }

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
    [NotifyPropertyChangedFor(nameof(HasHeader), nameof(IsImport), nameof(IsOrganize), nameof(IsStyle), nameof(IsExport), nameof(IsRead), nameof(IsEpub), nameof(IsPdfBook), nameof(NextLabel), nameof(HasNext))]
    private Step _step;
    [ObservableProperty] private string _bookTitle = "";
    [ObservableProperty] private string _savedText = "";

    public bool HasHeader => Step != Step.Home;
    public bool IsRead => Step == Step.Read;
    public bool IsImport => Step == Step.Import;
    public bool IsOrganize => Step == Step.Organize;
    public bool IsStyle => Step == Step.Style;
    public bool IsExport => Step == Step.Export;
    public bool HasNext => !IsEpub && Step is Step.Organize or Step.Style;
    public string NextLabel => "Continuar";

    [RelayCommand]
    private void GoHome()
    {
        SaveNow();
        Step = Step.Home;
        Home.Refresh();
        Page = Home;
    }

    [RelayCommand]
    private async Task GoTo(string step)
    {
        if (Editor is null) return;
        var target = Enum.Parse<Step>(step);
        if (target == Step.Import) return;
        (Page as OrganizeViewModel)?.Commit();
        SaveNow();
        Step = target;
        Page = target switch
        {
            Step.Read when EpubSource is { } epub => Reader(Editor.Book, epub),
            Step.Organize => new OrganizeViewModel(this, Editor),
            Step.Style => new StyleViewModel(this, Editor.Book),
            _ => new ExportViewModel(this, Editor.Book),
        };
    }

    [RelayCommand]
    private Task Next() => GoTo(Step == Step.Organize ? nameof(Step.Style) : nameof(Step.Export));

    [RelayCommand]
    private void ToggleTheme()
    {
        var app = Application.Current!;
        app.RequestedThemeVariant = app.ActualThemeVariant == ThemeVariant.Dark ? ThemeVariant.Light : ThemeVariant.Dark;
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
            await Dialogs.Ask("Não consegui abrir", ex.Message, "OK");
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

    private ReadViewModel Reader(Book book, string path) => new(book, path, new ReadingStore(Store.Folder));

    /// <summary>Passa a trabalhar com um livro. EPUB começa na leitura; o resto, na organização.</summary>
    public void Start(Book book, string? projectPath)
    {
        ProjectPath = projectPath;
        Editor = new BookEditor(book);
        Editor.Changed += Touch;
        BookTitle = book.Metadata.Title;
        SavedText = "";
        // volta ao início antes, para as abas se redesenharem para o tipo de livro
        Step = Step.Home;
        if (EpubSource is { } epub)
        {
            Page = Reader(book, epub);
            Step = Step.Read;
            return;
        }
        Page = new OrganizeViewModel(this, Editor);
        Step = Step.Organize;
        Touch();
    }

    /// <summary>Algo mudou: salva sozinho daqui a pouco.</summary>
    public void Touch()
    {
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
            Store.Remember(ProjectPath, Editor.Book, Step switch { Step.Style => "Escolhendo estilo", Step.Export => "Pronto para exportar", _ => "Organizando" });
            BookTitle = Editor.Book.Metadata.Title;
            SavedText = "Salvo";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            SavedText = "Não consegui salvar: " + ex.Message;
        }
    }
}
