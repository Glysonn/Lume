using System.Security.Cryptography;
using System.Text;
using Lume.Core.Model;

namespace Lume.Core.Epub;

/// <summary>Grava as mudanças de um EPUB aberto, preservando o arquivo como ele é sempre que der.</summary>
public static class EpubSave
{
    /// <summary>Resumo do texto e do estilo (sem os códigos internos), para saber se o miolo mudou.</summary>
    private static string Fingerprint(Book book)
    {
        var sb = new StringBuilder();
        sb.Append(book.Style.Font).Append(book.Style.Indent).Append(book.Style.Spacing).Append(book.Style.Align);
        foreach (var chapter in book.Chapters.Where(c => c.Blocks.Any(book.IsVisible)))
        {
            sb.Append('\u0001').Append(chapter.Title);
            foreach (var b in chapter.Blocks.Where(book.IsVisible))
                sb.Append('\u0002').Append(b.Type).Append('\u0003').Append(b.Text).Append('\u0003').Append(b.NoteId).Append('\u0003')
                  .Append(b.ImageId is { } id && book.Images.TryGetValue(id, out var img) ? Convert.ToHexString(SHA256.HashData(img.Data)) : "");
        }
        return sb.ToString();
    }

    public static bool TextChanged(Book book, string source) => Fingerprint(book) != Fingerprint(EpubReader.Read(source));

    /// <summary>Um EPUB nunca é gravado sobre um PDF: nem o de fora, nem a cópia, nem outro qualquer.</summary>
    public static void ProtectPdf(Book book, string target)
    {
        var full = Path.GetFullPath(target);
        bool Is(string? pdf) => pdf is not null && string.Equals(Path.GetFullPath(pdf), full, StringComparison.OrdinalIgnoreCase);
        if (Is(book.SourcePdfPath) || Is(book.OriginalPdfPath) || full.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) && File.Exists(full))
            throw new InvalidOperationException("Não é permitido gravar por cima do PDF original.");
    }

    /// <summary>
    /// Se só capa e dados mudaram, o miolo do original fica intacto; se o texto mudou, o livro é remontado.
    /// Ao gravar por cima do original, guarda antes uma cópia e devolve o caminho dela.
    /// <paramref name="cameFrom"/> é o arquivo de fora, quando <paramref name="source"/> é a cópia da biblioteca.
    /// </summary>
    public static string? Save(Book book, string source, string target, string backupFolder, string? cameFrom = null)
    {
        ProtectPdf(book, target);
        var original = EpubReader.Read(source);
        var textChanged = Fingerprint(book) != Fingerprint(original);

        string? backup = null;
        bool IsTarget(string? path) => path is not null && string.Equals(Path.GetFullPath(path), Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase);
        if ((IsTarget(source) || IsTarget(cameFrom)) && File.Exists(target))
        {
            Directory.CreateDirectory(backupFolder);
            var name = $"{Path.GetFileNameWithoutExtension(target)} {DateTime.Now:yyyy-MM-dd HH-mm-ss}";
            backup = Path.Combine(backupFolder, name + ".epub");
            for (var i = 2; File.Exists(backup); i++) backup = Path.Combine(backupFolder, $"{name} ({i}).epub");
            File.Copy(target, backup);
        }

        if (textChanged) EpubWriter.Write(book, target);
        else
        {
            var (now, before) = (book.Cover?.Data, original.Cover?.Data);
            var action = now is null ? before is null ? EpubMetadataEditor.CoverAction.Keep : EpubMetadataEditor.CoverAction.Remove
                : before is not null && now.AsSpan().SequenceEqual(before) ? EpubMetadataEditor.CoverAction.Keep : EpubMetadataEditor.CoverAction.Replace;
            EpubMetadataEditor.Save(source, target, book.Metadata, action, book.Cover);
        }
        return backup;
    }
}
