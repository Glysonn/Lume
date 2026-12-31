using System.Collections.ObjectModel;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lume.App.Services;
using Lume.Core.Editing;
using Lume.Core.Model;

namespace Lume.App.ViewModels;

public sealed partial class BlockItem(Block block, bool hidden, Bitmap? image) : ObservableObject
{
    private static readonly string[] Names = ["Título", "Subtítulo", "Parágrafo", "Citação", "Imagem", "Nota", "Separador"];
    public string Id { get; } = block.Id;
    public BlockType Type { get; } = block.Type;
    public int SourcePage { get; } = block.SourcePage;
    public string Markup { get; } = block.Text;
    public string Label { get; } = block.Type == BlockType.Footnote ? "Nota " + block.NoteId
        : block.Type == BlockType.Image && image is null ? "Imagem (não foi possível exibir)" : Names[(int)block.Type];
    public Bitmap? Image { get; } = image;
    public bool IsHidden { get; } = hidden;
    public double Opacity => IsHidden ? 0.4 : 1;
    public bool IsImage => Type == BlockType.Image;
    public double FontSize => Type switch { BlockType.ChapterTitle => 24, BlockType.Subtitle => 18, BlockType.Footnote => 13, _ => 15 };

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowText))]
    private bool _isEditing;
    [ObservableProperty] private string _draft = block.Text;
    public bool ShowText => !IsEditing && !IsImage;
    public int Caret { get; set; }

    public bool Matches(Block b, bool isHidden) => b.Type == Type && b.Text == Markup && isHidden == IsHidden && b.SourcePage == SourcePage
        && (b.Type != BlockType.Footnote || Label == "Nota " + b.NoteId);
}

public sealed record ChapterItem(string Id, string Title, int Count);

public sealed partial class OrganizeViewModel : ObservableObject
{
    private readonly MainViewModel _main;
    private readonly Dictionary<string, Bitmap> _images = [];
    private bool _refreshing;
    private bool _selecting;

    public OrganizeViewModel(MainViewModel main, BookEditor editor)
    {
        _main = main;
        Editor = editor;
        editor.Changed += Refresh;
        Refresh();
    }

    public BookEditor Editor { get; }
    public Book Book => Editor.Book;
    public ObservableCollection<ChapterItem> Chapters { get; } = [];
    public ObservableCollection<BlockItem> Blocks { get; } = [];
    public ObservableCollection<BlockItem> Selected { get; } = [];
    public ObservableCollection<PageItem> Pages { get; } = [];
    public string[] TypeNames { get; } = ["Título", "Subtítulo", "Parágrafo", "Citação", "Nota de rodapé", "Separador"];
    private static readonly BlockType[] Types = [BlockType.ChapterTitle, BlockType.Subtitle, BlockType.Paragraph, BlockType.Quote, BlockType.Footnote, BlockType.Separator];

    [ObservableProperty] private ChapterItem? _chapter;
    [ObservableProperty] private bool _showPages;
    [ObservableProperty] private bool _showFind;
    [ObservableProperty] private string _find = "";
    [ObservableProperty] private string _replace = "";
    [ObservableProperty] private bool _matchCase;
    [ObservableProperty] private string _findResult = "";
    [ObservableProperty] private string _pendingText = "";
    [ObservableProperty] private Bitmap? _originalPage;
    [ObservableProperty] private string _originalLabel = "";
    [ObservableProperty] private bool _showOriginal;
    [ObservableProperty] private bool _showReview;

    public ReviewViewModel? Review { get; private set; }

    /// <summary>O leitor deve redesenhar; o texto é o id do bloco a mostrar.</summary>
    public event Action<string?>? PreviewChanged;

    public Lume.Core.Model.Chapter? CurrentChapter => Book.Chapters.FirstOrDefault(c => c.Id == Chapter?.Id) ?? Book.Chapters.FirstOrDefault();

    partial void OnChapterChanged(ChapterItem? value)
    {
        if (_refreshing || value is null) return;
        Commit();
        LoadBlocks();
        PreviewChanged?.Invoke(null);
    }

    private void Refresh()
    {
        _refreshing = true;
        var chapterId = Chapter?.Id;
        var selected = Selected.Select(b => b.Id).ToHashSet();
        Chapters.Clear();
        // capítulos só com páginas removidas não aparecem (voltam se a página voltar)
        foreach (var c in Book.Chapters.Where(c => c.Blocks.Count == 0 || c.Blocks.Any(Book.IsVisible)))
            Chapters.Add(new ChapterItem(c.Id, c.Title, c.Blocks.Count(Book.IsVisible)));
        Chapter = Chapters.FirstOrDefault(c => c.Id == chapterId) ?? Chapters.FirstOrDefault();
        _refreshing = false;
        LoadBlocks();
        foreach (var b in Blocks.Where(b => selected.Contains(b.Id) && !Selected.Contains(b)).ToList()) Selected.Add(b);
        var listed = Book.Suggestions.Where(s => !Book.RemovedPages.Contains(s.Page)).ToList();
        var pending = listed.Count(s => s.State == SuggestionState.Pending);
        var automatic = listed.Count(s => s.Automatic && s.State == SuggestionState.Accepted);
        PendingText = pending switch { 0 => "Nenhuma sugestão pendente", 1 => "1 sugestão de revisão", _ => $"{pending} sugestões de revisão" }
            + (automatic > 0 ? $" · {automatic} correções" : "");
        foreach (var p in Pages) p.Included = !Book.RemovedPages.Contains(p.Number);
        UndoCommand.NotifyCanExecuteChanged();
        RedoCommand.NotifyCanExecuteChanged();
        PreviewChanged?.Invoke(Selected.FirstOrDefault()?.Id);
    }

    private Bitmap? Image(string? id)
    {
        if (id is null || !Book.Images.TryGetValue(id, out var img) || img.MediaType == "image/svg+xml") return null;
        if (_images.TryGetValue(id, out var bitmap)) return bitmap;
        return Pdf.ToBitmap(img.Data) is { } loaded ? _images[id] = loaded : null;
    }

    /// <summary>Atualiza a lista trocando só o que mudou, para a seleção e a rolagem não se perderem.</summary>
    private void LoadBlocks()
    {
        var old = Blocks.ToDictionary(b => b.Id);
        var next = (CurrentChapter?.Blocks ?? []).Select(b =>
        {
            var hidden = !Book.IsVisible(b);
            return old.TryGetValue(b.Id, out var item) && item.Matches(b, hidden) ? item : new BlockItem(b, hidden, Image(b.ImageId));
        }).ToList();
        var keep = next.ToHashSet();
        for (var i = Blocks.Count - 1; i >= 0; i--)
            if (!keep.Contains(Blocks[i]))
            {
                Selected.Remove(Blocks[i]);
                Blocks.RemoveAt(i);
            }
        for (var i = 0; i < next.Count; i++)
        {
            if (i < Blocks.Count && Blocks[i] == next[i]) continue;
            var at = Blocks.IndexOf(next[i]);
            if (at >= 0) Blocks.Move(at, i);
            else Blocks.Insert(i, next[i]);
        }
    }

    /// <summary>Abre a edição só quando há exatamente um bloco escolhido.</summary>
    public void SelectionChanged()
    {
        // salvar a edição anterior recarrega a lista, o que dispara este mesmo aviso de novo
        if (_selecting) return;
        _selecting = true;
        Commit();
        _selecting = false;
        foreach (var b in Blocks) b.IsEditing = false;
        if (Selected is [var one] && !one.IsImage && one.Type != BlockType.Separator) one.IsEditing = true;
        if (Selected.FirstOrDefault() is { } first) PreviewChanged?.Invoke(first.Id);
    }

    public void Commit()
    {
        var edited = Blocks.FirstOrDefault(b => b.IsEditing && b.Draft != b.Markup);
        if (edited is null) return;
        edited.IsEditing = false;
        Editor.SetText(edited.Id, edited.Draft);
    }

    private List<string> SelectedIds() => Selected.Select(b => b.Id).ToList();

    private void Apply(Action<List<string>> action)
    {
        var ids = SelectedIds();
        Commit();
        if (ids.Count > 0) action(ids);
    }

    [RelayCommand(CanExecute = nameof(CanUndo))] private void Undo() { Commit(); Editor.Undo(); }
    [RelayCommand(CanExecute = nameof(CanRedo))] private void Redo() { Commit(); Editor.Redo(); }
    private bool CanUndo() => Editor.CanUndo;
    private bool CanRedo() => Editor.CanRedo;

    [RelayCommand] private void Merge() => Apply(Editor.Merge);
    [RelayCommand] private void Duplicate() => Apply(Editor.Duplicate);
    [RelayCommand] private void Delete() => Apply(Editor.Delete);
    [RelayCommand] private void SetType(string name) => Apply(ids => Editor.SetType(ids, Types[Array.IndexOf(TypeNames, name)]));

    [RelayCommand]
    private void Split()
    {
        if (Selected is not [var one]) return;
        var caret = one.Caret;
        Commit();
        Editor.Split(one.Id, caret);
    }

    [RelayCommand] private void Bold() => Wrap("**");
    [RelayCommand] private void Italic() => Wrap("*");

    /// <summary>Pedido para a tela envolver o trecho selecionado da caixa de texto.</summary>
    public event Action<string>? WrapRequested;
    private void Wrap(string mark) => WrapRequested?.Invoke(mark);

    [RelayCommand]
    private void Add(string name)
    {
        var after = Selected.LastOrDefault()?.Id;
        Commit();
        if (CurrentChapter is not { } c) return;
        var type = Types[Array.IndexOf(TypeNames, name)];
        var block = Editor.Insert(c.Id, after, type, type == BlockType.Separator ? "" : "Novo texto");
        Select(block.Id);
    }

    [RelayCommand]
    private async Task AddImage()
    {
        var after = Selected.LastOrDefault()?.Id;
        if (CurrentChapter is not { } c || await _main.Dialogs.OpenFile("Escolher imagem", "*.png", "*.jpg", "*.jpeg", "*.gif") is not { } path) return;
        if (await _main.ReadImage(path) is not var (data, type)) return;
        Commit();
        Select(Editor.Insert(c.Id, after, BlockType.Image, imageId: Book.AddImage(data, type)).Id);
    }

    public void Select(string blockId)
    {
        if (Blocks.FirstOrDefault(b => b.Id == blockId) is not { } item) return;
        Selected.Clear();
        Selected.Add(item);
    }

    public void MoveDragged(string draggedId, string targetId)
    {
        if (CurrentChapter is not { } c || draggedId == targetId) return;
        var ids = Selected.Any(b => b.Id == draggedId) ? SelectedIds() : [draggedId];
        var from = c.Blocks.FindIndex(b => b.Id == draggedId);
        var to = c.Blocks.FindIndex(b => b.Id == targetId);
        // arrastando para baixo, o bloco fica depois do alvo
        var before = from < to ? c.Blocks.ElementAtOrDefault(to + 1)?.Id : targetId;
        Commit();
        Editor.Move(ids, c.Id, before);
    }

    [RelayCommand]
    private async Task NewChapter()
    {
        if (await _main.Dialogs.Prompt("Novo capítulo", "Nome do capítulo") is not { Length: > 0 } title) return;
        Commit();
        var index = Book.Chapters.FindIndex(c => c.Id == Chapter?.Id) + 1;
        var chapter = Editor.AddChapter(title, index);
        Chapter = Chapters.First(c => c.Id == chapter.Id);
    }

    [RelayCommand]
    private async Task RenameChapter()
    {
        if (Chapter is { } c && await _main.Dialogs.Prompt("Renomear capítulo", "Nome do capítulo", c.Title) is { Length: > 0 } title)
            Editor.RenameChapter(c.Id, title);
    }

    [RelayCommand] private void ChapterUp() { if (Chapter is { } c) Editor.MoveChapter(c.Id, -1); }
    [RelayCommand] private void ChapterDown() { if (Chapter is { } c) Editor.MoveChapter(c.Id, 1); }
    [RelayCommand] private void MergeChapter() { if (Chapter is { } c) Editor.MergeChapterWithPrevious(c.Id); }
    [RelayCommand] private void SplitChapter() { if (Selected is [var one]) { Commit(); Editor.SplitChapterAt(one.Id); } }

    [RelayCommand]
    private async Task DeleteChapter()
    {
        if (Chapter is { } c && await _main.Dialogs.Ask("Excluir capítulo", $"Excluir \"{c.Title}\" e seus {c.Count} blocos? Você pode desfazer.", "Cancelar", "Excluir") == 1)
            Editor.DeleteChapter(c.Id);
    }

    [RelayCommand] private void ShowChapterList() => ShowPages = false;

    [RelayCommand]
    private async Task ShowPageList()
    {
        ShowPages = true;
        if (Pages.Count > 0 || Book.SourcePdfPath is not { } path || !File.Exists(path)) return;
        for (var i = 1; i <= Book.PageCount; i++) Pages.Add(new PageItem(i) { Included = !Book.RemovedPages.Contains(i) });
        foreach (var page in Pages.ToList())
            page.Thumbnail = Pdf.ToBitmap(await Pdf.RenderPng(path, page.Number, 20));
    }

    [RelayCommand]
    private void TogglePage(PageItem page) => Editor.SetPageRemoved(page.Number, !Book.RemovedPages.Contains(page.Number));

    [RelayCommand]
    private async Task InsertPageImage(PageItem page)
    {
        var after = Selected.LastOrDefault()?.Id;
        if (CurrentChapter is not { } c || Book.SourcePdfPath is not { } path || await Pdf.RenderPng(path, page.Number, 150) is not { } png) return;
        Commit();
        Editor.Insert(c.Id, after, BlockType.Image, imageId: Book.AddImage(png, "image/png"));
    }

    [RelayCommand]
    private async Task ViewOriginal()
    {
        if (ShowOriginal) { ShowOriginal = false; return; }
        var page = Selected.FirstOrDefault()?.SourcePage ?? 0;
        if (page == 0 || Book.SourcePdfPath is not { } path || !File.Exists(path))
        {
            await _main.Dialogs.Ask("Página original", page == 0 ? "Selecione um bloco que veio do PDF." : "O PDF original não está mais no mesmo lugar.", "OK");
            return;
        }
        OriginalPage = Pdf.ToBitmap(await Pdf.RenderPng(path, page, 110));
        OriginalLabel = "Página " + page + " do PDF";
        ShowOriginal = true;
    }

    [RelayCommand] private void ToggleFind() { ShowFind = !ShowFind; FindResult = ""; }

    partial void OnFindChanged(string value) => CountMatches();
    partial void OnMatchCaseChanged(bool value) => CountMatches();
    private void CountMatches()
    {
        var n = Editor.CountMatches(Find, MatchCase);
        FindResult = Find.Length == 0 ? "" : n == 1 ? "1 ocorrência no livro" : $"{n} ocorrências no livro";
    }

    [RelayCommand]
    private void FindNext()
    {
        if (Find.Length == 0) return;
        Commit();
        var all = Book.Chapters.SelectMany(c => c.Blocks.Select(b => (Chapter: c, Block: b))).ToList();
        var from = all.FindIndex(x => x.Block.Id == Selected.FirstOrDefault()?.Id);
        var comparison = MatchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        for (var i = 1; i <= all.Count; i++)
        {
            var (chapter, block) = all[(from + i + all.Count) % all.Count];
            if (!InlineMarkup.ToPlainText(block.Text).Contains(Find, comparison)) continue;
            Chapter = Chapters.First(c => c.Id == chapter.Id);
            Select(block.Id);
            return;
        }
    }

    [RelayCommand]
    private void ReplaceAll()
    {
        Commit();
        var n = Editor.ReplaceAll(Find, Replace, MatchCase);
        FindResult = n == 1 ? "1 troca feita" : $"{n} trocas feitas";
    }

    [RelayCommand]
    private void OpenReview()
    {
        Commit();
        Review = new ReviewViewModel(Editor, () => ShowReview = false);
        OnPropertyChanged(nameof(Review));
        ShowReview = true;
    }
}
