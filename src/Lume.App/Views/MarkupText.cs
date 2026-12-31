using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using Lume.Core.Model;

namespace Lume.App.Views;

/// <summary>Mostra o texto do bloco já com negrito, itálico e chamadas de nota.</summary>
public sealed class MarkupText : TextBlock
{
    public static readonly StyledProperty<string?> MarkupProperty = AvaloniaProperty.Register<MarkupText, string?>(nameof(Markup));
    public string? Markup { get => GetValue(MarkupProperty); set => SetValue(MarkupProperty, value); }
    protected override Type StyleKeyOverride => typeof(TextBlock);

    public MarkupText()
    {
        TextWrapping = TextWrapping.Wrap;
        Padding = new Thickness(0, 2);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != MarkupProperty) return;
        var inlines = new InlineCollection();
        foreach (var run in InlineMarkup.Parse(Markup ?? ""))
        {
            var item = new Avalonia.Controls.Documents.Run(run.NoteRef is null ? run.Text : "[" + run.Text + "]");
            if (run.Bold) item.FontWeight = FontWeight.Bold;
            if (run.Italic) item.FontStyle = FontStyle.Italic;
            if (run.NoteRef is not null) item.BaselineAlignment = BaselineAlignment.Superscript;
            inlines.Add(item);
        }
        Inlines = inlines;
    }
}
