using Lume.Core.Conversion;
using Lume.Core.Editing;
using Lume.Core.Model;

namespace Lume.Tests;

/// <summary>Defeitos que se repetem no livro inteiro, montados com texto inventado.</summary>
public class BookPatternTests
{
    private static TextLine Line(string text, double y, bool italic = false, double size = 14, bool bold = false, double right = 480) =>
        new([new Span(text, size, bold, italic)], 72, right, y);

    /// <summary>Uma página em que os parágrafos são separados por espaço, sem recuo.</summary>
    private static PageText Page(int number, params (string Text, bool Italic)[] paragraphs) =>
        new(number, 612, 792, paragraphs.Select((p, i) => Line(p.Text, 100 + i * 32, p.Italic)).ToList(), []);

    /// <summary>Enchimento com linhas juntas, para o conversor conhecer o espaçamento normal.</summary>
    private static PageText Filler(int number) =>
        new(number, 612, 792, Enumerable.Range(0, 30).Select(i => Line("o vento do norte soprava forte sobre o porto velho", 90 + i * 17, right: 530)).ToList(), []);

    private static (string, bool)[] Speeches() => Enumerable.Range(1, 10)
        .Select(i => ($"Vou ao porto {i} — disse a menina.", true)).ToArray();

    [Fact]
    public void Repeated_italic_speeches_get_the_dash_back_and_can_be_undone()
    {
        var book = Converter.Convert([Filler(1), Page(2, [.. Speeches(), ("Quero ver o mar.", true), ("Chegou a noite.", false)])]).Book;

        Assert.Contains(book.AllBlocks, b => b.Text == "— Vou ao porto 1 — disse a menina.");
        var silent = book.AllBlocks.Single(b => b.Text == "— Quero ver o mar.");
        Assert.Contains(book.AllBlocks, b => b.Text == "Chegou a noite.");

        var editor = new BookEditor(book);
        editor.Revert(book.Suggestions.Where(s => s.BlockId == silent.Id).Select(s => s.Id).ToList());
        Assert.Contains(book.AllBlocks, b => b.Text == "*Quero ver o mar.*");
    }

    [Fact]
    public void A_single_italic_speech_stays_as_a_suggestion()
    {
        var book = Converter.Convert([Page(1, ("Vou ao porto — disse a menina.", true))]).Book;
        Assert.Equal("*Vou ao porto — disse a menina.*", book.AllBlocks.Single().Text);
        Assert.Equal(SuggestionState.Pending, Assert.Single(book.Suggestions).State);
    }

    [Fact]
    public void Repeated_broken_words_are_joined_but_verbs_with_pronouns_are_not()
    {
        var book = Converter.Convert([Page(1,
            ("O bar-co che-gou ao por-to com a ve-la ras-gada.", false),
            ("O barco chegou ao porto com a vela rasgada.", false),
            ("Ele esforçou-se para vê-la, abraçando-a e calou-se de repente.", false))]).Book;
        var text = string.Join(" ", book.AllBlocks.Select(b => b.Text));
        Assert.Contains("O barco chegou ao porto", text);
        Assert.Contains("esforçou-se para vê-la, abraçando-a e calou-se", text);
    }

    [Fact]
    public void Blank_space_separates_paragraphs_when_there_is_no_indent()
    {
        var page = Page(1, [("A menina chegou cedo.", false), ("O barco saiu tarde.", false), .. Enumerable.Range(1, 6).Select(i => ($"Passou o dia {i}.", false))]);
        var book = Converter.Convert([page, Filler(2)]).Book;
        Assert.Contains(book.AllBlocks, b => b.Text == "A menina chegou cedo.");
        Assert.Contains(book.AllBlocks, b => b.Text == "O barco saiu tarde.");
    }

    [Fact]
    public void Chapter_name_may_start_on_the_next_page_and_loses_the_all_caps()
    {
        var first = new PageText(1, 612, 792, [Line("Era uma vez um farol.", 100), Line("Capítulo Dois", 700, bold: true)], []);
        var second = new PageText(2, 612, 792, [Line("A CASA DO LAGO", 100, size: 20), Line("A torre era alta.", 140)], []);
        var book = Converter.Convert([first, second]).Book;
        Assert.Contains(book.Chapters, c => c.Title == "Capítulo Dois — A Casa do Lago");
    }

    [Fact]
    public void A_sentence_starting_with_parte_is_not_a_chapter()
    {
        var book = Converter.Convert([Page(1, ("parte do grupo ficou para depois", false))]).Book;
        Assert.Single(book.Chapters);
        Assert.DoesNotContain(book.AllBlocks, b => b.Type == BlockType.ChapterTitle);
    }

    [Fact]
    public void Translator_note_marked_at_the_end_becomes_a_footnote()
    {
        var book = Converter.Convert([Page(1, ("Era um pato. (Gíria do porto para novato. N. do T.)", false))]).Book;
        Assert.Contains(book.AllBlocks, b => b.Text == "Era um pato.[^1]");
        Assert.Contains(book.AllBlocks, b => b.Type == BlockType.Footnote && b.Text == "Gíria do porto para novato. (N. do T.)");
    }
}
