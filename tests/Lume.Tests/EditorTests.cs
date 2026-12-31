using Lume.Core.Editing;
using Lume.Core.Model;

namespace Lume.Tests;

public class EditorTests
{
    private static BookEditor Editor(params string[] texts) => new(new Book
    {
        Chapters = [new Chapter { Title = "Um", Blocks = texts.Select(t => new Block { Text = t }).ToList() }]
    });

    private static string[] Texts(BookEditor e) => e.Book.AllBlocks.Select(b => b.Text).ToArray();
    private static string Id(BookEditor e, int i) => e.Book.Chapters[0].Blocks[i].Id;

    [Fact]
    public void Split_merge_undo_redo()
    {
        var e = Editor("um **dois três** quatro");
        e.Split(Id(e, 0), "um **dois ".Length);
        Assert.Equal(["um **dois**", "**três** quatro"], Texts(e));
        e.Merge([Id(e, 0)]);
        Assert.Single(Texts(e));
        e.Undo();
        Assert.Equal(2, Texts(e).Length);
        e.Undo();
        Assert.Equal(["um **dois três** quatro"], Texts(e));
        e.Redo();
        Assert.Equal(2, Texts(e).Length);
    }

    [Fact]
    public void Move_duplicate_delete()
    {
        var e = Editor("a", "b", "c");
        e.Move([Id(e, 2)], e.Book.Chapters[0].Id, Id(e, 0));
        Assert.Equal(["c", "a", "b"], Texts(e));
        e.Duplicate([Id(e, 0)]);
        Assert.Equal(["c", "c", "a", "b"], Texts(e));
        e.Delete([Id(e, 0), Id(e, 1)]);
        Assert.Equal(["a", "b"], Texts(e));
    }

    [Fact]
    public void Chapters_split_merge_rename()
    {
        var e = Editor("a", "Dois", "b");
        e.SplitChapterAt(Id(e, 1));
        Assert.Equal(["Um", "Dois"], e.Book.Chapters.Select(c => c.Title));
        e.RenameChapter(e.Book.Chapters[1].Id, "Segundo");
        Assert.Equal("Segundo", e.Book.Chapters[1].Blocks[0].Text);
        e.MergeChapterWithPrevious(e.Book.Chapters[1].Id);
        Assert.Equal(["a", "Segundo", "b"], Texts(e));
    }

    [Fact]
    public void Replace_all_keeps_markup_safe()
    {
        var e = Editor("Mar e mar", "o *mar*");
        Assert.Equal(3, e.ReplaceAll("mar", "rio*", false));
        Assert.Equal(["rio\\* e rio\\*", "o *rio\\**"], Texts(e));
    }

    [Fact]
    public void Suggestions_apply_only_when_accepted_and_can_be_undone()
    {
        var e = Editor("A rnaré subia.");
        e.Book.Suggestions.Add(new Suggestion { BlockId = Id(e, 0), Kind = SuggestionKind.ReadingError, Before = "rnaré", After = "maré" });
        var id = e.Book.Suggestions[0].Id;
        e.Resolve([id], accept: true);
        Assert.Equal(["A maré subia."], Texts(e));
        e.Undo();
        Assert.Equal(["A rnaré subia."], Texts(e));
        e.Resolve([id], accept: false);
        Assert.Equal(SuggestionState.Rejected, e.Book.Suggestions[0].State);
    }
}
