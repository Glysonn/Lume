using Lume.Core.Model;
using Lume.Core.Reading;

namespace Lume.Tests;

public class ReadingTests
{
    private static Book Sample(params string[] paragraphs) => new()
    {
        Chapters = [new Chapter { Title = "Um", Blocks = paragraphs.Select((p, i) => new Block { Text = p, SourcePage = i + 1 }).ToList() }]
    };

    [Fact]
    public void Search_ignores_case_accents_and_markup()
    {
        var hits = BookSearch.Find(Sample("A **Árvore** e outra arvore.", "Nada aqui."), "arvore");
        Assert.Equal(["Árvore", "arvore"], hits.Select(h => h.Match));
        Assert.All(hits, h => Assert.Equal(0, h.Nth));
    }

    [Fact]
    public void Search_counts_repeats_and_skips_removed_pages()
    {
        var book = Sample("mar e mar", "mar escondido");
        book.RemovedPages.Add(2);
        Assert.Equal([0, 1], BookSearch.Find(book, "mar").Select(h => h.Nth));
        Assert.Empty(BookSearch.Find(book, "m"));
    }

    [Fact]
    public void Place_and_bookmarks_are_remembered_per_book()
    {
        var folder = Path.Combine(Path.GetTempPath(), "lume-teste-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new ReadingStore(folder);
            store.Save("a.epub", new ReadingData { Last = new Place(3, 0.5), Bookmarks = [new Bookmark(new Place(1, 0), "começo")] });
            var read = new ReadingStore(folder).Load("a.epub");
            Assert.Equal(new Place(3, 0.5), read.Last);
            Assert.Equal("começo", Assert.Single(read.Bookmarks).Snippet);
            Assert.Null(store.Load("b.epub").Last);
        }
        finally { Directory.Delete(folder, true); }
    }

    [Theory]
    [InlineData("fulano_123@kindle.com", true)]
    [InlineData("fulano@kindle", false)]
    [InlineData("a@b.com&body=x", false)]
    [InlineData("", false)]
    public void Kindle_address_is_checked(string email, bool ok) => Assert.Equal(ok, KindleMail.IsAddress(email));

    [Fact]
    public void Kindle_message_carries_the_book_as_attachment()
    {
        var file = Path.GetTempFileName();
        try
        {
            using var message = KindleSender.Message("a@gmail.com", "b@kindle.com", "Meu: livro", file);
            Assert.Equal("b@kindle.com", Assert.Single(message.To).Address);
            var attachment = Assert.Single(message.Attachments);
            Assert.EndsWith(".epub", attachment.Name);
            Assert.Equal("application/epub+zip", attachment.ContentType.MediaType);
        }
        finally { File.Delete(file); }
    }

    [Fact]
    public void Draft_links_carry_address_and_title() =>
        Assert.Equal("https://mail.google.com/mail/?view=cm&fs=1&to=a%40kindle.com&su=Meu%20livro", KindleMail.Gmail("a@kindle.com", "Meu livro"));
}
