using System.Text.Json;
using Lume.Core.Epub;
using Lume.Core.Projects;
using Lume.Core.Reading;

namespace Lume.Core.Library;

/// <summary>
/// Traz para a biblioteca os recentes e os projetos de antes dela. Só copia: nada do que havia é mudado.
/// O que já veio fica anotado, então pode ser interrompida e repetida sem duplicar nem trazer de volta
/// um livro removido.
/// </summary>
public static class LibraryMigration
{
    public static void Run(ProjectStore store, BookLibrary library)
    {
        var listFile = Path.Combine(store.Folder, "migrados.json");
        var done = ReadList(listFile);
        var recents = store.LoadSettings().Recent;
        var projects = Path.Combine(store.Folder, "projetos");
        var reading = new ReadingStore(store.Folder);

        bool Is(string path, string extension) => path.EndsWith(extension, StringComparison.OrdinalIgnoreCase);

        // os projetos vêm antes dos EPUBs: é neles que estão as edições. Os usados por último, primeiro.
        var sources = recents.Where(r => Is(r.Path, ".lume")).Select(r => r.Path)
            .Concat(Directory.Exists(projects)
                ? new DirectoryInfo(projects).GetFiles("*.lume").OrderByDescending(f => f.LastWriteTimeUtc).Select(f => f.FullName) : [])
            .Concat(recents.Where(r => Is(r.Path, ".epub")).Select(r => r.Path))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        foreach (var source in sources)
        {
            if (done.Contains(source) || !File.Exists(source)) continue;
            try
            {
                var recent = recents.FirstOrDefault(r => BookLibrary.SamePath(r.Path, source));
                var used = recent?.Changed ?? File.GetLastWriteTime(source);
                var isProject = Is(source, ".lume");

                var book = isProject ? ProjectStore.Load(source) : EpubReader.Read(source);
                if (!isProject) book.SourceEpubPath = Path.GetFullPath(source);
                var original = isProject ? BookLibrary.OriginalOf(book) : Path.GetFullPath(source);

                // o mesmo original não entra duas vezes; o projeto a mais continua onde está
                var entry = library.FindByHash(BookLibrary.Hash(original ?? source))
                    ?? library.Add(book, original, isProject ? source : null, used);

                // a posição e os marcadores eram ligados ao caminho do EPUB ou do projeto
                reading.Copy(source, entry.Folder);
                if (book.SourceEpubPath is { } epub) reading.Copy(epub, entry.Folder);
                if (recent is not null || reading.Load(entry.Folder).Last is not null)
                {
                    var percent = reading.Load(entry.Folder).Last is { } place ? ReadingProgress.At(book, place).Percent : 0;
                    library.MarkRead(entry, percent, used);
                }

                done.Add(source);
                File.WriteAllText(listFile + ".parcial", JsonSerializer.Serialize(done));
                File.Move(listFile + ".parcial", listFile, overwrite: true);
            }
            // o que não abrir agora (arquivo com defeito, disco cheio) é tentado de novo na próxima vez
            catch (Exception ex) when (ex is not OutOfMemoryException) { }
        }
    }

    private static HashSet<string> ReadList(string path)
    {
        try
        {
            return new HashSet<string>(File.Exists(path) ? JsonSerializer.Deserialize<List<string>>(File.ReadAllText(path)) ?? [] : [], StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is JsonException or IOException) { return new(StringComparer.OrdinalIgnoreCase); }
    }
}
