using System.Text.RegularExpressions;
using Lume.Core.Model;

namespace Lume.Core.Conversion;

/// <summary>Compara o texto do PDF com o do livro e lista o que sumiu sem explicação.</summary>
public static partial class TextAudit
{
    public static List<string> Missing(IReadOnlyList<PageText> pages, Book book, IReadOnlyList<RemovedText> removed)
    {
        // compara só letras e números, na ordem: hífens e quebras de linha não contam
        var haveText = string.Join(" ", book.Chapters.SelectMany(c => c.Blocks).Select(b => InlineMarkup.ToPlainText(b.Text)));
        var have = Letters(haveText);
        var bag = Count(Words(haveText));
        var skip = removed.Select(r => (r.Page, r.Text)).ToHashSet();
        var missing = new List<string>();

        foreach (var page in pages)
            foreach (var line in page.Lines)
            {
                var text = line.Text.Trim();
                if (text.Length == 0 || skip.Contains((page.Number, text))) continue;
                foreach (var word in Words(text))
                {
                    if (bag.TryGetValue(word, out var n) && n > 0) bag[word] = n - 1;
                    // pedaços de palavras juntadas continuam presentes dentro do texto
                    else if (!have.Contains(word) && !IsTranslatorMark(word) && !IsNoteNumber(word))
                        missing.Add($"página {page.Number}: {word}");
                }
            }
        return missing;
    }

    private static bool IsTranslatorMark(string w) => w is "n" or "do" or "da" or "t" or "nota" or "tradutor" or "tradutora";
    private static bool IsNoteNumber(string w) => w.Length <= 3 && w.All(char.IsDigit);
    private static IEnumerable<string> Words(string s) => WordRegex().Matches(s).Select(m => m.Value.ToLowerInvariant());
    private static string Letters(string s) => string.Concat(Words(s));
    private static Dictionary<string, int> Count(IEnumerable<string> words) =>
        words.GroupBy(w => w).ToDictionary(g => g.Key, g => g.Count());

    [GeneratedRegex(@"[\p{L}\p{N}]+")]
    private static partial Regex WordRegex();
}
