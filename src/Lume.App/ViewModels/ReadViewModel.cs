using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lume.Core.Model;
using Lume.Core.Reading;

namespace Lume.App.ViewModels;

public sealed record BookmarkRow(Bookmark Mark, string Where, string Snippet);

public sealed partial class ReadViewModel : ObservableObject
{
    private readonly ReadingStore _store;
    private readonly string _path;
    private readonly ReadingData _data;
    private readonly Action _close;
    private List<SearchHit> _hits = [];
    private int _hit;

    public ReadViewModel(Book book, string path, ReadingStore store, Action close)
    {
        Book = book;
        _path = path;
        _store = store;
        _close = close;
        _data = store.Load(path);
        Start = _data.Last;
        ListBookmarks();
    }

    public Book Book { get; }
    public string Title => Book.Metadata.Title;
    public string Authors => string.Join(", ", Book.Metadata.Authors);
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

    [RelayCommand] private void Close() => _close();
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
