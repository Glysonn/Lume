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
using Lume.Core.Library;
using Lume.Core.Model;
using Lume.Core.Projects;
using Lume.Core.Reading;

namespace Lume.App.ViewModels;

public enum Step { Home, Import, Organize, Style, Read }

public sealed partial class MainViewModel : ObservableObject
{
    private readonly DispatcherTimer _autosave = new() { Interval = TimeSpan.FromSeconds(1.2) };

    public MainViewModel(ProjectStore store, BookLibrary library, Dialogs dialogs)
    {
        Store = store;
        Library = library;
        Reading = new ReadingStore(store.Folder);
        Dialogs = dialogs;
        _autosave.Tick += (_, _) => SaveNow();
        Home = new HomeViewModel(this);
        _page = Home;
    }

    public ProjectStore Store { get; }
    public BookLibrary Library { get; }
    public ReadingStore Reading { get; }
    /// <summary>O livro da biblioteca que está aberto. Nulo só se não deu para guardar nela.</summary>
    public LibraryBook? Current { get; private set; }
    /// <summary>Vinda dos livros de antes da biblioteca. Nada é aberto antes de ela terminar.</summary>
    public Task Migration { get; private set; } = Task.CompletedTask;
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

    public async void Migrate()
    {
        Migration = Task.Run(() =>
        {
            try { LibraryMigration.Run(Store, Library); }
            // sem acesso à pasta, o app abre assim mesmo e tenta de novo na próxima vez
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        });
        Home.Refresh();
        await Migration;
        Home.Refresh();
    }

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
        // voltar no meio da conversão é cancelar: o livro não entra na biblioteca
        if (Page is ImportViewModel import) import.CancelCommand.Execute(null);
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
        Page = new ReadViewModel(this, book, Current, Current?.Folder ?? EpubSource ?? ProjectPath!, Reading);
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
    private async Task AddEpub()
    {
        if (await Dialogs.OpenFile("Adicionar EPUB", "*.epub", "*.lume") is { } path) await Open(path);
    }

    private static bool CannotOpen(Exception ex) => ex is IOException or InvalidDataException or InvalidOperationException
        or System.Text.Json.JsonException or System.Xml.XmlException or UnauthorizedAccessException;

    /// <summary>Um arquivo de fora: entra na biblioteca (ou já está nela) e é aberto.</summary>
    [RelayCommand]
    private async Task Open(string path)
    {
        await Migration;
        SaveNow();
        // outro arquivo no meio de uma importação: a anterior é cancelada
        if (Page is ImportViewModel running)
        {
            running.Abort();
            GoHome();
        }
        try
        {
            var extension = Path.GetExtension(path).ToLowerInvariant();
            if (extension is not (".pdf" or ".epub" or ".lume"))
            {
                await Dialogs.Ask("Formato não aceito", "O Lume abre arquivos PDF, EPUB e projetos .lume.", "OK");
                return;
            }

            // o mesmo arquivo não entra duas vezes
            var hash = await Task.Run(() => BookLibrary.Hash(path));
            if (Library.FindByHash(hash) is { } same)
            {
                await Dialogs.Ask("Este livro já está na biblioteca", $"Vou abrir \"{same.Info.Title}\", que já está lá.", "OK");
                await OpenBook(same);
                return;
            }

            if (extension == ".pdf")
            {
                var (title, authors) = Converter.FromFileName(path);
                if (!await IsNewBook(title, authors, path, "Converter mesmo assim")) return;
                Step = Step.Import;
                BookTitle = Path.GetFileNameWithoutExtension(path);
                var import = new ImportViewModel(this, path);
                Page = import;
                await import.Load();
                return;
            }

            var isProject = extension == ".lume";
            var book = await Task.Run(() => isProject ? ProjectStore.Load(path) : EpubReader.Read(path));
            if (!isProject) book.SourceEpubPath = Path.GetFullPath(path);
            var original = isProject ? BookLibrary.OriginalOf(book) : Path.GetFullPath(path);
            if (!await IsNewBook(book.Metadata.Title, book.Metadata.Authors, original ?? path, "Adicionar mesmo assim")) return;
            await AddBook(book, original, isProject ? Path.GetFullPath(path) : null);
        }
        catch (Exception ex) when (CannotOpen(ex))
        {
            await Dialogs.Ask("Não foi possível abrir", ex.Message, "OK");
            GoHome();
        }
    }

    /// <summary>Quando parece que o livro já está na biblioteca, a pessoa decide.</summary>
    private async Task<bool> IsNewBook(string title, IReadOnlyList<string> authors, string source, string addLabel)
    {
        if (Library.FindSimilar(title, authors, source) is not { } similar) return true;
        var answer = await Dialogs.Ask("Parece que este livro já está na biblioteca",
            $"\"{similar.Info.Title}\" já está lá, mas o arquivo é diferente.", "Cancelar", addLabel, "Abrir o que já está");
        if (answer == 2) await OpenBook(similar);
        else if (answer != 1) GoHome();
        return answer == 1;
    }

    /// <summary>Guarda o livro na biblioteca e abre a cópia.</summary>
    public async Task AddBook(Book book, string? original, string? project)
    {
        try
        {
            var entry = await Task.Run(() => Library.Add(book, original, project));
            // o que já tinha sido lido desse arquivo antes continua valendo
            foreach (var old in new[] { original, project })
                if (old is not null) Reading.Copy(old, entry.Folder);
            await OpenBook(entry);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            await Dialogs.Ask("Não foi possível guardar na biblioteca", ex.Message + "\n\nO livro vai abrir assim mesmo.", "OK");
            Current = null;
            Start(book, project ?? (book.SourceEpubPath is null ? Store.NewProjectPath() : null));
        }
    }

    public async Task OpenBook(LibraryBook entry)
    {
        SaveNow();
        try
        {
            var book = await Task.Run(() => Library.Open(entry));
            Current = entry;
            var project = File.Exists(entry.ProjectPath) || entry.Info.Format == "pdf" ? entry.ProjectPath : null;
            Start(book, project);
        }
        catch (Exception ex) when (CannotOpen(ex))
        {
            await Dialogs.Ask("Não foi possível abrir", ex.Message, "OK");
            GoHome();
        }
    }

    public async Task RemoveBook(LibraryBook entry)
    {
        var message = $"Remover \"{entry.Info.Title}\" da biblioteca?\n\nA pasta do livro vai para a Lixeira, com as edições. O arquivo que você adicionou, onde quer que esteja, não é tocado.";
        if (await Dialogs.Ask("Remover da biblioteca", message, "Cancelar", "Remover") != 1) return;
        if (Current?.Folder == entry.Folder)
        {
            SaveNow();
            (Current, Editor, ProjectPath) = (null, null, null);
        }
        try { await Task.Run(() => Library.Remove(entry)); }
        catch (Exception ex) when (CannotOpen(ex))
        {
            await Dialogs.Ask("Não foi possível remover", ex.Message, "OK");
        }
        Home.Refresh();
    }

    /// <summary>Passa a trabalhar com um livro, começando pela tela dele.</summary>
    private void Start(Book book, string? projectPath)
    {
        ProjectPath = projectPath;
        Editor = new BookEditor(book);
        Editor.Changed += Touch;
        BookTitle = book.Metadata.Title;
        SavedText = "";
        LastSavedPath = null;
        // um livro novo já vira projeto; um EPUB, só quando algo mudar
        if (!IsEpub && !File.Exists(ProjectPath)) Touch();
        ShowBook();
    }

    /// <summary>Algo mudou: salva sozinho daqui a pouco.</summary>
    public void Touch()
    {
        LastSavedPath = null;
        // num EPUB, o projeto só nasce quando alguma coisa muda
        if (ProjectPath is null && IsEpub) ProjectPath = Current?.ProjectPath ?? Store.NewProjectPath();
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
            if (Current is not null) Library.Update(Current, Editor.Book);
            BookTitle = Editor.Book.Metadata.Title;
            SavedText = "Salvo";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            SavedText = "Não foi possível salvar: " + ex.Message;
        }
    }
}
