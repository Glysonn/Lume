using Lume.Core.Epub;
using Lume.Core.Library;
using Lume.Core.Model;
using Lume.Core.Projects;
using Lume.Core.Reading;
using SkiaSharp;

namespace Lume.Tests;

public sealed class LibraryTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("lume-biblioteca-").FullName;
    private readonly List<string> _trashed = [];
    private readonly BookLibrary _library;
    private readonly ProjectStore _store;

    public LibraryTests()
    {
        _store = new ProjectStore(Path.Combine(_root, "dados"));
        // no lugar da Lixeira, uma pasta do teste
        _library = new BookLibrary(Path.Combine(_root, "Biblioteca Lume"), folder =>
        {
            var to = Path.Combine(_root, "lixeira-" + _trashed.Count);
            Directory.Move(folder, to);
            _trashed.Add(to);
        });
    }

    public void Dispose() => Directory.Delete(_root, true);

    private static Book Sample(string title = "O Farol de Teste") => new()
    {
        Metadata = new() { Title = title, Authors = ["Ana Exemplo"] },
        Chapters = [new Chapter { Title = "Um", Blocks = [new Block { Text = new string('a', 2000) }] }, new Chapter { Title = "Dois", Blocks = [new Block { Text = new string('b', 2000) }] }],
    };

    private string Epub(string name, Book? book = null)
    {
        var path = Path.Combine(_root, name);
        EpubWriter.Write(book ?? Sample(), path);
        return path;
    }

    private (Book Book, string Path) Pdf(string name = "O Farol de Teste.pdf")
    {
        var path = Path.Combine(_root, name);
        var made = new TestPdf().Line("Uma página inventada para o teste.").Save();
        File.Move(made, path);
        var book = Sample();
        book.SourcePdfPath = path;
        return (book, path);
    }

    private LibraryBook AddEpub(string path)
    {
        var book = EpubReader.Read(path);
        book.SourceEpubPath = path;
        return _library.Add(book, path);
    }

    [Fact]
    public void AdicionaPdfComCopiaESemTocarNoOriginal()
    {
        var (book, path) = Pdf();
        var before = File.ReadAllBytes(path);

        var entry = _library.Add(book, path);

        Assert.Equal(before, File.ReadAllBytes(path));
        Assert.Equal(before, File.ReadAllBytes(entry.OriginalCopy));
        var listed = Assert.Single(_library.List());
        Assert.Equal("O Farol de Teste", listed.Info.Title);
        var opened = _library.Open(listed);
        Assert.Equal(entry.OriginalCopy, opened.SourcePdfPath);
        Assert.Equal(path, opened.OriginalPdfPath);
    }

    [Fact]
    public void AdicionaEpubEAbreDaCopiaMesmoSemODeFora()
    {
        var path = Epub("livro.epub");
        var entry = AddEpub(path);
        File.Delete(path);

        var opened = _library.Open(entry);
        Assert.Equal(entry.OriginalCopy, opened.SourceEpubPath);
        Assert.Equal(2, opened.Chapters.Count);
    }

    [Fact]
    public void ReconheceOMesmoArquivoEOProvavelMesmoLivro()
    {
        var path = Epub("livro.epub");
        AddEpub(path);
        var copy = Path.Combine(_root, "outro nome.epub");
        File.Copy(path, copy);

        Assert.NotNull(_library.FindByHash(BookLibrary.Hash(copy)));
        Assert.Null(_library.FindByHash(BookLibrary.Hash(Epub("diferente.epub", Sample("Outro")))));
        Assert.NotNull(_library.FindSimilar("o farol de TESTE", ["Ana Exemplo"], null));
        Assert.NotNull(_library.FindSimilar("Nome qualquer", [], path));
        Assert.Null(_library.FindSimilar("O Farol de Teste", ["Outra Pessoa"], null));
        Assert.Null(_library.FindSimilar("Outro livro", [], null));
    }

    [Fact]
    public void RemoverMandaAPastaParaALixeiraENaoTocaNoDeFora()
    {
        var (book, path) = Pdf();
        var before = File.ReadAllBytes(path);
        var entry = _library.Add(book, path);

        _library.Remove(entry);

        Assert.Empty(_library.List());
        Assert.True(File.Exists(Path.Combine(Assert.Single(_trashed), "original.pdf")));
        Assert.Equal(before, File.ReadAllBytes(path));
    }

    [Fact]
    public void SoRemovePastaDeDentroDaBiblioteca()
    {
        var outside = new LibraryBook(_root, new LibraryInfo());
        Assert.Throws<InvalidOperationException>(() => _library.Remove(outside));
        Assert.Throws<InvalidOperationException>(() => _library.Remove(outside with { Folder = _library.Folder }));
        Assert.Empty(_trashed);
    }

    [Fact]
    public void LixeiraDoWindowsTiraAPasta()
    {
        if (!OperatingSystem.IsWindows()) return;
        var folder = Directory.CreateDirectory(Path.Combine(_root, "lume-teste-lixeira")).FullName;
        File.WriteAllText(Path.Combine(folder, "a.txt"), "teste");

        RecycleBin.Send(folder);

        Assert.False(Directory.Exists(folder));
    }

    [Fact]
    public void RecusaGravarSobreOPdfDeForaESobreACopia()
    {
        var (book, path) = Pdf();
        var entry = _library.Add(book, path);
        var opened = _library.Open(entry);
        var before = File.ReadAllBytes(path);
        var source = Epub("fonte.epub");

        foreach (var target in new[] { path, entry.OriginalCopy })
        {
            Assert.Throws<InvalidOperationException>(() => EpubWriter.Write(opened, target));
            Assert.Throws<InvalidOperationException>(() => EpubSave.Save(opened, source, target, Path.Combine(_root, "guardados")));
            Assert.Equal(before, File.ReadAllBytes(target));
        }
        Assert.True(_library.Contains(entry.OriginalCopy));
        Assert.False(_library.Contains(path));
    }

    [Fact]
    public void SalvarPorCimaGravaNoArquivoDeOndeVeioEGuardaOAnterior()
    {
        var path = Epub("livro.epub");
        var before = File.ReadAllBytes(path);
        var entry = AddEpub(path);
        var book = _library.Open(entry);
        book.Chapters[0].Blocks[^1].Text = "texto novo";

        var backup = EpubSave.Save(book, entry.OriginalCopy, path, Path.Combine(_root, "guardados"), path);

        Assert.Equal(before, File.ReadAllBytes(backup!));
        Assert.Equal(before, File.ReadAllBytes(entry.OriginalCopy));
        Assert.Contains(EpubReader.Read(path).AllBlocks, b => b.Text == "texto novo");
        _library.SameBookAs(entry, path);
        Assert.NotNull(_library.FindByHash(BookLibrary.Hash(path)));
    }

    [Fact]
    public void MigraUmaVezPreservandoPosicoesMarcadoresEOsArquivos()
    {
        var reading = new ReadingStore(_store.Folder);
        // um EPUB só lido
        var read = Epub("lido.epub", Sample("Só Lido"));
        _store.Remember(read, EpubReader.Read(read), "Lendo");
        reading.Save(read, new ReadingData { Last = new Place(1, 0), Bookmarks = [new Bookmark(new Place(0, 0.5), "trecho")] });
        // um EPUB editado: o projeto é que vale, e a posição era do caminho do EPUB
        var edited = Epub("editado.epub", Sample("Editado"));
        var book = EpubReader.Read(edited);
        book.SourceEpubPath = edited;
        book.Metadata.Title = "Editado por mim";
        var project = _store.NewProjectPath();
        _store.Save(project, ProjectStore.Serialize(book));
        _store.Remember(project, book, "Editando");
        _store.Remember(edited, EpubReader.Read(edited), "Lendo");
        reading.Save(edited, new ReadingData { Last = new Place(1, 0.5) });
        // um PDF que sumiu do lugar, só na pasta de projetos
        var (gone, pdf) = Pdf("Sumido.pdf");
        gone.Metadata.Title = "Sumido";
        var other = _store.NewProjectPath();
        _store.Save(other, ProjectStore.Serialize(gone));
        File.Delete(pdf);
        reading.Save(other, new ReadingData { Last = new Place(0, 0.25) });
        // um projeto estragado não impede os outros
        File.WriteAllText(_store.NewProjectPath(), "lixo");

        var files = new[] { read, edited, project, other }.ToDictionary(p => p, File.ReadAllBytes);
        LibraryMigration.Run(_store, _library);
        LibraryMigration.Run(_store, _library);

        var books = _library.List().ToDictionary(b => b.Info.Title);
        Assert.Equal(["Editado por mim", "Sumido", "Só Lido"], books.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(50, books["Só Lido"].Info.Percent);
        Assert.Equal(75, books["Editado por mim"].Info.Percent);
        Assert.Equal(new Place(1, 0), reading.Load(books["Só Lido"].Folder).Last);
        Assert.Equal("trecho", Assert.Single(reading.Load(books["Só Lido"].Folder).Bookmarks).Snippet);
        Assert.Equal(new Place(1, 0.5), reading.Load(books["Editado por mim"].Folder).Last);
        Assert.Equal(new Place(0, 0.25), reading.Load(books["Sumido"].Folder).Last);
        Assert.False(File.Exists(books["Sumido"].OriginalCopy));
        Assert.Equal(2, _library.Open(books["Sumido"]).Chapters.Count);
        foreach (var (path, data) in files) Assert.Equal(data, File.ReadAllBytes(path));

        // removido não volta na próxima abertura
        _library.Remove(books["Só Lido"]);
        LibraryMigration.Run(_store, _library);
        Assert.Equal(2, _library.List().Count);
    }

    [Fact]
    public void MigracaoInterrompidaNaoDuplica()
    {
        var path = Epub("livro.epub");
        _store.Remember(path, EpubReader.Read(path), "Lendo");
        LibraryMigration.Run(_store, _library);
        // como se o app tivesse fechado antes de anotar o que já veio, no meio de uma cópia
        File.Delete(Path.Combine(_store.Folder, "migrados.json"));
        Directory.CreateDirectory(Path.Combine(_library.Folder, ".novo-pela-metade"));

        LibraryMigration.Run(_store, _library);

        Assert.Single(_library.List());
    }

    private static byte[] Png(int width, int height)
    {
        using var bitmap = new SKBitmap(width, height);
        bitmap.Erase(SKColors.DarkGreen);
        using var data = bitmap.Encode(SKEncodedImageFormat.Png, 90);
        return data.ToArray();
    }

    [Fact]
    public void CapaViraMiniaturaECapaRuimFicaSemMiniatura()
    {
        var book = Sample();
        book.CoverImageId = book.AddImage(Png(1200, 1800), "image/png");
        var (_, path) = Pdf();
        book.SourcePdfPath = path;
        var entry = _library.Add(book, path);
        using (var small = SKBitmap.Decode(BookLibrary.ReadCover(entry)))
            Assert.Equal((360, 540), (small.Width, small.Height));

        Assert.Null(BookLibrary.Thumbnail([0x89, (byte)'P', (byte)'N', (byte)'G', 1, 2, 3]));
        // um PNG que declara medidas enormes não chega a ser aberto
        var huge = Png(10, 10);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(huge.AsSpan(16), 60_000);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(huge.AsSpan(20), 60_000);
        Assert.Null(BookLibrary.Thumbnail(huge));

        File.WriteAllBytes(entry.CoverPath, [1, 2, 3]);
        Assert.Null(BookLibrary.ReadCover(entry));
    }
}
