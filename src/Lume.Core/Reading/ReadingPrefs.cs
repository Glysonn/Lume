using System.Globalization;

namespace Lume.Core.Reading;

/// <summary>Como a pessoa gosta de ler. Vale para todos os livros e não muda o arquivo.</summary>
public sealed class ReadingPrefs
{
    public static readonly string[] Themes = ["Claro", "Sépia", "Cinza", "Escuro", "Preto"];
    public static readonly string[] Fonts = ["Serifada", "Sem serifa", "Mais legível", "Do livro"];

    public int Theme { get; set; }
    /// <summary>Filtro de luz azul, de 0 (desligado) a 100.</summary>
    public int Warmth { get; set; }
    /// <summary>Brilho da página, de 40 a 100.</summary>
    public int Brightness { get; set; } = 100;
    public int Font { get; set; }
    public int FontSize { get; set; } = 18;
    public double LineHeight { get; set; } = 1.65;
    /// <summary>Espaço extra entre letras, em centésimos da letra.</summary>
    public int LetterSpacing { get; set; }
    public int Margin { get; set; } = 48;
    /// <summary>Largura máxima de uma coluna de texto, em pontos.</summary>
    public int Width { get; set; } = 620;
    public bool TwoPages { get; set; } = true;
    public bool Justify { get; set; } = true;

    public (string Background, string Ink) Colors => Theme switch
    {
        1 => ("#f1e4c6", "#3a2f1d"), 2 => ("#d9d9d6", "#2a2a28"), 3 => ("#1f1f1d", "#d6d6cf"), 4 => ("#000000", "#b4b4ac"), _ => ("#fcfcfa", "#222220"),
    };

    /// <summary>Cor multiplicada sobre a página: tira o azul (filtro) e escurece (brilho). Branco não muda nada.</summary>
    public (byte R, byte G, byte B) Tint
    {
        get
        {
            var light = Math.Clamp(Brightness, 40, 100) / 100.0;
            var warm = Math.Clamp(Warmth, 0, 100) / 100.0;
            return ((byte)Math.Round(255 * light), (byte)Math.Round(255 * light * (1 - 0.25 * warm)), (byte)Math.Round(255 * light * (1 - 0.65 * warm)));
        }
    }

    public string Css()
    {
        var (background, ink) = Colors;
        var (r, g, b) = Tint;
        var font = Font switch { 0 => "Cambria, Georgia, serif", 1 => "\"Segoe UI\", Helvetica, Arial, sans-serif", 2 => "Verdana, Tahoma, sans-serif", _ => "" };
        var line = Math.Clamp(LineHeight, 1.2, 2.4).ToString("0.##", CultureInfo.InvariantCulture);
        var spacing = (Math.Clamp(LetterSpacing, 0, 12) / 100.0).ToString("0.##", CultureInfo.InvariantCulture);
        var align = Justify ? "justify" : "left";
        return $$"""
            :root { --n: 1; }
            {{(TwoPages ? "@media (min-width: 900px) { :root { --n: 2; } }" : "")}}
            html { background: {{background}}; color: {{ink}}; font-size: {{Math.Clamp(FontSize, 12, 40)}}px; overflow: hidden; }
            body { --p: max({{Math.Clamp(Margin, 12, 160)}}px, calc((100vw / var(--n) - {{Math.Clamp(Width, 360, 1000)}}px) / 2));
              margin: 0; padding: 28px var(--p); height: calc(100vh - 56px); column-width: calc(100vw / var(--n) - 2 * var(--p) - 1px);
              column-gap: calc(2 * var(--p)); column-fill: auto; overflow: visible; hyphens: auto; letter-spacing: {{spacing}}em; }
            {{(font.Length > 0 ? $"body {{ font-family: {font} !important; }}" : "")}}
            p, li { line-height: {{line}} !important; text-align: {{align}}; }
            blockquote p, p.separator { text-align: left; }
            p.separator { text-align: center; }
            h1 { margin: 1em 0 1.2em; }
            a { color: inherit; }
            mark { background: #e3a63a; color: #1d1d1b; }
            img { max-width: 100%; max-height: calc(100vh - 90px); }
            html::after { content: ''; position: fixed; inset: 0; z-index: 9; pointer-events: none; mix-blend-mode: multiply; background: rgb({{r}}, {{g}}, {{b}}); }
            """;
    }
}
