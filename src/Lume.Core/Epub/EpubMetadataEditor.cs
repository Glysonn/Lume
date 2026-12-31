using System.IO.Compression;
using System.Xml.Linq;
using Lume.Core.Model;

namespace Lume.Core.Epub;

/// <summary>Troca metadados e capa de um EPUB pronto sem tocar no texto: só o OPF e a imagem mudam.</summary>
public static class EpubMetadataEditor
{
    public enum CoverAction { Keep, Replace, Remove }

    public static void Save(string source, string target, BookMetadata metadata, CoverAction coverAction = CoverAction.Keep, BookImage? cover = null)
    {
        var package = EpubPackage.Open(source);
        var meta = package.Metadata;
        var uniqueRef = (string?)package.Root.Attribute("unique-identifier");
        var oldCover = package.CoverItem;

        // remove só o que o Lume regrava; o resto (inclusive metadados desconhecidos) fica
        var names = new[] { "title", "creator", "language", "publisher", "date", "description", "subject" };
        var dropped = meta.Elements().Where(e => e.Name.Namespace == Opf.Dc && names.Contains(e.Name.LocalName)).ToList();
        dropped.AddRange(meta.Elements(Opf.Dc + "identifier").Where(e => (string?)e.Attribute("id") != uniqueRef && e.Value.Contains("isbn", StringComparison.OrdinalIgnoreCase)));
        dropped.AddRange(meta.Elements(Opf.Ns + "meta").Where(e =>
            (string?)e.Attribute("name") is "calibre:series" or "calibre:series_index"
            || (string?)e.Attribute("property") is "belongs-to-collection" or "dcterms:modified"));
        var gone = dropped.Select(e => "#" + (string?)e.Attribute("id")).Where(s => s.Length > 1).ToHashSet();
        dropped.AddRange(meta.Elements(Opf.Ns + "meta").Where(e => gone.Contains((string?)e.Attribute("refines") ?? "")));
        foreach (var e in dropped.Distinct().ToList()) e.Remove();

        var fresh = Opf.Metadata(metadata, package.IsVersion3).ToList();
        if (meta.Elements(Opf.Dc + "identifier").Any(e => e.Value.Contains("isbn", StringComparison.OrdinalIgnoreCase)))
            fresh.RemoveAll(e => e.Name == Opf.Dc + "identifier");
        meta.Add(fresh);

        var files = package.Files;
        var manifest = package.Root.Element(Opf.Ns + "manifest")!;
        if (coverAction == CoverAction.Replace && cover is not null)
        {
            var folder = package.OpfPath.Contains('/') ? package.OpfPath[..(package.OpfPath.LastIndexOf('/') + 1)] : "";
            if (oldCover is not null && oldCover.MediaType == cover.MediaType && files.ContainsKey(oldCover.Path))
                files[oldCover.Path] = cover.Data;
            else
            {
                if (oldCover is not null) Unmark(manifest, meta, oldCover.Id);
                var id = "lume-cover-" + Guid.NewGuid().ToString("N")[..6];
                var href = $"{id}.{cover.Extension}";
                files[folder + href] = cover.Data;
                manifest.Add(new XElement(Opf.Ns + "item", new XAttribute("id", id), new XAttribute("href", href), new XAttribute("media-type", cover.MediaType),
                    package.IsVersion3 ? new XAttribute("properties", "cover-image") : null));
                meta.Add(new XElement(Opf.Ns + "meta", new XAttribute("name", "cover"), new XAttribute("content", id)));
            }
        }
        else if (coverAction == CoverAction.Remove && oldCover is not null)
            // a imagem continua no pacote (uma página pode usá-la); só deixa de ser a capa
            Unmark(manifest, meta, oldCover.Id);

        files[package.OpfPath] = EpubWriter.Serialize(package.Opf);

        var temp = target + ".parcial";
        using (var stream = File.Create(temp))
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create))
        {
            using (var w = zip.CreateEntry("mimetype", CompressionLevel.NoCompression).Open()) w.Write("application/epub+zip"u8);
            foreach (var (name, data) in files.Where(f => f.Key != "mimetype"))
            {
                using var s = zip.CreateEntry(name, CompressionLevel.Optimal).Open();
                s.Write(data);
            }
        }
        File.Move(temp, target, overwrite: true);
    }

    private static void Unmark(XElement manifest, XElement meta, string id)
    {
        var item = manifest.Elements(Opf.Ns + "item").FirstOrDefault(e => (string?)e.Attribute("id") == id);
        var props = string.Join(' ', ((string?)item?.Attribute("properties") ?? "").Split(' ').Where(p => p != "cover-image"));
        item?.SetAttributeValue("properties", props.Length == 0 ? null : props);
        meta.Elements(Opf.Ns + "meta").Where(e => (string?)e.Attribute("name") == "cover").Remove();
    }
}
