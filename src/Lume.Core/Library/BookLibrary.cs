using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Lume.Core.Epub;
using Lume.Core.Model;
using Lume.Core.Projects;
using SkiaSharp;

namespace Lume.Core.Library;

/// <summary>O que o livro.json guarda de cada livro.</summary>
public sealed class LibraryInfo
{
    public string Title { get; set; } = "";
    public List<string> Authors { get; set; } = [];
    /// <summary>"pdf" ou "epub".</summary>
    public string Format { get; set; } = "epub";
    /// <summary>SHA-256 do arquivo que entrou.</summary>
    public string Hash { get; set; } = "";
    /// <summary>Outros arquivos que são este mesmo livro (o projeto de onde veio, o EPUB salvo por cima).</summary>
    public List<string> OtherHashes { get; set; } = [];
    /// <summary>O arquivo de fora, de onde o livro veio.</summary>
    public string? SourcePath { get; set; }
    public DateTime Added { get; set; }
    public DateTime? LastRead { get; set; }
    public int Percent { get; set; }
    /// <summary>Imagem do livro que virou a miniatura, para só refazer quando a capa mudar.</summary>
    public string? CoverId { get; set; }
}

public sealed record LibraryBook(string Folder, LibraryInfo Info)
{
    public string ProjectPath => Path.Combine(Folder, "projeto.lume");
    public string OriginalCopy => Path.Combine(Folder, "original." + (Info.Format == "pdf" ? "pdf" : "epub"));
    public string CoverPath => Path.Combine(Folder, "capa.jpg");
}

/// <summary>A biblioteca: uma pasta por livro, com cópia própria de tudo. Não há índice central.</summary>
public sealed class BookLibrary(string folder, Action<string>? trash = null)
{
    private const string InfoFile = "livro.json";
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    private readonly Action<string> _trash = trash ?? RecycleBin.Send;
    private readonly Lock _gate = new();

    public string Folder { get; } = Path.GetFullPath(folder);

    /// <summary>Documentos\Biblioteca Lume; com LUME_DADOS, dentro dela, para testar sem tocar nos livros de quem usa.</summary>
    public static string DefaultFolder => Path.Combine(
        Environment.GetEnvironmentVariable("LUME_DADOS") is { Length: > 0 } other ? other
            : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments, Environment.SpecialFolderOption.Create),
        "Biblioteca Lume");

    public static string Hash(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    public List<LibraryBook> List()
    {
        var books = new List<LibraryBook>();
        if (!Directory.Exists(Folder)) return books;
        foreach (var dir in Directory.EnumerateDirectories(Folder))
            // pasta começada com ponto é um livro que ainda está sendo copiado
            if (!Path.GetFileName(dir).StartsWith('.') && ReadInfo(dir) is { } info) books.Add(new LibraryBook(dir, info));
        return books;
    }

    private static LibraryInfo? ReadInfo(string dir)
    {
        try
        {
            var path = Path.Combine(dir, InfoFile);
            if (!File.Exists(path) || new FileInfo(path).Length > 1_000_000) return null;
            var info = JsonSerializer.Deserialize<LibraryInfo>(File.ReadAllText(path), Json);
            if (info is null) return null;
            info.Title ??= "";
            info.Authors ??= [];
            info.OtherHashes ??= [];
            return info;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }

    private static void WriteInfo(string dir, LibraryInfo info)
    {
        var path = Path.Combine(dir, InfoFile);
        File.WriteAllBytes(path + ".parcial", JsonSerializer.SerializeToUtf8Bytes(info, Json));
        File.Move(path + ".parcial", path, overwrite: true);
    }

    /// <summary>O livro que é exatamente este arquivo.</summary>
    public LibraryBook? FindByHash(string hash) => List().FirstOrDefault(b => b.Info.Hash == hash || b.Info.OtherHashes.Contains(hash));

    /// <summary>Um livro que provavelmente é o mesmo: veio do mesmo lugar, ou tem o mesmo título e autor.</summary>
    public LibraryBook? FindSimilar(string title, IReadOnlyList<string> authors, string? sourcePath)
    {
        var (wanted, by) = (Simplify(title), Simplify(string.Join(' ', authors)));
        return List().FirstOrDefault(b =>
        {
            if (sourcePath is not null && SamePath(b.Info.SourcePath, sourcePath)) return true;
            if (wanted.Length == 0 || wanted == "sem titulo" || Simplify(b.Info.Title) != wanted) return false;
            var theirs = Simplify(string.Join(' ', b.Info.Authors));
            return by.Length == 0 || theirs.Length == 0 || by == theirs;
        });
    }

    private static string Simplify(string text)
    {
        var sb = new StringBuilder();
        foreach (var c in text.Normalize(NormalizationForm.FormD))
            if (char.IsLetterOrDigit(c)) sb.Append(char.ToLowerInvariant(c));
            else if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark && sb.Length > 0 && sb[^1] != ' ') sb.Append(' ');
        return sb.ToString().Trim();
    }

    public static bool SamePath(string? a, string? b) =>
        !string.IsNullOrEmpty(a) && !string.IsNullOrEmpty(b) && string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);

    /// <summary>O caminho fica dentro da biblioteca? Ali ninguém salva por fora.</summary>
    public bool Contains(string path) =>
        Path.GetFullPath(path).StartsWith(Path.TrimEndingDirectorySeparator(Folder) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    /// <summary>O PDF ou EPUB de onde o livro veio, se ainda estiver lá. Caminhos de rede não são seguidos.</summary>
    public static string? OriginalOf(Book book)
    {
        var (path, extension) = book.SourceEpubPath is { } epub ? (epub, ".epub") : (book.SourcePdfPath, ".pdf");
        return path is not null && !path.StartsWith(@"\\") && path.EndsWith(extension, StringComparison.OrdinalIgnoreCase) && File.Exists(path)
            ? Path.GetFullPath(path) : null;
    }

    /// <summary>
    /// Copia o livro para a biblioteca. <paramref name="original"/> é o PDF ou EPUB de fora (pode ter sumido) e
    /// <paramref name="project"/> o .lume de onde ele veio. Os arquivos de fora só são lidos.
    /// </summary>
    public LibraryBook Add(Book book, string? original, string? project = null, DateTime? added = null)
    {
        lock (_gate)
        {
            var id = Guid.NewGuid().ToString("N");
            var temp = Path.Combine(Folder, ".novo-" + id);
            Directory.CreateDirectory(temp);
            try
            {
                var info = new LibraryInfo
                {
                    Format = book.SourceEpubPath is null ? "pdf" : "epub",
                    Added = added ?? DateTime.Now,
                    SourcePath = original is null ? null : Path.GetFullPath(original),
                };
                var made = new LibraryBook(temp, info);
                if (original is not null) File.Copy(original, made.OriginalCopy);
                if (project is not null) File.Copy(project, made.ProjectPath);
                // um EPUB sem mudanças é lido da própria cópia; o que veio de PDF precisa do projeto
                else if (info.Format == "pdf") File.WriteAllBytes(made.ProjectPath, ProjectStore.Serialize(book));

                info.Hash = Hash(original is not null ? made.OriginalCopy : made.ProjectPath);
                if (project is not null) info.OtherHashes.Add(Hash(made.ProjectPath));
                info.Title = !string.IsNullOrWhiteSpace(book.Metadata.Title) ? book.Metadata.Title
                    : Path.GetFileNameWithoutExtension(original ?? project ?? "Sem título");
                info.Authors = book.Metadata.Authors.ToList();
                SetCover(made, book);
                WriteInfo(temp, info);

                var final = Path.Combine(Folder, id);
                Directory.Move(temp, final);
                return new LibraryBook(final, info);
            }
            catch
            {
                // sobra só a nossa cópia pela metade
                try { Directory.Delete(temp, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                throw;
            }
        }
    }

    /// <summary>Abre o livro a partir das cópias da biblioteca.</summary>
    public Book Open(LibraryBook entry)
    {
        var copy = entry.OriginalCopy;
        var hasCopy = File.Exists(copy);
        Book book;
        if (File.Exists(entry.ProjectPath)) book = ProjectStore.Load(entry.ProjectPath);
        else if (hasCopy && entry.Info.Format == "epub")
        {
            book = EpubReader.Read(copy);
            book.SourceEpubPath = copy;
        }
        else throw new InvalidDataException("Não há nada para abrir na pasta deste livro.");

        if (entry.Info.Format == "pdf")
        {
            book.OriginalPdfPath = entry.Info.SourcePath;
            if (hasCopy) book.SourcePdfPath = copy;
        }
        else if (hasCopy) book.SourceEpubPath = copy;
        return book;
    }

    /// <summary>Muda o livro.json, se o livro ainda existir.</summary>
    private void Change(LibraryBook entry, Action<LibraryInfo> change)
    {
        lock (_gate)
        {
            if (ReadInfo(entry.Folder) is not { } info) return;
            change(info);
            try { WriteInfo(entry.Folder, info); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* a estante desatualizada não pode travar o livro */ }
        }
    }

    /// <summary>Título, autor e capa mudaram no editor.</summary>
    public void Update(LibraryBook entry, Book book) => Change(entry, info =>
    {
        if (!string.IsNullOrWhiteSpace(book.Metadata.Title)) info.Title = book.Metadata.Title;
        info.Authors = book.Metadata.Authors.ToList();
        if (info.CoverId != book.CoverImageId) SetCover(entry with { Info = info }, book);
    });

    public void MarkRead(LibraryBook entry, int percent, DateTime? when = null) => Change(entry, info =>
    {
        info.Percent = Math.Clamp(percent, 0, 100);
        info.LastRead = when ?? DateTime.Now;
    });

    /// <summary>Guarda que esse arquivo, salvo pelo Lume, é o mesmo livro.</summary>
    public void SameBookAs(LibraryBook entry, string path)
    {
        var hash = Hash(path);
        Change(entry, info => { if (info.Hash != hash && !info.OtherHashes.Contains(hash)) info.OtherHashes.Add(hash); });
    }

    /// <summary>Manda a pasta do livro para a Lixeira. O arquivo de fora não é tocado.</summary>
    public void Remove(LibraryBook entry)
    {
        lock (_gate)
        {
            if (!Contains(entry.Folder) || !SamePath(Path.GetDirectoryName(entry.Folder), Folder))
                throw new InvalidOperationException("Essa pasta não é um livro da biblioteca.");
            _trash(entry.Folder);
        }
    }

    // ---- capa ----

    private const long MaxCoverPixels = 40_000_000;

    private static void SetCover(LibraryBook entry, Book book)
    {
        entry.Info.CoverId = book.CoverImageId;
        try
        {
            if (book.Cover is { } cover && Thumbnail(cover.Data) is { } small) File.WriteAllBytes(entry.CoverPath, small);
            else File.Delete(entry.CoverPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* sem miniatura, fica a capa lisa */ }
    }

    /// <summary>Miniatura em JPEG, ou nulo quando a imagem não abre ou é grande demais para abrir.</summary>
    public static byte[]? Thumbnail(byte[] data)
    {
        try
        {
            using var encoded = SKData.CreateCopy(data);
            using var codec = SKCodec.Create(encoded);
            // as medidas vêm do cabeçalho: conferidas antes de gastar memória com a imagem
            if (codec is null || (long)codec.Info.Width * codec.Info.Height > MaxCoverPixels) return null;
            using var source = SKBitmap.Decode(codec);
            if (source is null) return null;
            var scale = Math.Min(1f, Math.Min(360f / source.Width, 540f / source.Height));
            using var target = new SKBitmap(Math.Max(1, (int)(source.Width * scale)), Math.Max(1, (int)(source.Height * scale)));
            using (var canvas = new SKCanvas(target))
            {
                canvas.Clear(SKColors.White);
                using var image = SKImage.FromBitmap(source);
                canvas.DrawImage(image, SKRect.Create(target.Width, target.Height), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
            }
            using var jpeg = target.Encode(SKEncodedImageFormat.Jpeg, 85);
            return jpeg.ToArray();
        }
        catch (Exception) { return null; }
    }

    /// <summary>A miniatura guardada, só se for mesmo pequena.</summary>
    public static byte[]? ReadCover(LibraryBook entry)
    {
        try
        {
            var file = new FileInfo(entry.CoverPath);
            if (!file.Exists || file.Length > 2_000_000) return null;
            var data = File.ReadAllBytes(file.FullName);
            using var encoded = SKData.CreateCopy(data);
            using var codec = SKCodec.Create(encoded);
            return codec is { Info.Width: <= 720, Info.Height: <= 1080 } ? data : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }
}
