using Lume.Core.Conversion;
using SkiaSharp;

namespace Lume.Tests;

/// <summary>Cria PDFs sintéticos (A5) para os testes. Nada de livros de verdade no repositório.</summary>
public sealed class TestPdf
{
    public const float Left = 50, Indent = 70;
    private const float Width = 420, Height = 595;
    private readonly MemoryStream _stream = new();
    private readonly SKDocument _doc;
    private SKCanvas? _canvas;
    private float _y;
    private byte[]? _bytes;

    public TestPdf()
    {
        _doc = SKDocument.CreatePdf(_stream);
        NewPage();
    }

    public TestPdf NewPage()
    {
        if (_canvas is not null) _doc.EndPage();
        _canvas = _doc.BeginPage(Width, Height);
        _y = 60;
        return this;
    }

    private void Draw(string text, float x, float y, float size, bool italic, bool bold)
    {
        using var face = SKTypeface.FromFamilyName("Times New Roman", bold ? SKFontStyle.Bold : italic ? SKFontStyle.Italic : SKFontStyle.Normal);
        using var font = new SKFont(face, size);
        using var paint = new SKPaint { Color = SKColors.Black };
        _canvas!.DrawText(text, x, y, SKTextAlign.Left, font, paint);
    }

    public TestPdf Line(string text, float x = Left, float size = 11, bool italic = false, bool bold = false, float gap = 15)
    {
        Draw(text, x, _y, size, italic, bold);
        _y += gap;
        return this;
    }

    /// <summary>Linha que vai até a margem direita, como num texto justificado.</summary>
    public TestPdf Full(string text, float x = Left)
    {
        using var face = SKTypeface.FromFamilyName("Times New Roman");
        using var font = new SKFont(face, 11);
        var words = text.Split(' ').ToList();
        // completa com palavras neutras, sem mudar o começo nem o fim
        for (var i = 0; i < 30 && x + font.MeasureText(string.Join(' ', words)) < 355; i++) words.Insert(words.Count - 1, "mar");
        return Line(string.Join(' ', words), x);
    }

    /// <summary>Texto solto numa altura medida a partir do topo.</summary>
    public TestPdf At(string text, float fromTop, float x = 150, float size = 9)
    {
        Draw(text, x, fromTop, size, false, false);
        return this;
    }

    /// <summary>Marca-texto desenhado atrás da próxima linha.</summary>
    public TestPdf Highlight(float width = 200)
    {
        using var paint = new SKPaint { Color = new SKColor(255, 235, 0, 160) };
        _canvas!.DrawRect(Left, _y - 10, width, 13, paint);
        return this;
    }

    public string Save()
    {
        if (_bytes is null)
        {
            _doc.EndPage();
            _doc.Close();
            _bytes = _stream.ToArray();
        }
        var path = Path.Combine(Path.GetTempPath(), "lume-teste-" + Guid.NewGuid().ToString("N") + ".pdf");
        File.WriteAllBytes(path, _bytes);
        return path;
    }

    public ConversionResult Convert()
    {
        var path = Save();
        try { return Converter.ConvertFile(path); }
        finally { File.Delete(path); }
    }
}
