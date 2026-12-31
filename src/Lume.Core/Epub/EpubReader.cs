using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Lume.Core.Model;

namespace Lume.Core.Epub;

/// <summary>Traz um EPUB para o editor de blocos e avisa o que não dá para preservar.</summary>
public static partial class EpubReader
{
    public static Book Read(string path) => Read(EpubPackage.Open(path));

    public static Book Read(EpubPackage package)
    {
        var book = new Book
        {
            Metadata = Opf.Read(package.Metadata, (string?)package.Root.Attribute("unique-identifier")),
        };
        var warnings = new HashSet<string>();
        var manifest = package.Manifest;
        var byId = manifest.GroupBy(i => i.Id).ToDictionary(g => g.Key, g => g.First());
        var images = new Dictionary<string, string>();

        string? Image(string? path)
        {
            if (path is null || !package.Files.TryGetValue(path, out var data)) return null;
            if (BookImage.DetectType(data) is not { } type) { warnings.Add("imagens em formato não suportado (como SVG)"); return null; }
            return images.TryGetValue(path, out var id) ? id : images[path] = book.AddImage(data, type);
        }

        var cover = package.CoverItem;
        book.CoverImageId = Image(cover?.Path);
        var fromLume = package.Metadata.Elements(Opf.Ns + "meta").Any(m => (string?)m.Attribute("content") == "Lume");
        if (!fromLume)
        {
            if (manifest.Any(i => i.MediaType == "text/css")) warnings.Add("o visual original (CSS)");
            if (manifest.Any(i => i.MediaType.Contains("font"))) warnings.Add("fontes embutidas");
        }

        foreach (var itemref in package.Root.Element(Opf.Ns + "spine")?.Elements(Opf.Ns + "itemref") ?? [])
        {
            if (!byId.TryGetValue((string?)itemref.Attribute("idref") ?? "", out var item)) continue;
            if (item.Properties.Split(' ').Contains("nav") || item.Id == "cover-page" || !package.Files.TryGetValue(item.Path, out var data)) continue;
            XDocument doc;
            try { doc = EpubPackage.ParseXml(ReplaceEntities(data)); }
            catch (XmlException) { warnings.Add($"o arquivo {item.Path}, que está mal formado"); continue; }

            var body = doc.Root?.Elements().FirstOrDefault(e => e.Name.LocalName == "body");
            if (body is null) continue;
            var chapter = new Chapter();
            Walk(body, chapter);
            if (chapter.Blocks.Count == 0) continue;
            var heading = chapter.Blocks.FirstOrDefault(b => b.Type == BlockType.ChapterTitle) ?? chapter.Blocks.FirstOrDefault(b => b.Type == BlockType.Subtitle);
            chapter.Title = heading is null ? doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "title")?.Value.Trim() ?? "" : InlineMarkup.ToPlainText(heading.Text);
            book.Chapters.Add(chapter);

            void Walk(XElement parent, Chapter target)
            {
                foreach (var e in parent.Elements())
                {
                    var name = e.Name.LocalName;
                    var type = e.Attributes().FirstOrDefault(a => a.Name.LocalName == "type")?.Value;
                    void Add(BlockType t, string text, string? note = null)
                    {
                        if (text.Length > 0) target.Blocks.Add(new Block { Type = t, Text = text, NoteId = note });
                    }
                    void Images()
                    {
                        foreach (var img in e.DescendantsAndSelf().Where(x => x.Name.LocalName is "img" or "image"))
                        {
                            var src = (string?)img.Attribute("src") ?? img.Attributes().FirstOrDefault(a => a.Name.LocalName == "href")?.Value;
                            if (src is not null && Image(SafeZip.Resolve(item.Path, src)) is { } id)
                                target.Blocks.Add(new Block { Type = BlockType.Image, ImageId = id, Text = InlineMarkup.Escape((string?)img.Attribute("alt") ?? "") });
                        }
                    }

                    if (name == "aside" && type == "footnote")
                    {
                        var note = ((string?)e.Attribute("id") ?? "").Replace("note", "");
                        Add(BlockType.Footnote, NoteLabelRegex().Replace(Inline(e), ""), note);
                    }
                    else if (name == "h1") Add(BlockType.ChapterTitle, Heading(e));
                    else if (name is "h2" or "h3" or "h4" or "h5" or "h6") Add(BlockType.Subtitle, Inline(e));
                    else if (name == "p")
                    {
                        Images();
                        var text = Inline(e);
                        if (((string?)e.Attribute("class"))?.Contains("separator") == true || InlineMarkup.ToPlainText(text) is "* * *" or "***" or "⁂")
                            Add(BlockType.Separator, text);
                        else Add(BlockType.Paragraph, text);
                    }
                    else if (name == "blockquote")
                        Add(BlockType.Quote, string.Join("\n", e.Elements().Any(x => x.Name.LocalName == "p")
                            ? e.Elements().Select(Inline).Where(s => s.Length > 0) : [Inline(e)]));
                    else if (name == "hr") target.Blocks.Add(new Block { Type = BlockType.Separator });
                    else if (name is "img" or "svg") Images();
                    else if (name is "ul" or "ol" or "table" or "dl" or "pre" or "audio" or "video" or "math")
                    {
                        warnings.Add(name switch { "ul" or "ol" or "dl" => "listas", "table" => "tabelas", "pre" => "texto pré-formatado", _ => "áudio, vídeo ou fórmulas" });
                        foreach (var li in e.Descendants().Where(x => x.Name.LocalName is "li" or "tr" or "dt" or "dd")) Add(BlockType.Paragraph, Inline(li));
                        if (name == "pre") Add(BlockType.Paragraph, Inline(e));
                    }
                    else if (name is "script" or "style" or "iframe" or "object" or "form") warnings.Add("scripts ou conteúdo interativo (removidos por segurança)");
                    else if (e.Elements().Any(x => x.Name.LocalName is "p" or "div" or "h1" or "h2" or "h3" or "blockquote" or "img" or "section" or "aside" or "ul" or "ol" or "table" or "svg"))
                    {
                        if (e.Nodes().OfType<XText>().Any(t => !string.IsNullOrWhiteSpace(t.Value))) warnings.Add("texto solto entre parágrafos");
                        Walk(e, target);
                    }
                    else { Images(); Add(BlockType.Paragraph, Inline(e)); }
                }
            }
        }

        if (book.Chapters.Count == 0) throw new InvalidDataException("Não encontrei texto neste EPUB.");
        book.ImportWarnings = warnings.OrderBy(w => w).ToList();
        return book;
    }

    /// <summary>Título com o número numa linha própria ("Capítulo Um" sobre o nome) não pode voltar grudado.</summary>
    private static string Heading(XElement element)
    {
        var text = Inline(element);
        var first = element.Nodes().FirstOrDefault(n => n is not XText t || t.Value.Trim().Length > 0);
        var number = first switch
        {
            XText t => SpacesRegex().Replace(t.Value, " ").Trim(),
            XElement child => SpacesRegex().Replace(child.Value, " ").Trim(),
            _ => ""
        };
        if (!ChapterNumberRegex().IsMatch(number) || !InlineMarkup.ToPlainText(text).StartsWith(number, StringComparison.Ordinal)) return text;
        var at = text.IndexOf(number, StringComparison.Ordinal);
        if (at < 0) return text;
        var rest = text[(at + number.Length)..].TrimStart();
        return rest.Length == 0 || rest[0] is '—' or '–' or '-' or ':' or '.' ? text : text[..(at + number.Length)] + " — " + rest;
    }

    private static string Inline(XElement element)
    {
        var sb = new StringBuilder();
        void Visit(XElement e, bool bold, bool italic)
        {
            foreach (var node in e.Nodes())
            {
                if (node is XText t)
                {
                    var text = SpacesRegex().Replace(t.Value, " ");
                    if (text.Trim().Length == 0) { sb.Append(text); continue; }
                    var open = (bold ? "**" : "") + (italic ? "*" : "");
                    var close = (italic ? "*" : "") + (bold ? "**" : "");
                    var lead = text[0] == ' ' ? " " : "";
                    var tail = text[^1] == ' ' ? " " : "";
                    sb.Append(lead).Append(open).Append(InlineMarkup.Escape(text.Trim())).Append(close).Append(tail);
                }
                else if (node is XElement child)
                {
                    var n = child.Name.LocalName;
                    if (n is "script" or "style") continue;
                    if (n == "br") sb.Append(' ');
                    else if (child.Attributes().Any(a => a.Name.LocalName == "type" && a.Value == "noteref"))
                        sb.Append("[^").Append(((string?)child.Attribute("href") ?? "").Split("#note").Last()).Append(']');
                    else Visit(child, bold || n is "strong" or "b", italic || n is "em" or "i");
                }
            }
        }
        Visit(element, false, false);
        return SpacesRegex().Replace(sb.ToString(), " ").Trim();
    }

    private static byte[] ReplaceEntities(byte[] data)
    {
        // &nbsp; e companhia dependem da DTD, que não é carregada
        var text = Encoding.UTF8.GetString(data).TrimStart('\uFEFF');
        text = EntityRegex().Replace(text, m => m.Value is "&amp;" or "&lt;" or "&gt;" or "&quot;" or "&apos;"
            ? m.Value : System.Security.SecurityElement.Escape(System.Net.WebUtility.HtmlDecode(m.Value)) ?? "");
        return Encoding.UTF8.GetBytes(text);
    }

    [GeneratedRegex(@"^(?:cap[ií]tulo|parte|livro)\s+(?:\d+|[IVXLC]+|\p{L}+)$", RegexOptions.IgnoreCase)]
    private static partial Regex ChapterNumberRegex();
    [GeneratedRegex(@"&[a-zA-Z]+;")]
    private static partial Regex EntityRegex();
    [GeneratedRegex(@"[ \t\r\n]+")]
    private static partial Regex SpacesRegex();
    [GeneratedRegex(@"^(?:\[\^[^\]]*\]|[\w*]{1,4})\.\s+")]
    private static partial Regex NoteLabelRegex();
}
