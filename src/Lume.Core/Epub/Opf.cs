using System.Xml.Linq;
using Lume.Core.Model;

namespace Lume.Core.Epub;

/// <summary>Metadados no padrão EPUB (Dublin Core), com as extras do Calibre para séries.</summary>
public static class Opf
{
    public static readonly XNamespace Ns = "http://www.idpf.org/2007/opf";
    public static readonly XNamespace Dc = "http://purl.org/dc/elements/1.1/";

    public static IEnumerable<XElement> Metadata(BookMetadata m, bool version3)
    {
        XElement DcE(string name, string value, params object[] extra) => new(Dc + name, extra, Xhtml.Clean(value));
        XElement Meta(string name, string content) => new(Ns + "meta", new XAttribute("name", name), new XAttribute("content", Xhtml.Clean(content)));

        yield return DcE("title", m.Title);
        for (var i = 0; i < m.Authors.Count; i++)
        {
            var id = "author" + (i + 1);
            yield return version3 ? DcE("creator", m.Authors[i], new XAttribute("id", id))
                : DcE("creator", m.Authors[i], new XAttribute(Ns + "role", "aut"));
            if (version3)
                yield return new XElement(Ns + "meta", new XAttribute("refines", "#" + id), new XAttribute("property", "role"), new XAttribute("scheme", "marc:relators"), "aut");
        }
        yield return DcE("language", string.IsNullOrWhiteSpace(m.Language) ? "und" : m.Language);
        if (m.Publisher.Length > 0) yield return DcE("publisher", m.Publisher);
        if (m.Date.Length > 0) yield return DcE("date", m.Date);
        if (m.Description.Length > 0) yield return DcE("description", m.Description);
        foreach (var s in m.Subjects) yield return DcE("subject", s);
        if (m.Isbn.Length > 0) yield return DcE("identifier", "urn:isbn:" + m.Isbn.Replace("-", "").Replace(" ", ""));
        if (m.Series.Length > 0)
        {
            if (version3)
            {
                yield return new XElement(Ns + "meta", new XAttribute("property", "belongs-to-collection"), new XAttribute("id", "series"), Xhtml.Clean(m.Series));
                yield return new XElement(Ns + "meta", new XAttribute("refines", "#series"), new XAttribute("property", "collection-type"), "series");
                if (m.SeriesNumber.Length > 0)
                    yield return new XElement(Ns + "meta", new XAttribute("refines", "#series"), new XAttribute("property", "group-position"), Xhtml.Clean(m.SeriesNumber));
            }
            yield return Meta("calibre:series", m.Series);
            if (m.SeriesNumber.Length > 0) yield return Meta("calibre:series_index", m.SeriesNumber);
        }
        if (version3)
            yield return new XElement(Ns + "meta", new XAttribute("property", "dcterms:modified"), DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'"));
    }

    public static BookMetadata Read(XElement metadata, string? uniqueIdRef)
    {
        string One(string n) => metadata.Elements(Dc + n).FirstOrDefault()?.Value.Trim() ?? "";
        string? NamedMeta(string n) => metadata.Elements(Ns + "meta").FirstOrDefault(e => (string?)e.Attribute("name") == n)?.Attribute("content")?.Value;
        var collection = metadata.Elements(Ns + "meta").FirstOrDefault(e => (string?)e.Attribute("property") == "belongs-to-collection");
        var position = collection is null ? null : metadata.Elements(Ns + "meta").FirstOrDefault(e =>
            (string?)e.Attribute("refines") == "#" + (string?)collection.Attribute("id") && (string?)e.Attribute("property") == "group-position")?.Value;
        var ids = metadata.Elements(Dc + "identifier").ToList();
        var isbn = ids.Select(e => e.Value.Trim()).FirstOrDefault(v => v.StartsWith("urn:isbn:", StringComparison.OrdinalIgnoreCase) || v.StartsWith("isbn:", StringComparison.OrdinalIgnoreCase));
        var unique = ids.FirstOrDefault(e => (string?)e.Attribute("id") == uniqueIdRef) ?? ids.FirstOrDefault();

        return new BookMetadata
        {
            Title = One("title"),
            Authors = metadata.Elements(Dc + "creator").Select(e => e.Value.Trim()).Where(v => v.Length > 0).ToList(),
            Language = One("language"),
            Publisher = One("publisher"),
            Date = One("date"),
            Description = One("description"),
            Subjects = metadata.Elements(Dc + "subject").Select(e => e.Value.Trim()).ToList(),
            Isbn = isbn?[(isbn.LastIndexOf(':') + 1)..] ?? "",
            Series = collection?.Value ?? NamedMeta("calibre:series") ?? "",
            SeriesNumber = position ?? NamedMeta("calibre:series_index") ?? "",
            Identifier = unique?.Value.Trim() ?? "urn:uuid:" + Guid.NewGuid(),
        };
    }
}
