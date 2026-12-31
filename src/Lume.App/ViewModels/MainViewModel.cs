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
    /// <summary>Preenchido quando só a capa e os dados de um EPUB pronto estão sendo editados.</summary>
    public string? MetadataOnlySource { get; private set; }

    /// <summary>Para não regravar a capa de um EPUB pronto sem necessidade.</summary>
    public bool CoverChanged { get; set; }

    [ObservableProperty] private ObservableObject _page;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasHeader), nameof(IsImport), nameof(IsOrganize), nameof(IsStyle), nameof(IsExport), nameof(NextLabel), nameof(HasNext))]
    private Step _step;
    [ObservableProperty] private string _bookTitle = "";
    [ObservableProperty] private string _savedText = "";

    public bool HasHeader => Step is not (Step.Home or Step.Read);
    public bool IsImport => Step == Step.Import;
    public bool IsOrganize => Step == Step.Organize;
    public bool IsStyle => Step == Step.Style;
    public bool IsExport => Step == Step.Export;
    public bool HasNext => Step is Step.Organize or Step.Style;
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
        if (target == Step.Organize && MetadataOnlySource is not null)
        {
            await Dialogs.Ask("Só capa e dados", "Este EPUB foi aberto para editar apenas a capa e os dados. Para mexer no texto, abra o arquivo de novo e escolha \"Editar o texto\".", "Entendi");
            return;
        }
        (Page as OrganizeViewModel)?.Commit();
        SaveNow();
        Step = target;
        Page = target switch
        {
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

    private async Task OpenEpub(string path)
    {
        var book = await Task.Run(() => EpubReader.Read(path));
        var choice = await Dialogs.Ask("Abrir EPUB", "O que você quer fazer com este livro?", "Cancelar", "Só capa e dados", "Editar o texto", "Ler");
        if (choice <= 0) return;
        if (choice == 3)
        {
            Read(book, path);
            return;
        }
        if (choice == 1)
        {
            Start(book, null, path);
            return;
        }
        if (book.ImportWarnings.Count > 0 && await Dialogs.Ask("Parte do livro não será preservada",
                "Ao editar o texto, o Lume não consegue manter:\n\n• " + string.Join("\n• ", book.ImportWarnings) + "\n\nO arquivo original não muda. Continuar?",
                "Cancelar", "Continuar") != 1) return;
        Start(book, Store.NewProjectPath());
    }

    /// <summary>Só leitura: o arquivo não é alterado.</summary>
    public void Read(Book book, string path)
    {
        Editor = null;
        ProjectPath = null;
        Step = Step.Read;
        Store.Remember(path, book, "Lendo");
        Page = new ReadViewModel(book, path, new ReadingStore(Store.Folder), () => GoHomeCommand.Execute(null));
    }

    /// <summary>Um livro que já estava sendo lido abre direto no leitor.</summary>
    public async Task ContinueReading(string path)
    {
        SaveNow();
        try { Read(await Task.Run(() => EpubReader.Read(path)), path); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or System.Xml.XmlException or UnauthorizedAccessException)
        {
            await Dialogs.Ask("Não consegui abrir", ex.Message, "OK");
        }
    }

    /// <summary>Passa a trabalhar com um livro: abre o editor (ou a tela de estilo).</summary>
    public void Start(Book book, string? projectPath, string? metadataOnlySource = null)
    {
        ProjectPath = projectPath;
        MetadataOnlySource = metadataOnlySource;
        CoverChanged = false;
        Editor = new BookEditor(book);
        Editor.Changed += Touch;
        BookTitle = book.Metadata.Title;
        SavedText = "";
        if (metadataOnlySource is not null)
        {
            Step = Step.Style;
            Page = new StyleViewModel(this, book);
            return;
        }
        Step = Step.Organize;
        Page = new OrganizeViewModel(this, Editor);
        Touch();
    }

    /// <summary>Algo mudou: salva sozinho daqui a pouco.</summary>
    public void Touch()
    {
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
