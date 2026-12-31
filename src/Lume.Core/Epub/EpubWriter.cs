using System.IO.Compression;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Lume.Core.Model;

namespace Lume.Core.Epub;

/// <summary>Gera EPUB 3 (com toc.ncx para leitores antigos).</summary>
public static class EpubWriter
{
    private static readonly XNamespace Ncx = "http://www.daisy.org/z3986/2005/ncx/";
    private static readonly XNamespace Container = "urn:oasis:names:tc:opendocument:xmlns:container";

    public static void Write(Book book, string path)
    {
        // escreve ao lado e troca no fim: nunca deixa um EPUB pela metade
        if (book.SourcePdfPath is { } pdf && string.Equals(Path.GetFullPath(pdf), Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Não é permitido gravar por cima do PDF original.");
        var temp = path + ".parcial";
        using (var stream = File.Create(temp)) Write(book, stream);
        File.Move(temp, path, overwrite: true);
    }

    public static void Write(Book book, Stream output)
    {
        var chapters = book.Chapters.Where(c => c.Blocks.Any(book.IsVisible)).ToList();
        if (chapters.Count == 0) chapters = [new Chapter { Title = book.Metadata.Title, Blocks = [new Block()] }];
        var lang = string.IsNullOrWhiteSpace(book.Metadata.Language) ? "und" : book.Metadata.Language;

        using var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true);
        // "mimetype" precisa ser o primeiro e sem compressão
        using (var w = zip.CreateEntry("mimetype", CompressionLevel.NoCompression).Open())
            w.Write("application/epub+zip"u8);

        Xml(zip, "META-INF/container.xml", new XDocument(new XElement(Container + "container", new XAttribute("version", "1.0"),
            new XElement(Container + "rootfiles", new XElement(Container + "rootfile",
                new XAttribute("full-path", "OEBPS/content.opf"), new XAttribute("media-type", "application/oebps-package+xml"))))));
        Text(zip, "OEBPS/style.css", Xhtml.Css(book.Style));

        var manifest = new List<XElement>();
        var spine = new List<XElement>();
        XElement Item(string id, string href, string type, string? props = null) =>
            new(Opf.Ns + "item", new XAttribute("id", id), new XAttribute("href", href), new XAttribute("media-type", type), props is null ? null : new XAttribute("properties", props));

        manifest.Add(Item("css", "style.css", "text/css"));
        manifest.Add(Item("nav", "nav.xhtml", "application/xhtml+xml", "nav"));
        manifest.Add(Item("ncx", "toc.ncx", "application/x-dtbncx+xml"));

        var used = chapters.SelectMany(c => c.Blocks).Where(book.IsVisible).Where(b => b.ImageId != null).Select(b => b.ImageId!).ToHashSet();
        if (book.Cover is not null) used.Add(book.CoverImageId!);
        foreach (var id in used.Where(book.Images.ContainsKey))
        {
            var img = book.Images[id];
            Bytes(zip, $"OEBPS/images/{id}.{img.Extension}", img.Data);
            manifest.Add(Item(id, $"images/{id}.{img.Extension}", img.MediaType, id == book.CoverImageId ? "cover-image" : null));
        }
        string? Src(string id) => book.Images.TryGetValue(id, out var i) ? $"images/{id}.{i.Extension}" : null;
        var link = new XElement(Xhtml.Ns + "link", new XAttribute("rel", "stylesheet"), new XAttribute("type", "text/css"), new XAttribute("href", "style.css"));

        if (book.Cover is not null)
        {
            Xml(zip, "OEBPS/cover.xhtml", Xhtml.Document("Capa", lang, link,
                new XElement(Xhtml.Ns + "div", new XAttribute("class", "image"),
                    new XElement(Xhtml.Ns + "img", new XAttribute("src", Src(book.CoverImageId!)!), new XAttribute("alt", "Capa")))));
            manifest.Add(Item("cover-page", "cover.xhtml", "application/xhtml+xml"));
            spine.Add(new XElement(Opf.Ns + "itemref", new XAttribute("idref", "cover-page")));
        }

        var toc = new List<(string Title, string Href)>();
        for (var i = 0; i < chapters.Count; i++)
        {
            var name = $"cap{i + 1:000}.xhtml";
            var title = string.IsNullOrWhiteSpace(chapters[i].Title) ? $"Capítulo {i + 1}" : chapters[i].Title;
            var body = Xhtml.Body(book, chapters[i], Src).ToList();
            foreach (var e in body.DescendantsAndSelf()) e.Attribute("data-block")?.Remove();
            Xml(zip, "OEBPS/" + name, Xhtml.Document(title, lang, link, body.ToArray()));
            manifest.Add(Item($"cap{i + 1}", name, "application/xhtml+xml"));
            spine.Add(new XElement(Opf.Ns + "itemref", new XAttribute("idref", $"cap{i + 1}")));
            toc.Add((Xhtml.Clean(title), name));
        }

        Xml(zip, "OEBPS/nav.xhtml", Xhtml.Document("Sumário", lang, link,
            new XElement(Xhtml.Ns + "nav", new XAttribute(Xhtml.Ops + "type", "toc"),
                new XElement(Xhtml.Ns + "h1", "Sumário"),
                new XElement(Xhtml.Ns + "ol", toc.Select(t => new XElement(Xhtml.Ns + "li", new XElement(Xhtml.Ns + "a", new XAttribute("href", t.Href), t.Title)))))));

        Xml(zip, "OEBPS/toc.ncx", new XDocument(new XElement(Ncx + "ncx", new XAttribute("version", "2005-1"),
            new XElement(Ncx + "head", new XElement(Ncx + "meta", new XAttribute("name", "dtb:uid"), new XAttribute("content", book.Metadata.Identifier))),
            new XElement(Ncx + "docTitle", new XElement(Ncx + "text", Xhtml.Clean(book.Metadata.Title))),
            new XElement(Ncx + "navMap", toc.Select((t, i) => new XElement(Ncx + "navPoint", new XAttribute("id", "n" + (i + 1)), new XAttribute("playOrder", i + 1),
                new XElement(Ncx + "navLabel", new XElement(Ncx + "text", t.Title)),
                new XElement(Ncx + "content", new XAttribute("src", t.Href))))))));

        var metadata = new XElement(Opf.Ns + "metadata", new XAttribute(XNamespace.Xmlns + "dc", Opf.Dc), new XAttribute(XNamespace.Xmlns + "opf", Opf.Ns),
            new XElement(Opf.Dc + "identifier", new XAttribute("id", "uid"), book.Metadata.Identifier),
            Opf.Metadata(book.Metadata, version3: true),
            new XElement(Opf.Ns + "meta", new XAttribute("name", "generator"), new XAttribute("content", "Lume")),
            book.Cover is null ? null : new XElement(Opf.Ns + "meta", new XAttribute("name", "cover"), new XAttribute("content", book.CoverImageId!)));

        Xml(zip, "OEBPS/content.opf", new XDocument(new XElement(Opf.Ns + "package", new XAttribute("version", "3.0"), new XAttribute("unique-identifier", "uid"),
            metadata, new XElement(Opf.Ns + "manifest", manifest), new XElement(Opf.Ns + "spine", new XAttribute("toc", "ncx"), spine))));
    }

    private static void Bytes(ZipArchive zip, string name, byte[] data)
    {
        using var s = zip.CreateEntry(name, CompressionLevel.Optimal).Open();
        s.Write(data);
    }

    private static void Text(ZipArchive zip, string name, string text) => Bytes(zip, name, Encoding.UTF8.GetBytes(text));

    internal static byte[] Serialize(XDocument doc)
    {
        using var ms = new MemoryStream();
        using (var xml = XmlWriter.Create(ms, new XmlWriterSettings { Encoding = new UTF8Encoding(false) }))
            doc.Save(xml);
        return ms.ToArray();
    }

    private static void Xml(ZipArchive zip, string name, XDocument doc) => Bytes(zip, name, Serialize(doc));
}
