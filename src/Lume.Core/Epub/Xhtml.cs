using System.Xml.Linq;
using Lume.Core.Model;

namespace Lume.Core.Epub;

/// <summary>Transforma blocos em XHTML. Todo texto passa pelo XLinq, então sai escapado.</summary>
public static class Xhtml
{
    public static readonly XNamespace Ns = "http://www.w3.org/1999/xhtml";
    public static readonly XNamespace Ops = "http://www.idpf.org/2007/ops";

    public static string Css(BookStyle s)
    {
        var font = s.Font switch { FontChoice.Serif => "body { font-family: Georgia, \"Times New Roman\", serif; }", FontChoice.SansSerif => "body { font-family: Helvetica, Arial, sans-serif; }", _ => "" };
        var indent = s.Indent switch { IndentChoice.Small => "1em", IndentChoice.None => "0", _ => "1.5em" };
        var height = s.Spacing switch { LineSpacing.Compact => "1.3", LineSpacing.Wide => "1.8", _ => "1.5" };
        var align = s.Align == TextAlignChoice.Left ? "left" : "justify";
        var gap = s.Indent == IndentChoice.None ? "0 0 0.6em" : "0";
        return $$"""
            {{font}}
            p { margin: {{gap}}; line-height: {{height}}; text-align: {{align}}; text-indent: {{indent}}; }
            h1 { text-align: center; font-size: 1.6em; margin: 2em 0 1.5em; }
            h1 .numero { display: block; font-size: .6em; font-weight: normal; text-transform: uppercase; margin-bottom: .6em; }
            h1 .sep { display: none; }
            h2 { text-align: center; font-size: 1.15em; margin: 1.5em 0 1em; }
            h1 + p, h2 + p, p.separator + p { text-indent: 0; }
            blockquote { margin: 1em 2em; }
            blockquote p { text-indent: 0; text-align: left; }
            p.separator { text-align: center; text-indent: 0; margin: 1.2em 0; }
            div.image { text-align: center; margin: 1em 0; }
            img { max-width: 100%; }
            aside { font-size: 0.85em; margin-top: 1em; }
            aside p { text-indent: 0; }
            """;
    }

    public static string Clean(string text) => string.Concat(text.EnumerateRunes()
        .Where(r => r.Value is 9 or 10 or 13 || r.Value >= 32 && r.Value is not (0xFFFE or 0xFFFF))
        .Select(r => r.ToString()));

    public static IEnumerable<XNode> Inline(string markup)
    {
        foreach (var run in InlineMarkup.Parse(markup))
        {
            if (run.NoteRef is { } note)
            {
                var n = SafeId(note);
                yield return new XElement(Ns + "sup", new XElement(Ns + "a",
                    new XAttribute(Ops + "type", "noteref"), new XAttribute("id", "ref" + n),
                    new XAttribute("href", "#note" + n), Clean(note)));
                continue;
            }
            object content = new XText(Clean(run.Text));
            if (run.Italic) content = new XElement(Ns + "em", content);
            if (run.Bold) content = new XElement(Ns + "strong", content);
            yield return (XNode)content;
        }
    }

    /// <summary>"Capítulo Um — Nome": o número vai em cima, menor. O travessão fica escondido, mas continua no texto.</summary>
    private static object Heading(string text)
    {
        var parts = text.Split(" — ", 2);
        if (parts.Length < 2 || !System.Text.RegularExpressions.Regex.IsMatch(parts[0], @"^(?:Cap[ií]tulo|Parte|Livro)\s+[\p{L}\d ]+$")) return Inline(text);
        return new object[]
        {
            new XElement(Ns + "span", new XAttribute("class", "numero"), Inline(parts[0])),
            new XElement(Ns + "span", new XAttribute("class", "sep"), " — "),
            Inline(parts[1])
        };
    }

    public static string SafeId(string s) => new(s.Where(char.IsLetterOrDigit).ToArray());

    public static IEnumerable<XElement> Body(Book book, Chapter chapter, Func<string, string?> imageSrc)
    {
        var notes = new List<XElement>();
        var refs = new HashSet<string>(chapter.Blocks.Where(book.IsVisible).SelectMany(b => InlineMarkup.Parse(b.Text)).Where(r => r.NoteRef != null).Select(r => SafeId(r.NoteRef!)));
        var noteIds = chapter.Blocks.Where(b => b.Type == BlockType.Footnote && book.IsVisible(b)).Select(b => SafeId(b.NoteId ?? b.Id)).ToHashSet();

        foreach (var block in chapter.Blocks.Where(book.IsVisible))
        {
            XElement E(string name, params object[] content) => new(Ns + name, new XAttribute("data-block", block.Id), content);
            switch (block.Type)
            {
                case BlockType.ChapterTitle: yield return E("h1", Heading(block.Text)); break;
                case BlockType.Subtitle: yield return E("h2", Inline(block.Text)); break;
                case BlockType.Quote:
                    yield return E("blockquote", block.Text.Split('\n').Select(l => new XElement(Ns + "p", Inline(l)))); break;
                case BlockType.Separator:
                    yield return E("p", new XAttribute("class", "separator"), block.Text.Length > 0 ? InlineMarkup.ToPlainText(block.Text) : "* * *"); break;
                case BlockType.Image when block.ImageId is { } id && imageSrc(id) is { } src:
                    yield return E("div", new XAttribute("class", "image"), new XElement(Ns + "img", new XAttribute("src", src), new XAttribute("alt", Clean(InlineMarkup.ToPlainText(block.Text))))); break;
                case BlockType.Footnote:
                    var n = SafeId(block.NoteId ?? block.Id);
                    var label = refs.Contains(n)
                        ? new XElement(Ns + "a", new XAttribute("href", "#ref" + n), Clean(block.NoteId ?? "*"))
                        : (object)Clean(block.NoteId ?? "*");
                    notes.Add(E("aside", new XAttribute(Ops + "type", "footnote"), new XAttribute("id", "note" + n),
                        new XElement(Ns + "p", label, ". ", Inline(block.Text))));
                    break;
                case BlockType.Paragraph: yield return E("p", Inline(block.Text)); break;
            }
        }
        // chamadas sem nota não podem virar link quebrado
        foreach (var missing in refs.Except(noteIds))
            notes.Add(new XElement(Ns + "aside", new XAttribute(Ops + "type", "footnote"), new XAttribute("id", "note" + missing), new XElement(Ns + "p", "(nota removida)")));
        foreach (var note in notes) yield return note;
    }

    public static XDocument Document(string title, string language, object head, params object[] body) => new(
        new XDocumentType("html", null, null, null),
        new XElement(Ns + "html", new XAttribute(XNamespace.Xmlns + "epub", Ops), new XAttribute("lang", language), new XAttribute(XNamespace.Xml + "lang", language),
            new XElement(Ns + "head", new XElement(Ns + "meta", new XAttribute("charset", "utf-8")), new XElement(Ns + "title", Clean(title)), head),
            new XElement(Ns + "body", body)));

    /// <summary>Página para o leitor: sem scripts do livro e sem acesso à rede.</summary>
    public static string Preview(Book book, Chapter chapter, string extraCss)
    {
        var csp = new XElement(Ns + "meta", new XAttribute("http-equiv", "Content-Security-Policy"),
            new XAttribute("content", "default-src 'none'; style-src 'unsafe-inline'; img-src data:"));
        var style = new XElement(Ns + "style", Css(book.Style) + "\n" + extraCss);
        var body = Body(book, chapter, id => book.Images.TryGetValue(id, out var i) && i.MediaType != "image/svg+xml" ? $"data:{i.MediaType};base64,{Convert.ToBase64String(i.Data)}" : null);
        var doc = Document(chapter.Title, book.Metadata.Language, new object[] { csp, style }, body.ToArray());
        return "<!DOCTYPE html>\n" + doc.Root!.ToString(SaveOptions.DisableFormatting);
    }
}
