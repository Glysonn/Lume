using System.Xml;
using System.Xml.Linq;

namespace Lume.Core.Epub;

/// <summary>Um EPUB aberto na memória, com o OPF localizado.</summary>
public sealed class EpubPackage
{
    public required Dictionary<string, byte[]> Files { get; init; }
    public required string OpfPath { get; init; }
    public required XDocument Opf { get; init; }

    public sealed record Item(string Id, string Path, string MediaType, string Properties);

    public XElement Root => Opf.Root!;
    public XElement Metadata => Root.Element(Epub.Opf.Ns + "metadata") ?? throw new InvalidDataException("EPUB sem metadados.");
    public bool IsVersion3 => ((string?)Root.Attribute("version"))?.StartsWith('3') == true;

    public IReadOnlyList<Item> Manifest => Root.Element(Epub.Opf.Ns + "manifest")!.Elements(Epub.Opf.Ns + "item")
        .Select(e => new Item((string?)e.Attribute("id") ?? "", SafeZip.Resolve(OpfPath, (string?)e.Attribute("href") ?? "") ?? "",
            (string?)e.Attribute("media-type") ?? "", (string?)e.Attribute("properties") ?? "")).ToList();

    public Item? CoverItem
    {
        get
        {
            var items = Manifest;
            var named = Metadata.Elements(Epub.Opf.Ns + "meta").FirstOrDefault(m => (string?)m.Attribute("name") == "cover")?.Attribute("content")?.Value;
            return items.FirstOrDefault(i => i.Properties.Split(' ').Contains("cover-image"))
                   ?? items.FirstOrDefault(i => i.Id == named && i.MediaType.StartsWith("image/"));
        }
    }

    public static EpubPackage Open(string path)
    {
        using var stream = File.OpenRead(path);
        return Open(stream);
    }

    public static EpubPackage Open(Stream stream)
    {
        var files = SafeZip.Read(stream);
        if (files.ContainsKey("META-INF/rights.xml") || files.ContainsKey("META-INF/license.lcpl") || HasEncryptedContent(files))
            throw new InvalidDataException("Este EPUB tem proteção DRM. O Lume não abre arquivos protegidos.");
        if (!files.TryGetValue("META-INF/container.xml", out var container)) throw new InvalidDataException("Este arquivo não é um EPUB.");
        var opfPath = ParseXml(container).Descendants().FirstOrDefault(e => e.Name.LocalName == "rootfile")?.Attribute("full-path")?.Value;
        if (opfPath is null || !files.TryGetValue(opfPath, out var opf)) throw new InvalidDataException("EPUB sem o arquivo principal (OPF).");
        return new EpubPackage { Files = files, OpfPath = opfPath, Opf = ParseXml(opf) };
    }

    private static bool HasEncryptedContent(IReadOnlyDictionary<string, byte[]> files) =>
        files.TryGetValue("META-INF/encryption.xml", out var data)
        && ParseXml(data).Descendants().Where(e => e.Name.LocalName == "EncryptedData").Any(e =>
        {
            var target = e.Descendants().FirstOrDefault(x => x.Name.LocalName == "CipherReference")?.Attribute("URI")?.Value ?? "";
            return !(target.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase) || target.EndsWith(".otf", StringComparison.OrdinalIgnoreCase)
                     || target.EndsWith(".woff", StringComparison.OrdinalIgnoreCase) || target.EndsWith(".woff2", StringComparison.OrdinalIgnoreCase));
        });

    public static XDocument ParseXml(byte[] data)
    {
        // DTD ignorada: nada de entidades externas nem expansão em cascata
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null, MaxCharactersInDocument = 20_000_000 };
        using var reader = XmlReader.Create(new MemoryStream(data), settings);
        return XDocument.Load(reader, LoadOptions.PreserveWhitespace);
    }
}
