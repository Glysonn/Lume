namespace Lume.Core.Conversion;

public sealed record Span(string Text, double Size, bool Bold = false, bool Italic = false);

/// <summary>Uma linha de texto. Y cresce para baixo, a partir do topo da página.</summary>
public sealed record TextLine(IReadOnlyList<Span> Spans, double Left, double Right, double Y)
{
    public string Text => string.Concat(Spans.Select(s => s.Text));
    public double Size => Spans.Count == 0 ? 0 : Spans.GroupBy(s => Math.Round(s.Size, 1))
        .OrderByDescending(g => g.Sum(s => s.Text.Length)).First().Key;
}

public sealed record PageImage(byte[] Data, string MediaType, double Y);

public sealed record PageText(int Number, double Width, double Height,
    IReadOnlyList<TextLine> Lines, IReadOnlyList<PageImage> Images);
