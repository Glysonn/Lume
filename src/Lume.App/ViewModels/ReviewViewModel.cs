using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lume.Core.Editing;
using Lume.Core.Model;

namespace Lume.App.ViewModels;

public sealed partial class SuggestionItem(Suggestion s) : ObservableObject
{
    public string Id { get; } = s.Id;
    public string Reason { get; } = s.Kind switch { SuggestionKind.BrokenWord => "Palavra partida", SuggestionKind.MissingDash => "Fala sem travessão", _ => "Erro de leitura" };
    public string Page { get; } = s.Page > 0 ? $"página {s.Page} do PDF" : "";
    public string Context { get; } = s.Context;
    public string Before { get; } = InlineMarkup.ToPlainText(s.Before);
    public string After { get; } = InlineMarkup.ToPlainText(s.After);
    [ObservableProperty] private bool _isChecked;
}

public sealed partial class ReviewViewModel : ObservableObject
{
    private readonly BookEditor _editor;
    private readonly Action _close;

    public ReviewViewModel(BookEditor editor, Action close)
    {
        _editor = editor;
        _close = close;
        Refresh();
    }

    public ObservableCollection<SuggestionItem> Items { get; } = [];
    [ObservableProperty] private string _summary = "";
    [ObservableProperty] private bool _checkAll;

    partial void OnCheckAllChanged(bool value) { foreach (var i in Items) i.IsChecked = value; }

    private void Refresh()
    {
        Items.Clear();
        foreach (var s in _editor.Book.Suggestions.Where(s => s.State == SuggestionState.Pending)) Items.Add(new SuggestionItem(s));
        Summary = Items.Count == 0 ? "Nada em dúvida por aqui." : $"{Items.Count} trecho(s) em dúvida. Nada muda sem você aceitar.";
    }

    private void Resolve(IReadOnlyCollection<string> ids, bool accept)
    {
        _editor.Resolve(ids, accept);
        Refresh();
    }

    [RelayCommand] private void Accept(SuggestionItem item) => Resolve([item.Id], true);
    [RelayCommand] private void Reject(SuggestionItem item) => Resolve([item.Id], false);
    [RelayCommand] private void AcceptChecked() => Resolve(Items.Where(i => i.IsChecked).Select(i => i.Id).ToList(), true);
    [RelayCommand] private void RejectChecked() => Resolve(Items.Where(i => i.IsChecked).Select(i => i.Id).ToList(), false);
    [RelayCommand] private void Close() => _close();
}
