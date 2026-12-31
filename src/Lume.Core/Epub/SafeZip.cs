using System.IO.Compression;

namespace Lume.Core.Epub;

/// <summary>Leitura de ZIP não confiável: sem caminhos que escapam, sem arquivos gigantes.</summary>
public static class SafeZip
{
    public const long MaxEntry = 64L * 1024 * 1024;
    public const long MaxTotal = 512L * 1024 * 1024;
    public const int MaxEntries = 10_000;

    public static Dictionary<string, byte[]> Read(Stream stream)
    {
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
        if (zip.Entries.Count > MaxEntries) throw new InvalidDataException("O arquivo tem itens demais.");
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        long total = 0;
        var buffer = new byte[81920];
        foreach (var entry in zip.Entries)
        {
            var name = entry.FullName;
            if (name.EndsWith('/')) continue;
            if (!IsSafe(name)) throw new InvalidDataException($"Caminho suspeito dentro do arquivo: {name}");
            using var source = entry.Open();
            using var target = new MemoryStream();
            int read;
            // o tamanho declarado no ZIP pode mentir: conta o que sai de verdade
            while ((read = source.Read(buffer, 0, buffer.Length)) > 0)
            {
                total += read;
                if (target.Length + read > MaxEntry || total > MaxTotal) throw new InvalidDataException("O arquivo é grande demais ao descompactar.");
                target.Write(buffer, 0, read);
            }
            files[name] = target.ToArray();
        }
        return files;
    }

    public static bool IsSafe(string name) =>
        name.Length > 0 && !name.StartsWith('/') && !name.Contains('\\') && !name.Contains(':')
        && !name.Split('/').Contains("..");

    /// <summary>Resolve um href relativo a um arquivo do pacote. Null se sair do pacote ou for externo.</summary>
    public static string? Resolve(string fromFile, string href)
    {
        var path = Uri.UnescapeDataString(href.Split('#')[0]);
        if (path.Length == 0) return fromFile;
        if (path.Contains(':') || path.StartsWith('/') || path.Contains('\\')) return null;
        var parts = fromFile.Split('/').SkipLast(1).ToList();
        foreach (var part in path.Split('/'))
        {
            if (part == "..") { if (parts.Count == 0) return null; parts.RemoveAt(parts.Count - 1); }
            else if (part is not ("." or "")) parts.Add(part);
        }
        return string.Join('/', parts);
    }
}
