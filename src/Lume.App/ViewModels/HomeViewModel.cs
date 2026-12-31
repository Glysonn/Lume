using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lume.Core.Projects;

namespace Lume.App.ViewModels;

public sealed record RecentRow(string Path, string Title, string Authors, string Status, string Changed);

public sealed partial class HomeViewModel : ObservableObject
{
    private readonly MainViewModel _main;

    public HomeViewModel(MainViewModel main)
    {
        _main = main;
        Refresh();
    }

    public MainViewModel Main => _main;
    public ObservableCollection<RecentRow> Recent { get; } = [];
    [ObservableProperty] private string _search = "";
    [ObservableProperty] private bool _isEmpty;

    partial void OnSearchChanged(string value) => Refresh();

    public void Refresh()
    {
        var culture = CultureInfo.GetCultureInfo("pt-BR");
        Recent.Clear();
        foreach (var r in _main.Store.LoadSettings().Recent.Where(r => File.Exists(r.Path)
                     && (r.Title.Contains(Search, StringComparison.CurrentCultureIgnoreCase) || r.Authors.Contains(Search, StringComparison.CurrentCultureIgnoreCase))))
        {
            var changed = r.Changed.Date == DateTime.Today ? "Hoje, " + r.Changed.ToString("HH:mm") : r.Changed.ToString("d 'de' MMMM", culture);
            Recent.Add(new RecentRow(r.Path, r.Title, r.Authors, r.Status, changed));
        }
        IsEmpty = Recent.Count == 0;
    }

    [RelayCommand]
    private Task OpenRecent(RecentRow row) => row.Status == "Lendo" ? _main.ContinueReading(row.Path) : _main.OpenCommand.ExecuteAsync(row.Path);
}
