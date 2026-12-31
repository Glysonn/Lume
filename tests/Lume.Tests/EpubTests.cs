using System.IO.Compression;
using Lume.Core.Conversion;
using Lume.Core.Epub;
using Lume.Core.Model;
using Lume.Core.Projects;

namespace Lume.Tests;

public sealed class EpubTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("lume-").FullName;
    public void Dispose() => Directory.Delete(_dir, true);
    private string File_(string name) => Path.Combine(_dir, name);
    private static readonly byte[] Png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");

    private static Book Sample()
    {
        var book = new Book();
        book.Metadata.Title = "O Farol <de> & Santa Rita";
        book.Metadata.Authors = ["Helena Duarte", "Caio Rezende"];
        book.Metadata.Series = "Marés";
        book.Metadata.SeriesNumber = "2";
        book.Metadata.Isbn = "978-0000000000";
        book.Metadata.Subjects = ["ficção", "mar"];
        book.CoverImageId = book.AddImage(Png, "image/png");
        book.Chapters.Add(new Chapter
        {
            Title = "A chegada",
            Blocks =
            [
                new Block { Type = BlockType.ChapterTitle, Text = "A chegada" },
                new Block { Text = "Texto com **negrito**, *itálico*, \\*asterisco\\* e nota[^1]." },
                new Block { Type = BlockType.Subtitle, Text = "Subtítulo" },
                new Block { Type = BlockType.Quote, Text = "Verso um\nVerso dois" },
                new Block { Type = BlockType.Separator },
                new Block { Type = BlockType.Image, ImageId = book.AddImage(Png, "image/png") },
                new Block { Type = BlockType.Footnote, NoteId = "1", Text = "Uma nota." },
            ]
        });
        return book;
    }

    [Fact]
    public void Written_epub_is_valid_and_reads_back()
    {
        var path = File_("a.epub");
        var book = Sample();
        EpubWriter.Write(book, path);
        Assert.Empty(EpubValidator.Validate(path));

        var read = EpubReader.Read(path);
        Assert.Equal(book.Metadata.Title, read.Metadata.Title);
        Assert.Equal(book.Metadata.Authors, read.Metadata.Authors);
        Assert.Equal(("Marés", "2", "9780000000000"), (read.Metadata.Series, read.Metadata.SeriesNumber, read.Metadata.Isbn));
        Assert.NotNull(read.Cover);
        Assert.Empty(read.ImportWarnings);
        var chapter = Assert.Single(read.Chapters);
        Assert.Equal(book.Chapters[0].Blocks.Select(b => b.Type), chapter.Blocks.Select(b => b.Type));
        Assert.Equal(book.Chapters[0].Blocks[1].Text, chapter.Blocks[1].Text);
        Assert.Equal("Uma nota.", chapter.Blocks[^1].Text);
    }

    [Fact]
    public void Removed_pages_stay_out_of_the_epub()
    {
        var book = Sample();
        book.Chapters[0].Blocks.Add(new Block { Text = "da página sete", SourcePage = 7 });
        book.RemovedPages.Add(7);
        EpubWriter.Write(book, File_("a.epub"));
        Assert.DoesNotContain(EpubReader.Read(File_("a.epub")).AllBlocks, b => b.Text.Contains("sete"));
    }

    [Fact]
    public void Never_writes_over_the_source_pdf()
    {
        var book = Sample();
        book.SourcePdfPath = File_("original.pdf");
        Assert.Throws<InvalidOperationException>(() => EpubWriter.Write(book, book.SourcePdfPath));
    }

    [Fact]
    public void Metadata_edit_keeps_text_bytes_and_source()
    {
        var source = File_("a.epub");
        var target = File_("a - cópia.epub");
        EpubWriter.Write(Sample(), source);
        var original = File.ReadAllBytes(source);
        var metadata = EpubReader.Read(source).Metadata;
        metadata.Title = "Outro título";
        EpubMetadataEditor.Save(source, target, metadata, EpubMetadataEditor.CoverAction.Remove);

        Assert.Equal(original, File.ReadAllBytes(source));
        Assert.Empty(EpubValidator.Validate(target));
        var before = EpubPackage.Open(source);
        var after = EpubPackage.Open(target);
        foreach (var (name, data) in before.Files.Where(f => f.Key != before.OpfPath))
            Assert.Equal(data, after.Files[name]);
        Assert.Equal("Outro título", EpubReader.Read(target).Metadata.Title);
        Assert.Null(after.CoverItem);
    }

    [Theory]
    [InlineData("../fora.txt")]
    [InlineData("/etc/passwd")]
    [InlineData("a\\..\\b")]
    [InlineData("C:/x")]
    public void Malicious_zip_paths_are_refused(string name)
    {
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
            zip.CreateEntry(name).Open().Dispose();
        ms.Position = 0;
        Assert.Throws<InvalidDataException>(() => SafeZip.Read(ms));
    }

    [Theory]
    [InlineData("OEBPS/capitulo.xhtml", true)]
    [InlineData("OEBPS/fonte.otf", false)]
    public void Encrypted_content_is_refused_but_obfuscated_fonts_are_not(string target, bool drm)
    {
        var path = File_("e.epub");
        EpubWriter.Write(Sample(), path);
        using (var zip = ZipFile.Open(path, ZipArchiveMode.Update))
        {
            using var w = new StreamWriter(zip.CreateEntry("META-INF/encryption.xml").Open());
            w.Write($"<encryption xmlns='urn:oasis:names:tc:opendocument:xmlns:container'><EncryptedData xmlns='http://www.w3.org/2001/04/xmlenc#'><CipherData><CipherReference URI='{target}'/></CipherData></EncryptedData></encryption>");
        }
        if (drm) Assert.Contains("DRM", Assert.Throws<InvalidDataException>(() => EpubReader.Read(path)).Message);
        else Assert.NotEmpty(EpubReader.Read(path).Chapters);
    }

    /// <summary>Critério de pronto: comparar o texto do PDF com o do EPUB salvo e listar o que sumiu.</summary>
    [Fact]
    public void Saved_epub_keeps_all_the_text_of_the_pdf()
    {
        var pdf = new TestPdf()
            .Line("Capítulo Um", 170, size: 16, gap: 30)
            .Full("O barco encostou no cais quando a tarde já se apagava e An-", TestPdf.Indent).Line("tônio desceu (N. do T.: nome comum) com uma mala.")
            .Line("— Quem vem lá? — perguntou a menina.", TestPdf.Indent)
            .Save();
        try
        {
            var pages = PdfExtractor.Extract(pdf);
            var result = Converter.Convert(pages);
            var path = File_("t.epub");
            EpubWriter.Write(result.Book, path);
            Assert.Empty(TextAudit.Missing(pages, EpubReader.Read(path), result.Removed));
        }
        finally { File.Delete(pdf); }
    }

    [Theory]
    [InlineData("<small>Capítulo Um</small>O Farol")]
    [InlineData("Capítulo Um<br/>O Farol")]
    public void Heading_with_the_number_on_its_own_line_is_not_glued(string heading)
    {
        var path = File_("h.epub");
        EpubWriter.Write(Sample(), path);
        using (var zip = ZipFile.Open(path, ZipArchiveMode.Update))
        {
            var entry = zip.Entries.First(e => e.FullName.EndsWith(".xhtml") && !e.FullName.EndsWith("nav.xhtml") && Text(e).Contains("<h1"));
            var changed = System.Text.RegularExpressions.Regex.Replace(Text(entry), "(<h1[^>]*>).*?</h1>", "$1" + heading + "</h1>");
            var name = entry.FullName;
            entry.Delete();
            using var w = new StreamWriter(zip.CreateEntry(name).Open());
            w.Write(changed);
        }
        Assert.Contains(EpubReader.Read(path).Chapters, c => c.Title == "Capítulo Um — O Farol");

        static string Text(ZipArchiveEntry e) { using var r = new StreamReader(e.Open()); return r.ReadToEnd(); }
    }

    [Fact]
    public void Saving_over_the_original_keeps_a_backup_and_leaves_the_text_alone_when_only_data_changed()
    {
        var path = File_("o.epub");
        EpubWriter.Write(Sample(), path);
        var before = File.ReadAllBytes(path);
        var book = EpubReader.Read(path);
        book.Metadata.Title = "Outro título";
        Assert.False(EpubSave.TextChanged(book, path));

        var backup = EpubSave.Save(book, path, path, File_("originais"));

        Assert.Equal(before, File.ReadAllBytes(backup!));
        Assert.Equal("Outro título", EpubReader.Read(path).Metadata.Title);
        static Dictionary<string, string> Pages(string file)
        {
            using var zip = ZipFile.OpenRead(file);
            return zip.Entries.Where(e => e.FullName.EndsWith(".xhtml")).ToDictionary(e => e.FullName, e => new StreamReader(e.Open()).ReadToEnd());
        }
        Assert.Equal(Pages(backup!), Pages(path));
    }

    [Fact]
    public void Saving_a_copy_with_new_text_rewrites_the_book_and_leaves_the_original()
    {
        var path = File_("o2.epub");
        EpubWriter.Write(Sample(), path);
        var before = File.ReadAllBytes(path);
        var book = EpubReader.Read(path);
        book.AllBlocks.First(b => b.Type == Lume.Core.Model.BlockType.Paragraph).Text = "Frase nova.";
        Assert.True(EpubSave.TextChanged(book, path));

        Assert.Null(EpubSave.Save(book, path, File_("copia.epub"), File_("originais")));

        Assert.Equal(before, File.ReadAllBytes(path));
        Assert.Contains(EpubReader.Read(File_("copia.epub")).AllBlocks, b => b.Text == "Frase nova.");
    }

    [Fact]
    public void Foreign_epub_warns_and_drops_scripts()
    {
        var path = File_("f.epub");
        using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
        {
            void Add(string name, string text) { using var w = new StreamWriter(zip.CreateEntry(name).Open()); w.Write(text); }
            Add("mimetype", "application/epub+zip");
            Add("META-INF/container.xml", "<container xmlns='urn:oasis:names:tc:opendocument:xmlns:container' version='1.0'><rootfiles><rootfile full-path='c.opf' media-type='application/oebps-package+xml'/></rootfiles></container>");
            Add("c.opf", "<package xmlns='http://www.idpf.org/2007/opf' version='2.0'><metadata xmlns:dc='http://purl.org/dc/elements/1.1/'><dc:title>De fora</dc:title></metadata><manifest><item id='a' href='a.xhtml' media-type='application/xhtml+xml'/></manifest><spine><itemref idref='a'/></spine></package>");
            Add("a.xhtml", "<!DOCTYPE html PUBLIC '-//W3C//DTD XHTML 1.1//EN' 'http://www.w3.org/TR/xhtml11/DTD/xhtml11.dtd'><html xmlns='http://www.w3.org/1999/xhtml'><body><h1>Um</h1><p>Olá&nbsp;mundo</p><script>fetch('http://x')</script><table><tr><td>célula</td></tr></table></body></html>");
        }
        var book = EpubReader.Read(path);
        Assert.DoesNotContain(book.AllBlocks, b => b.Text.Contains("fetch"));
        Assert.Contains("tabelas", book.ImportWarnings);
        Assert.Contains(book.ImportWarnings, w => w.StartsWith("scripts"));
        Assert.Contains(book.AllBlocks, b => b.Text == "célula");
    }

    [Fact]
    public void Preview_blocks_scripts_and_network()
    {
        var book = new Book { Chapters = [new Chapter { Blocks = [new Block { Text = "<script>alert(1)</script>" }] }] };
        var html = Xhtml.Preview(book, book.Chapters[0], "");
        Assert.Contains("default-src 'none'", html);
        Assert.DoesNotContain("<script>", html);
    }

    [Fact]
    public void Project_round_trips()
    {
        var store = new ProjectStore(_dir);
        var book = Sample();
        var path = store.NewProjectPath();
        store.Save(path, ProjectStore.Serialize(book));
        store.Remember(path, book, "Organizando");
        var loaded = ProjectStore.Load(path);
        Assert.Equal(book.Chapters[0].Blocks[1].Text, loaded.Chapters[0].Blocks[1].Text);
        Assert.Equal(Png, loaded.Cover!.Data);
        Assert.Equal(path, Assert.Single(store.LoadSettings().Recent).Path);
    }

    [Fact]
    public void Book_of_500_pages_converts_in_reasonable_time()
    {
        var pages = Enumerable.Range(1, 500).Select(n => new PageText(n, 420, 595,
            Enumerable.Range(0, 34).Select(i => new TextLine([new Span($"linha número {i} da página com algumas palavras para ocupar a largura toda", 11)], i % 8 == 0 ? 70 : 50, 370, 60 + i * 14)).ToList(), [])).ToList();
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var result = Converter.Convert(pages);
        EpubWriter.Write(result.Book, File_("grande.epub"));
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(30), $"levou {watch.Elapsed}");
        Assert.Empty(EpubValidator.Validate(File_("grande.epub")));
    }
}
