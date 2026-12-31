using Lume.Core.Model;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.DocumentLayoutAnalysis.WordExtractor;
using UglyToad.PdfPig.Exceptions;

namespace Lume.Core.Conversion;

public sealed class PdfPasswordRequiredException() : Exception("Este PDF tem senha.");

/// <summary>Lê o PDF (somente leitura) e devolve linhas com posição e fonte.</summary>
public static class PdfExtractor
{
    public static List<PageText> Extract(string path, string? password = null,
        IReadOnlySet<int>? excludedPages = null, IProgress<(int Done, int Total)>? progress = null,
        CancellationToken ct = default)
    {
        PdfDocument doc;
        try
        {
            var options = new ParsingOptions();
            if (!string.IsNullOrEmpty(password)) options.Password = password;
            doc = PdfDocument.Open(path, options);
        }
        catch (PdfDocumentEncryptedException) { throw new PdfPasswordRequiredException(); }

        using (doc)
        {
            var pages = new List<PageText>();
            for (var n = 1; n <= doc.NumberOfPages; n++)
            {
                ct.ThrowIfCancellationRequested();
                if (excludedPages?.Contains(n) != true) pages.Add(ReadPage(doc.GetPage(n)));
                progress?.Report((n, doc.NumberOfPages));
            }
            return pages;
        }
    }

    private static PageText ReadPage(Page page)
    {
        var height = page.Height;
        // texto invisível ou girado (marcas d'água) fica de fora
        var letters = page.Letters.Where(l => l.TextOrientation == TextOrientation.Horizontal).ToList();
        var words = NearestNeighbourWordExtractor.Instance.GetWords(letters)
            .Where(w => !string.IsNullOrWhiteSpace(w.Text))
            .OrderByDescending(w => w.Letters[0].StartBaseLine.Y).ThenBy(w => w.BoundingBox.Left).ToList();

        var rows = new List<(double Base, List<Word> Words)>();
        foreach (var w in words)
        {
            var y = w.Letters[0].StartBaseLine.Y;
            var size = w.Letters[0].PointSize;
            // chamadas de nota sobem um pouco da linha de base
            var i = rows.FindLastIndex(r => Math.Abs(r.Base - y) < Math.Max(2, size * 0.45));
            if (i >= 0) rows[i].Words.Add(w);
            else rows.Add((y, [w]));
        }

        var lines = new List<TextLine>();
        foreach (var (baseline, row) in rows.OrderByDescending(r => r.Base))
        {
            var ordered = row.OrderBy(w => w.BoundingBox.Left).ToList();
            var spans = new List<Span>();
            for (var i = 0; i < ordered.Count; i++)
            {
                if (i > 0) Add(spans, " ", spans[^1].Size, spans[^1].Bold, spans[^1].Italic);
                foreach (var l in ordered[i].Letters)
                {
                    var font = l.FontName ?? "";
                    Add(spans, l.Value, Math.Round(l.PointSize, 1),
                        font.Contains("Bold", StringComparison.OrdinalIgnoreCase),
                        font.Contains("Italic", StringComparison.OrdinalIgnoreCase) || font.Contains("Oblique", StringComparison.OrdinalIgnoreCase));
                }
            }
            lines.Add(new TextLine(spans, ordered.Min(w => w.BoundingBox.Left), ordered.Max(w => w.BoundingBox.Right), height - baseline));
        }

        var images = new List<PageImage>();
        foreach (var img in page.GetImages())
        {
            var box = img.BoundingBox;
            // ignora enfeites, riscos e marcas pequenas ou muito finas
            if (box.Width < 60 || box.Height < 40) continue;
            var raw = img.RawBytes.ToArray();
            if (BookImage.DetectType(raw) == "image/jpeg") images.Add(new(raw, "image/jpeg", height - box.Top));
            else if (img.TryGetPng(out var png)) images.Add(new(png, "image/png", height - box.Top));
        }

        return new PageText(page.Number, page.Width, height, lines, images);
    }

    private static void Add(List<Span> spans, string text, double size, bool bold, bool italic)
    {
        if (spans.Count > 0 && spans[^1] is var last && last.Size == size && last.Bold == bold && last.Italic == italic)
            spans[^1] = last with { Text = last.Text + text };
        else spans.Add(new Span(text, size, bold, italic));
    }
}
