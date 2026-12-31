using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lume.Core.Library;
using Lume.Core.Model;
using Lume.Core.Reading;

namespace Lume.App.ViewModels;

public sealed record BookmarkRow(Bookmark Mark, string Where, string Snippet);
public sealed record TocRow(int Index, string Title);

public sealed partial class ReadViewModel : ObservableObject
{
    private readonly ReadingStore _store;
    private readonly string _path;
    private readonly ReadingData _data;
    private List<SearchHit> _hits = [];
    private int _hit;

    private readonly MainViewModel _main;
    private readonly LibraryBook? _entry;
    private bool _syncing;

    public ReadViewModel(MainViewModel main, Book book, LibraryBook? entry, string path, ReadingStore store)
    {
        _main = main;
        _entry = entry;
        Comfort = new ComfortViewModel(main.Store);
        Chapters = book.Chapters.Select((c, i) => (c, i)).Where(x => x.c.Blocks.Any(book.IsVisible))
            .Select(x => new TocRow(x.i, string.IsNullOrWhiteSpace(x.c.Title) ? "(sem título)" : x.c.Title)).ToList();
        Book = book;
        _path = path;
        _store = store;
        _data = store.Load(path);
        Start = _data.Last;
        ListBookmarks();
    }

    public Book Book { get; }
    public ComfortViewModel Comfort { get; }
    public List<TocRow> Chapters { get; }

    [ObservableProperty] private bool _showToc;
    [ObservableProperty] private TocRow? _currentChapter;
    [ObservableProperty] private string _chapterTitle = "";
    [ObservableProperty] private string _progress = "";

    partial void OnCurrentChapterChanged(TocRow? value)
    {
        if (!_syncing && value is not null) PlaceRequested?.Invoke(new Place(value.Index, 0));
    }

    /// <summary>Chegou a uma página: guarda o lugar e atualiza o rodapé.</summary>
    public void At(Place place)
    {
        Remember(place);
        var (percent, minutes) = ReadingProgress.At(Book, place);
        if (_entry is not null) _main.Library.MarkRead(_entry, percent);
        Progress = $"{percent}% do livro" + (minutes > 0 ? $"  ·  {minutes} min no capítulo" : "");
        _syncing = true;
        CurrentChapter = Chapters.FirstOrDefault(c => c.Index == place.Chapter);
        ChapterTitle = CurrentChapter?.Title ?? "";
        _syncing = false;
    }

    public string PanelLabel => _main.PanelOpen ? "Esconder painel" : "Painel do livro";
    public void FullScreen(bool on) => _main.FullScreen = on;

    [RelayCommand] private void ToggleToc() => ShowToc = !ShowToc;
    [RelayCommand]
    private void TogglePanel()
    {
        _main.PanelOpen = !_main.PanelOpen;
        var settings = _main.Store.LoadSettings();
        settings.PanelOpen = _main.PanelOpen;
        _main.Store.SaveSettings(settings);
        OnPropertyChanged(nameof(PanelLabel));
    }
    /// <summary>Onde a leitura parou da última vez.</summary>
    public Place? Start { get; }
    public ObservableCollection<BookmarkRow> Bookmarks { get; } = [];

    [ObservableProperty] private bool _showSearch;
    [ObservableProperty] private string _term = "";
    [ObservableProperty] private string _searchResult = "";
    [ObservableProperty] private bool _hasNoBookmarks;

    public event Action<SearchHit>? HitRequested;
    public event Action<Place>? PlaceRequested;
    /// <summary>A tela responde com o lugar e o começo do texto da página aberta.</summary>
    public Func<Task<(Place Place, string Snippet)?>>? CurrentPage { get; set; }

    public void Remember(Place place)
    {
        _data.Last = place;
        _store.Save(_path, _data);
    }

    [RelayCommand] private void ToggleSearch() => ShowSearch = !ShowSearch;

    partial void OnTermChanged(string value)
    {
        _hits = [];
        SearchResult = "";
    }

    [RelayCommand] private void NextHit() => Step(1);
    [RelayCommand] private void PreviousHit() => Step(-1);

    private void Step(int direction)
    {
        if (_hits.Count == 0)
        {
            _hits = BookSearch.Find(Book, Term);
            _hit = direction > 0 ? -1 : 0;
        }
        if (_hits.Count == 0)
        {
            SearchResult = Term.Trim().Length < 2 ? "Digite ao menos 2 letras" : "Nada encontrado";
            return;
        }
        _hit = (_hit + direction + _hits.Count) % _hits.Count;
        SearchResult = $"{_hit + 1} de {_hits.Count}";
        HitRequested?.Invoke(_hits[_hit]);
    }

    [RelayCommand]
    private async Task AddBookmark()
    {
        if (CurrentPage is null || await CurrentPage() is not var (place, snippet)) return;
        if (_data.Bookmarks.Any(b => b.Place.Chapter == place.Chapter && Math.Abs(b.Place.Fraction - place.Fraction) < 0.005)) return;
        _data.Bookmarks.Add(new Bookmark(place, snippet));
        _data.Bookmarks = _data.Bookmarks.OrderBy(b => b.Place.Chapter).ThenBy(b => b.Place.Fraction).ToList();
        _store.Save(_path, _data);
        ListBookmarks();
    }

    [RelayCommand] private void OpenBookmark(BookmarkRow row) => PlaceRequested?.Invoke(row.Mark.Place);

    [RelayCommand]
    private void RemoveBookmark(BookmarkRow row)
    {
        _data.Bookmarks.Remove(row.Mark);
        _store.Save(_path, _data);
        ListBookmarks();
    }

    private void ListBookmarks()
    {
        Bookmarks.Clear();
        foreach (var mark in _data.Bookmarks)
            Bookmarks.Add(new BookmarkRow(mark, Book.Chapters.ElementAtOrDefault(mark.Place.Chapter)?.Title ?? "", mark.Snippet));
        HasNoBookmarks = Bookmarks.Count == 0;
    }
}
