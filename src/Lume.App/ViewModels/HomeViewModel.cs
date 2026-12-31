using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lume.App.Services;
using Lume.Core.Library;

namespace Lume.App.ViewModels;

/// <summary>Um livro na estante.</summary>
public sealed partial class ShelfItem(HomeViewModel home, LibraryBook book) : ObservableObject
{
    public LibraryBook Book { get; } = book;
    public string Title => Book.Info.Title;
    public string Authors => string.Join(", ", Book.Info.Authors);
    public string Progress => Book.Info.Percent == 0 ? "Ainda não lido" : $"{Book.Info.Percent}% lido";
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNoCover))]
    private Bitmap? _cover;
    public bool HasNoCover => Cover is null;

    [RelayCommand] private Task Open() => home.Main.OpenBook(Book);
    [RelayCommand] private void Reveal() => home.Reveal(Book);
    [RelayCommand] private Task Remove() => home.Main.RemoveBook(Book);
}

public sealed partial class HomeViewModel : ObservableObject
{
    private const CompareOptions Loose = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;
    private static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("pt-BR");
    private readonly MainViewModel _main;
    /// <summary>Miniaturas já abertas, pela pasta e pela capa do livro.</summary>
    private readonly Dictionary<(string, string?), Bitmap?> _covers = [];
    private List<LibraryBook> _all = [];

    public HomeViewModel(MainViewModel main)
    {
        _main = main;
        Refresh();
    }

    public MainViewModel Main => _main;
    public ObservableCollection<ShelfItem> Books { get; } = [];
    public string[] Orders { get; } = ["Lidos por último", "Título", "Autor"];

    [ObservableProperty] private int _order;
    [ObservableProperty] private string _search = "";
    [ObservableProperty] private string _emptyText = "";

    partial void OnOrderChanged(int value) => Show();
    partial void OnSearchChanged(string value) => Show();

    /// <summary>Lê de novo as pastas dos livros.</summary>
    public void Refresh()
    {
        try { _all = _main.Library.List(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { _all = []; }
        Show();
    }

    private void Show()
    {
        var compare = Culture.CompareInfo;
        var term = Search.Trim();
        var found = _all.Where(b => term.Length == 0
            || compare.IndexOf(b.Info.Title, term, Loose) >= 0
            || b.Info.Authors.Any(a => compare.IndexOf(a, term, Loose) >= 0));
        var text = StringComparer.Create(Culture, Loose);
        var ordered = Order switch
        {
            1 => found.OrderBy(b => b.Info.Title, text),
            // sem autor vai para o fim
            2 => found.OrderBy(b => b.Info.Authors.Count == 0).ThenBy(b => b.Info.Authors.FirstOrDefault(), text).ThenBy(b => b.Info.Title, text),
            _ => found.OrderByDescending(b => b.Info.LastRead ?? b.Info.Added),
        };

        Books.Clear();
        foreach (var book in ordered) Books.Add(new ShelfItem(this, book));
        EmptyText = Books.Count > 0 ? ""
            : !_main.Migration.IsCompleted ? "Organizando a sua biblioteca…"
            : _all.Count == 0 ? "Nenhum livro ainda. Converta um PDF ou adicione um EPUB."
            : "Nenhum livro encontrado.";
        _ = LoadCovers(Books.ToList());
    }

    private async Task LoadCovers(List<ShelfItem> items)
    {
        foreach (var item in items)
        {
            var key = (item.Book.Folder, item.Book.Info.CoverId);
            if (!_covers.TryGetValue(key, out var cover))
                _covers[key] = cover = await Task.Run(() => Pdf.ToBitmap(BookLibrary.ReadCover(item.Book)));
            item.Cover = cover;
        }
    }

    public void Reveal(LibraryBook book)
    {
        var file = File.Exists(book.OriginalCopy) ? book.OriginalCopy : book.ProjectPath;
        try
        {
            if (OperatingSystem.IsWindows()) Process.Start("explorer.exe", $"/select,\"{file}\"");
            else Process.Start("open", ["-R", file]);
        }
        catch (System.ComponentModel.Win32Exception) { /* sem gerenciador de arquivos não há o que mostrar */ }
    }
}
