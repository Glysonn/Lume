using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Lume.App.ViewModels;

namespace Lume.App.Views;

public partial class OrganizeView : UserControl
{
    private OrganizeViewModel? _model;
    private string? _dragged;
    private Point _start;

    public OrganizeView()
    {
        InitializeComponent();
        BlockList.SelectionChanged += (_, e) => { if (e.Source == BlockList) _model?.SelectionChanged(); };
        BlockList.AddHandler(PointerPressedEvent, OnPressed, RoutingStrategies.Tunnel);
        BlockList.AddHandler(PointerReleasedEvent, OnReleased, RoutingStrategies.Tunnel);
        AddHandler(KeyDownEvent, OnKey, RoutingStrategies.Tunnel);
        DataContextChanged += (_, _) => Bind();
    }

    private void Bind()
    {
        if (_model is not null) { _model.PreviewChanged -= Preview; _model.WrapRequested -= Wrap; }
        _model = DataContext as OrganizeViewModel;
        if (_model is null) return;
        _model.PreviewChanged += Preview;
        _model.WrapRequested += Wrap;
        Preview(null);
    }

    private void Preview(string? blockId)
    {
        if (_model?.CurrentChapter is { } chapter) Reader.Show(_model.Book, chapter, blockId);
    }

    private TextBox? Editor() => BlockList.GetVisualDescendants().OfType<TextBox>().FirstOrDefault(t => t.IsEffectivelyVisible);

    // guarda onde está o cursor antes de qualquer botão tirar o foco
    private void Remember()
    {
        if (Editor() is { DataContext: BlockItem item } box) item.Caret = box.CaretIndex;
    }

    private void Wrap(string mark)
    {
        if (Editor() is not { } box) return;
        var text = box.Text ?? "";
        var from = Math.Min(box.SelectionStart, box.SelectionEnd);
        var to = Math.Max(box.SelectionStart, box.SelectionEnd);
        if (from == to) return;
        while (to > from && char.IsWhiteSpace(text[to - 1])) to--;
        box.Text = text[..from] + mark + text[from..to] + mark + text[to..];
        _model?.Commit();
    }

    private void OnPressed(object? sender, PointerPressedEventArgs e)
    {
        Remember();
        var handle = (e.Source as Visual)?.FindAncestorOfType<Border>(includeSelf: true);
        while (handle is not null && !handle.Classes.Contains("alca")) handle = handle.FindAncestorOfType<Border>();
        _dragged = (handle?.DataContext as BlockItem)?.Id;
        _start = e.GetPosition(BlockList);
    }

    private void OnReleased(object? sender, PointerReleasedEventArgs e)
    {
        var id = _dragged;
        _dragged = null;
        if (id is null || Math.Abs(e.GetPosition(BlockList).Y - _start.Y) < 12) return;
        var target = BlockList.InputHitTest(e.GetPosition(BlockList)) as Visual;
        if (target?.FindAncestorOfType<ListBoxItem>(includeSelf: true)?.DataContext is BlockItem item) _model?.MoveDragged(id, item.Id);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        Remember();
    }

    private void OnKey(object? sender, KeyEventArgs e)
    {
        Remember();
        if (_model is null || (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) == 0) return;
        var typing = e.Source is TextBox;
        switch (e.Key)
        {
            case Key.B: _model.BoldCommand.Execute(null); break;
            case Key.I: _model.ItalicCommand.Execute(null); break;
            case Key.F: _model.ToggleFindCommand.Execute(null); break;
            // dentro da caixa de texto, desfazer é o da própria caixa
            case Key.Z when !typing: _model.UndoCommand.Execute(null); break;
            case Key.Y when !typing: _model.RedoCommand.Execute(null); break;
            default: return;
        }
        e.Handled = true;
    }
}
