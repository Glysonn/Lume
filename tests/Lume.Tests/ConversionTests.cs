using Lume.Core.Conversion;
using Lume.Core.Model;

namespace Lume.Tests;

/// <summary>Um teste (ou mais) para cada problema real listado nos requisitos.</summary>
public class ConversionTests
{
    private static List<string> Paragraphs(ConversionResult r) =>
        r.Book.AllBlocks.Where(b => b.Type == BlockType.Paragraph).Select(b => InlineMarkup.ToPlainText(b.Text)).ToList();

    private static string All(ConversionResult r) => string.Join("\n", r.Book.AllBlocks.Select(b => InlineMarkup.ToPlainText(b.Text)));

    [Fact] // 1
    public void Dialogue_keeps_dash_and_is_not_italic()
    {
        var r = new TestPdf().Line("— Quem bateu na porta?", TestPdf.Indent).Line("– Fui eu.", TestPdf.Indent).Line("- Entre, então.", TestPdf.Indent).Convert();
        Assert.Equal(["— Quem bateu na porta?", "— Fui eu.", "— Entre, então."], Paragraphs(r));
        Assert.DoesNotContain(r.Book.AllBlocks, b => b.Text.Contains('*'));
    }

    [Fact] // 1
    public void Italic_speech_without_dash_becomes_suggestion_only()
    {
        var r = new TestPdf().Line("Ninguém sobe lá à noite, disse ela.", TestPdf.Indent, italic: true).Convert();
        var s = Assert.Single(r.Book.Suggestions, s => s.Kind == SuggestionKind.MissingDash);
        Assert.StartsWith("— Ninguém", s.After);
        Assert.StartsWith("*", r.Book.AllBlocks.Single().Text); // nada muda sozinho
    }

    [Fact] // 2
    public void Words_broken_at_line_end_are_joined()
    {
        var r = new TestPdf().Full("Ele chegou cedo e en-", TestPdf.Indent).Line("tão sorriu.").Convert();
        Assert.Contains("e", Paragraphs(r).Single());
        Assert.Contains("então sorriu", Paragraphs(r).Single());
    }

    [Fact] // 2
    public void Enclitics_and_compounds_keep_their_hyphen()
    {
        var r = new TestPdf().Full("O menino cresceu e tornou-", TestPdf.Indent).Full("se o dono do guarda-").Line("chuva e do arco-íris.").Convert();
        var text = Paragraphs(r).Single();
        Assert.Contains("tornou-se", text);
        Assert.Contains("guarda-chuva", text);
        Assert.Contains("arco-íris", text);
    }

    [Fact] // 2
    public void Hyphen_in_the_middle_of_a_line_is_suggested_not_changed()
    {
        var r = new TestPdf().Line("En-tão ele disse o nú- mero e então calou-se.", TestPdf.Indent).Convert();
        var broken = r.Book.Suggestions.Where(s => s.Kind == SuggestionKind.BrokenWord).Select(s => s.After).ToList();
        Assert.Contains("Então", broken);
        Assert.Contains("número", broken);
        Assert.Equal(2, broken.Count);
        Assert.Contains("nú- mero", All(r));
    }

    [Fact] // 3
    public void Paragraphs_cut_at_line_and_page_end_are_rejoined()
    {
        var r = new TestPdf()
            .Full("A tarde caía devagar sobre a vila e o", TestPdf.Indent)
            .Full("vento trazia o cheiro de sal enquanto a")
            .NewPage()
            .Line("gente voltava para casa.")
            .Line("Outro parágrafo começa aqui.", TestPdf.Indent)
            .Convert();
        var p = Paragraphs(r);
        Assert.Equal(2, p.Count);
        Assert.StartsWith("A tarde", p[0]);
        Assert.EndsWith("voltava para casa.", p[0]);
    }

    [Fact] // 4
    public void Two_line_chapter_title_becomes_one()
    {
        var r = new TestPdf()
            .Line("Capítulo Quatro", 160, size: 16, gap: 22).Line("O bilhete", 175, size: 14, gap: 30)
            .Line("Havia um papel dobrado sobre a mesa.", TestPdf.Indent)
            .Convert();
        var chapter = Assert.Single(r.Book.Chapters);
        Assert.Equal("Capítulo Quatro — O bilhete", chapter.Title);
        Assert.Equal(BlockType.ChapterTitle, chapter.Blocks[0].Type);
    }

    [Fact] // 5
    public void Headers_footers_page_numbers_and_old_toc_are_removed()
    {
        var pdf = new TestPdf()
            .Line("Sumário", 180, size: 14, gap: 30)
            .Line("Capítulo Um ................ 3").Line("Capítulo Dois ................ 9").Line("Capítulo Três ................ 15");
        for (var i = 1; i <= 4; i++)
            pdf.NewPage().At("O FAROL DE SANTA RITA", 25).At($"{i + 1}", 575, 205)
               .Full($"Trecho {Name(i)} da história, que começa com recuo e", TestPdf.Indent).Line("termina na segunda linha.");
        var r = pdf.Convert();
        var text = All(r);
        Assert.DoesNotContain("FAROL", text);
        Assert.DoesNotContain("Sumário", text);
        Assert.DoesNotContain("....", text);
        Assert.Equal(4, Paragraphs(r).Count);
        Assert.Contains(r.Removed, x => x.Reason == "número de página");
        Assert.Contains(r.Removed, x => x.Reason == "cabeçalho ou rodapé");
        Assert.Contains(r.Removed, x => x.Reason == "sumário antigo");
        static string Name(int i) => new[] { "", "primeiro", "segundo", "terceiro", "quarto" }[i];
    }

    [Fact] // 6
    public void Highlighter_marks_do_not_enter_the_book()
    {
        var r = new TestPdf().Highlight().Line("Esta frase foi marcada por um leitor.", TestPdf.Indent).Convert();
        var block = Assert.Single(r.Book.AllBlocks);
        Assert.Equal("Esta frase foi marcada por um leitor.", block.Text);
        Assert.Empty(r.Book.Images);
    }

    [Fact] // 7
    public void Translator_note_inside_paragraph_becomes_footnote()
    {
        var r = new TestPdf().Line("Andou uma légua (N. do T.: cerca de 6 km) até a vila.", TestPdf.Indent).Convert();
        var paragraph = r.Book.AllBlocks.First();
        var note = Assert.Single(r.Book.AllBlocks, b => b.Type == BlockType.Footnote);
        Assert.Equal("Andou uma légua[^1] até a vila.", paragraph.Text);
        Assert.Equal("cerca de 6 km", note.Text);
    }

    [Fact] // 8
    public void Reading_errors_are_only_suggestions()
    {
        var r = new TestPdf().Line("A maré subia e a rnaré descia de de novo.", TestPdf.Indent).Convert();
        var fixes = r.Book.Suggestions.Where(s => s.Kind == SuggestionKind.ReadingError).Select(s => s.After).ToList();
        Assert.Contains("maré", fixes);
        Assert.Contains("de", fixes);
        Assert.Contains("rnaré", All(r));
    }

    [Fact]
    public void Nothing_is_lost_and_the_pdf_is_untouched()
    {
        var path = new TestPdf()
            .Line("Capítulo Um", 170, size: 16, gap: 30)
            .Full("Uma frase comprida que atravessa a linha e con-", TestPdf.Indent).Line("tinua até o fim.")
            .Line("* * *", 190).Line("Depois do separador vem mais texto.", TestPdf.Indent).Save();
        var before = File.ReadAllBytes(path);
        var r = Converter.ConvertFile(path);
        Assert.Empty(r.Lost);
        Assert.Equal(before, File.ReadAllBytes(path));
        Assert.Contains(r.Book.AllBlocks, b => b.Type == BlockType.Separator);
        File.Delete(path);
    }

    [Fact]
    public void Audit_reports_text_that_disappeared()
    {
        var pages = new List<PageText> { new(1, 400, 600, [new TextLine([new Span("palavra sumida aqui", 11)], 50, 200, 100)], []) };
        var book = new Book { Chapters = [new Chapter { Blocks = [new Block { Text = "palavra aqui" }] }] };
        Assert.Equal(["página 1: sumida"], TextAudit.Missing(pages, book, []));
    }

    [Fact]
    public void Excluded_pages_are_not_converted()
    {
        var path = new TestPdf().Line("Primeira página.", TestPdf.Indent).NewPage().Line("Segunda página.", TestPdf.Indent).Save();
        var r = Converter.ConvertFile(path, excludedPages: new HashSet<int> { 1 });
        Assert.DoesNotContain("Primeira", All(r));
        File.Delete(path);
    }

    [Fact]
    public void Pdf_without_text_is_explained()
    {
        Assert.Throws<NoTextException>(() => new TestPdf().Convert());
    }

    [Fact]
    public void Conversion_can_be_cancelled()
    {
        var path = new TestPdf().Line("Texto.").Save();
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() => Converter.ConvertFile(path, ct: cts.Token));
        File.Delete(path);
    }
}
