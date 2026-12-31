using SkiaSharp;

namespace Lume.Core.Model;

public enum BlockType { ChapterTitle, Subtitle, Paragraph, Quote, Image, Footnote, Separator }

public sealed class Block
{
    public string Id { get; set; } = NewId();
    public BlockType Type { get; set; } = BlockType.Paragraph;
    /// <summary>Texto com a marcação mínima de <see cref="InlineMarkup"/>.</summary>
    public string Text { get; set; } = "";
    public string? ImageId { get; set; }
    /// <summary>Número da nota (só para notas de rodapé), usado por [^n] no texto.</summary>
    public string? NoteId { get; set; }
    /// <summary>Página do PDF onde o bloco começa (0 = criado à mão).</summary>
    public int SourcePage { get; set; }

    public static string NewId() => "b" + Guid.NewGuid().ToString("N")[..12];
    public Block Clone() => (Block)MemberwiseClone();
}

public sealed class Chapter
{
    public string Id { get; set; } = "c" + Guid.NewGuid().ToString("N")[..12];
    public string Title { get; set; } = "";
    public List<Block> Blocks { get; set; } = [];
    public Chapter Clone() => new() { Id = Id, Title = Title, Blocks = Blocks.Select(b => b.Clone()).ToList() };
}

public sealed class BookMetadata
{
    public string Title { get; set; } = "Sem título";
    public List<string> Authors { get; set; } = [];
    public string Series { get; set; } = "";
    public string SeriesNumber { get; set; } = "";
    public string Publisher { get; set; } = "";
    public string Date { get; set; } = "";
    public string Language { get; set; } = "pt-BR";
    public string Isbn { get; set; } = "";
    public List<string> Subjects { get; set; } = [];
    public string Description { get; set; } = "";
    public string Identifier { get; set; } = "urn:uuid:" + Guid.NewGuid();
}

public enum FontChoice { Serif, Reader, SansSerif }
public enum IndentChoice { Medium, Small, None }
public enum LineSpacing { Normal, Compact, Wide }
public enum TextAlignChoice { Justified, Left }

public sealed class BookStyle
{
    public FontChoice Font { get; set; }
    public IndentChoice Indent { get; set; }
    public LineSpacing Spacing { get; set; }
    public TextAlignChoice Align { get; set; }
}

public sealed class BookImage
{
    public byte[] Data { get; set; } = [];
    public string MediaType { get; set; } = "image/png";
    public string Extension => MediaType switch { "image/jpeg" => "jpg", "image/gif" => "gif", "image/svg+xml" => "svg", _ => "png" };

    public static string? DetectType(ReadOnlySpan<byte> d) =>
        d.Length > 4 && d[0] == 0x89 && d[1] == 'P' ? "image/png"
        : d.Length > 3 && d[0] == 0xFF && d[1] == 0xD8 ? "image/jpeg"
        : d.Length > 3 && d[0] == 'G' && d[1] == 'I' && d[2] == 'F' ? "image/gif"
        : null;

    /// <summary>A imagem abre mesmo? Começar como PNG ou JPG não basta: o arquivo pode estar corrompido.</summary>
    public static bool IsReadable(byte[] data)
    {
        try
        {
            using var bitmap = SKBitmap.Decode(data);
            return bitmap is { Width: > 0, Height: > 0 };
        }
        catch (Exception) { return false; }
    }
}

public enum SuggestionKind { BrokenWord, MissingDash, ReadingError }
public enum SuggestionState { Pending, Accepted, Rejected }

public sealed class Suggestion
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public SuggestionKind Kind { get; set; }
    public string BlockId { get; set; } = "";
    public string Before { get; set; } = "";
    public string After { get; set; } = "";
    /// <summary>Trecho ao redor, só para mostrar.</summary>
    public string Context { get; set; } = "";
    public int Page { get; set; }
    public SuggestionState State { get; set; }
    /// <summary>Já aplicada na conversão, por ser um defeito repetido no livro todo. Pode ser desfeita.</summary>
    public bool Automatic { get; set; }
    /// <summary>Posição aproximada no texto do bloco.</summary>
    public int Offset { get; set; }
}

public sealed class Book
{
    public BookMetadata Metadata { get; set; } = new();
    public BookStyle Style { get; set; } = new();
    public List<Chapter> Chapters { get; set; } = [];
    public Dictionary<string, BookImage> Images { get; set; } = [];
    public string? CoverImageId { get; set; }
    public List<Suggestion> Suggestions { get; set; } = [];
    public HashSet<int> RemovedPages { get; set; } = [];
    public string? SourcePdfPath { get; set; }
    /// <summary>O PDF de fora, quando <see cref="SourcePdfPath"/> é a cópia da biblioteca. Também não se grava sobre ele.</summary>
    public string? OriginalPdfPath { get; set; }
    /// <summary>EPUB que está sendo editado, quando o livro não veio de um PDF.</summary>
    public string? SourceEpubPath { get; set; }
    public int PageCount { get; set; }
    /// <summary>O que o editor não consegue preservar de um EPUB de fora.</summary>
    public List<string> ImportWarnings { get; set; } = [];

    public IEnumerable<Block> AllBlocks => Chapters.SelectMany(c => c.Blocks);
    public bool IsVisible(Block b) => b.SourcePage == 0 || !RemovedPages.Contains(b.SourcePage);
    public BookImage? Cover => CoverImageId is { } id && Images.TryGetValue(id, out var img) ? img : null;

    public string AddImage(byte[] data, string mediaType)
    {
        var id = "img" + Guid.NewGuid().ToString("N")[..10];
        Images[id] = new BookImage { Data = data, MediaType = mediaType };
        return id;
    }
}
