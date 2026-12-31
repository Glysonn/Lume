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
    public bool IsAutomatic { get; } = s.State == SuggestionState.Accepted;
    public bool IsPending => !IsAutomatic;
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
        foreach (var s in _editor.Book.Suggestions.Where(s => !_editor.Book.RemovedPages.Contains(s.Page))
                     .Where(s => s.State == SuggestionState.Pending || s.Automatic && s.State == SuggestionState.Accepted)
                     .OrderBy(s => s.State == SuggestionState.Pending ? 0 : 1))
            Items.Add(new SuggestionItem(s));
        var pending = Items.Count(i => i.IsPending);
        var automatic = Items.Count - pending;
        Summary = (pending == 0 ? "Nada em dúvida por aqui." : $"{pending} trecho(s) em dúvida, que só mudam se você aceitar.")
            + (automatic > 0 ? $" {automatic} já corrigido(s), porque o mesmo defeito se repete no livro todo." : "");
    }

    private void Resolve(IReadOnlyCollection<string> ids, bool accept)
    {
        if (!accept) _editor.Revert(ids);
        _editor.Resolve(ids, accept);
        Refresh();
    }

    [RelayCommand] private void Accept(SuggestionItem item) => Resolve([item.Id], true);
    [RelayCommand] private void Reject(SuggestionItem item) => Resolve([item.Id], false);
    [RelayCommand] private void AcceptChecked() => Resolve(Items.Where(i => i.IsChecked).Select(i => i.Id).ToList(), true);
    [RelayCommand] private void RejectChecked() => Resolve(Items.Where(i => i.IsChecked).Select(i => i.Id).ToList(), false);
    [RelayCommand] private void Close() => _close();
}
