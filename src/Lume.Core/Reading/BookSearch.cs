using System.Globalization;
using Lume.Core.Model;

namespace Lume.Core.Reading;

/// <summary>Um trecho encontrado. <see cref="Nth"/> diz qual das ocorrências do bloco é (começa em 0).</summary>
public sealed record SearchHit(int Chapter, string BlockId, string Match, int Nth, string Snippet);

public static class BookSearch
{
    private const CompareOptions Loose = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;

    /// <summary>Procura no livro sem diferenciar maiúsculas nem acentos ("arvore" acha "Árvore").</summary>
    public static List<SearchHit> Find(Book book, string term, int limit = 500)
    {
        var hits = new List<SearchHit>();
        term = term.Trim();
        if (term.Length < 2) return hits;
        var compare = CultureInfo.InvariantCulture.CompareInfo;

        for (var c = 0; c < book.Chapters.Count; c++)
            foreach (var block in book.Chapters[c].Blocks.Where(book.IsVisible))
            {
                var text = InlineMarkup.ToPlainText(block.Text);
                var seen = new Dictionary<string, int>();
                var from = 0;
                while (from < text.Length)
                {
                    var at = compare.IndexOf(text.AsSpan(from), term, Loose, out var length);
                    if (at < 0 || length == 0) break;
                    at += from;
                    var match = text.Substring(at, length);
                    var nth = seen.GetValueOrDefault(match);
                    seen[match] = nth + 1;
                    var start = Math.Max(0, at - 30);
                    hits.Add(new SearchHit(c, block.Id, match, nth, text.Substring(start, Math.Min(text.Length - start, length + 60))));
                    if (hits.Count >= limit) return hits;
                    from = at + length;
                }
            }
        return hits;
    }
}
