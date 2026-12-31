using System.IO.Compression;
using System.Xml;

namespace Lume.Core.Epub;

/// <summary>Conferência própria e offline. Não substitui o epubcheck oficial.</summary>
public static class EpubValidator
{
    public static List<string> Validate(string path)
    {
        var problems = new List<string>();
        try
        {
            using (var zip = ZipFile.OpenRead(path))
                if (zip.Entries.FirstOrDefault()?.FullName != "mimetype")
                    problems.Add("O arquivo não começa com a identificação de EPUB.");

            var package = EpubPackage.Open(path);
            var manifest = package.Manifest;
            if (manifest.Select(i => i.Id).Distinct().Count() != manifest.Count) problems.Add("Há itens repetidos no índice interno.");
            foreach (var item in manifest.Where(i => !package.Files.ContainsKey(i.Path)))
                problems.Add($"Falta o arquivo {item.Path}.");
            var ids = manifest.Select(i => i.Id).ToHashSet();
            var spine = package.Root.Element(Opf.Ns + "spine")?.Elements().ToList() ?? [];
            if (spine.Count == 0) problems.Add("O livro não tem páginas.");
            if (spine.Any(s => !ids.Contains((string?)s.Attribute("idref") ?? ""))) problems.Add("A ordem de leitura aponta para algo que não existe.");
            if (string.IsNullOrWhiteSpace(Opf.Read(package.Metadata, null).Title)) problems.Add("O livro está sem título.");
            if (package.IsVersion3 && !manifest.Any(i => i.Properties.Split(' ').Contains("nav"))) problems.Add("Falta o sumário.");

            var anchors = new Dictionary<string, HashSet<string>>();
            var docs = manifest.Where(i => i.MediaType == "application/xhtml+xml" && package.Files.ContainsKey(i.Path))
                .Select(i => (i.Path, Doc: EpubPackage.ParseXml(package.Files[i.Path]))).ToList();
            foreach (var (p, doc) in docs)
                anchors[p] = doc.Descendants().Select(e => (string?)e.Attribute("id")).OfType<string>().ToHashSet();
            foreach (var (p, doc) in docs)
                foreach (var a in doc.Descendants().SelectMany(e => e.Attributes()).Where(a => a.Name.LocalName is "href" or "src"))
                {
                    if (a.Value.Contains("://") || a.Value.StartsWith("mailto:")) continue;
                    var target = SafeZip.Resolve(p, a.Value);
                    if (target is null || !package.Files.ContainsKey(target)) problems.Add($"Ligação quebrada em {p}: {a.Value}");
                    else if (a.Value.Split('#') is [_, var frag] && anchors.TryGetValue(target, out var set) && !set.Contains(frag))
                        problems.Add($"Ligação quebrada em {p}: {a.Value}");
                }
        }
        catch (Exception ex) when (ex is InvalidDataException or XmlException or IOException)
        {
            problems.Add("Não foi possível ler o EPUB: " + ex.Message);
        }
        return problems;
    }
}
