using System.Text;
using System.Text.RegularExpressions;
using Lume.Core.Model;

namespace Lume.Core.Conversion;

public sealed record RemovedText(int Page, string Text, string Reason);
public sealed record ConversionResult(Book Book, IReadOnlyList<RemovedText> Removed, IReadOnlyList<string> Lost);

public sealed class NoTextException() : Exception("Não encontrei texto neste PDF. Ele parece ser escaneado (só imagens).");

public static partial class Converter
{
    public static ConversionResult ConvertFile(string path, string? password = null,
        IReadOnlySet<int>? excludedPages = null, IProgress<(string Stage, double Percent)>? progress = null,
        CancellationToken ct = default)
    {
        var read = new Relay(p => progress?.Report(("Ler o texto e as fontes", 60.0 * p.Done / p.Total)));
        var pages = PdfExtractor.Extract(path, password, excludedPages, read, ct);
        var result = Convert(pages, progress, ct);
        result.Book.SourcePdfPath = path;
        result.Book.Metadata.Title = Path.GetFileNameWithoutExtension(path);
        return result;
    }

    private sealed class Relay(Action<(int Done, int Total)> report) : IProgress<(int Done, int Total)>
    {
        public void Report((int Done, int Total) value) => report(value);
    }

    private sealed record Line(int Page, TextLine Source, string Text, double PageWidth)
    {
        public double Size => Source.Size;
    }

    public static ConversionResult Convert(IReadOnlyList<PageText> pages,
        IProgress<(string Stage, double Percent)>? progress = null, CancellationToken ct = default)
    {
        if (pages.Sum(p => p.Lines.Count) == 0) throw new NoTextException();
        var removed = new List<RemovedText>();

        progress?.Report(("Tirar cabeçalhos, rodapés e números de página", 65));
        var lines = RemoveNoise(pages, removed);
        ct.ThrowIfCancellationRequested();

        var bodySize = lines.GroupBy(l => l.Size).OrderByDescending(g => g.Sum(l => l.Text.Length)).Select(g => g.Key).FirstOrDefault(12);
        var body = lines.Where(l => Math.Abs(l.Size - bodySize) < 0.6).ToList();
        // páginas pares e ímpares costumam ter margens diferentes
        var margins = new[] { 0, 1 }.Select(parity => Margins(body.Where(l => l.Page % 2 == parity).ToList() is { Count: > 4 } side ? side : body)).ToArray();
        var vocabulary = TextRules.Vocabulary(lines.Select(l => InlineMarkup.ToPlainText(l.Text).TrimEnd('-')));

        var footnotes = ExtractFootnotes(pages, lines, bodySize);

        progress?.Report(("Juntar parágrafos e palavras partidas", 75));
        var book = new Book { PageCount = pages.Max(p => p.Number) };
        var chapter = new Chapter { Title = "Início" };
        var suggestions = new List<Suggestion>();
        Block? current = null;
        Line? previous = null;
        var images = pages.ToDictionary(p => p.Number, p => new Queue<PageImage>(p.Images.OrderBy(i => i.Y)));

        void Close()
        {
            if (current is null) return;
            chapter.Blocks.Add(current);
            current = null;
        }

        void FlushImages(int page, double untilY)
        {
            if (!images.TryGetValue(page, out var queue)) return;
            while (queue.Count > 0 && queue.Peek().Y <= untilY)
            {
                var img = queue.Dequeue();
                Close();
                chapter.Blocks.Add(new Block { Type = BlockType.Image, ImageId = book.AddImage(img.Data, img.MediaType), SourcePage = page });
            }
        }

        void StartChapter(string title, int page)
        {
            Close();
            if (chapter.Blocks.Count > 0) book.Chapters.Add(chapter);
            chapter = new Chapter { Title = title };
            chapter.Blocks.Add(new Block { Type = BlockType.ChapterTitle, Text = InlineMarkup.Escape(title), SourcePage = page });
        }

        var lastPage = 0;
        for (var i = 0; i < lines.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            var line = lines[i];
            if (line.Page != lastPage)
            {
                if (lastPage != 0) FlushImages(lastPage, double.MaxValue);
                for (var p = lastPage + 1; p < line.Page; p++) FlushImages(p, double.MaxValue);
                lastPage = line.Page;
            }
            FlushImages(line.Page, line.Source.Y);

            var plain = InlineMarkup.ToPlainText(line.Text).Trim();
            var (leftMargin, rightMargin) = margins[line.Page % 2];
            var centered = Math.Abs((line.Source.Left + line.Source.Right) / 2 - line.PageWidth / 2) < 24 && line.Source.Left > leftMargin + 20;

            if (SeparatorRegex().IsMatch(plain))
            {
                Close();
                chapter.Blocks.Add(new Block { Type = BlockType.Separator, Text = InlineMarkup.Escape(plain), SourcePage = line.Page });
                previous = null;
                continue;
            }

            var isHeading = ChapterRegex().IsMatch(plain) && plain.Length < 80 || line.Size >= bodySize * 1.25 && plain.Length < 90;
            if (isHeading)
            {
                var title = plain;
                // título em duas linhas: "Capítulo Quatro" + nome
                while (i + 1 < lines.Count && lines[i + 1] is var next && next.Page == line.Page
                       && next.Source.Y - lines[i].Source.Y < line.Size * 3
                       && InlineMarkup.ToPlainText(next.Text).Trim() is { Length: > 0 and < 70 } name
                       && !name.EndsWith('.')
                       && (next.Size >= bodySize * 1.15 || IsCentered(next, margins[next.Page % 2].Left)))
                {
                    title += (ChapterNumberOnlyRegex().IsMatch(title) ? " — " : " ") + name;
                    i++;
                }
                StartChapter(title, line.Page);
                previous = null;
                continue;
            }

            if (current is not null && previous is not null && Continues(previous, line, leftMargin, rightMargin, bodySize))
            {
                Append(current, line.Text, vocabulary, suggestions);
            }
            else
            {
                Close();
                var type = centered && line.Size < bodySize * 1.25 && plain.Length < 60 && !plain.StartsWith('—') && !EndsSentence(plain) ? BlockType.Subtitle
                    : line.Source.Left > leftMargin + 40 && line.Source.Right < rightMargin - 30 ? BlockType.Quote
                    : BlockType.Paragraph;
                current = new Block { Type = type, Text = line.Text.Trim(), SourcePage = line.Page };
            }
            previous = line;
        }
        for (var p = Math.Max(lastPage, 1); p <= book.PageCount; p++) FlushImages(p, double.MaxValue);
        Close();
        if (chapter.Blocks.Count > 0) book.Chapters.Add(chapter);

        progress?.Report(("Encontrar capítulos e notas", 85));
        MoveTranslatorNotes(book, footnotes.Count);
        AttachFootnotes(book, footnotes);
        AddSuggestions(book, vocabulary, suggestions);
        book.Suggestions = suggestions;

        progress?.Report(("Conferir se nenhum texto se perdeu", 95));
        var lost = TextAudit.Missing(pages, book, removed);
        progress?.Report(("Pronto", 100));
        return new ConversionResult(book, removed, lost);
    }

    private static bool IsCentered(Line l, double leftMargin) =>
        Math.Abs((l.Source.Left + l.Source.Right) / 2 - l.PageWidth / 2) < 24 && l.Source.Left > leftMargin + 20;

    /// <summary>A margem esquerda é o começo de linha mais à esquerda que se repete; a direita, onde as linhas cheias terminam.</summary>
    private static (double Left, double Right) Margins(List<Line> body)
    {
        if (body.Count == 0) return (72, 500);
        var starts = body.GroupBy(l => Math.Round(l.Source.Left / 3) * 3).Where(g => g.Count() >= body.Count * 0.08).Select(g => g.Min(l => l.Source.Left));
        var right = body.Select(l => l.Source.Right).OrderBy(x => x).ElementAt((int)(body.Count * 0.9));
        return (starts.DefaultIfEmpty(body.Min(l => l.Source.Left)).Min(), right);
    }

    private static List<Line> RemoveNoise(IReadOnlyList<PageText> pages, List<RemovedText> removed)
    {
        static bool InMargin(PageText p, TextLine l) => l.Y < p.Height * 0.09 || l.Y > p.Height * 0.91;
        static string Key(string s) => DigitsRegex().Replace(s.Trim().ToLowerInvariant(), "#");

        var repeated = pages.SelectMany(p => p.Lines.Where(l => InMargin(p, l)).Select(l => Key(l.Text)).Distinct())
            .GroupBy(k => k).Where(g => g.Count() >= Math.Max(3, pages.Count / 5)).Select(g => g.Key).ToHashSet();

        var result = new List<Line>();
        var inToc = false;
        foreach (var page in pages)
        {
            var tocLines = page.Lines.Count(l => TocEntryRegex().IsMatch(l.Text));
            var startsToc = page.Lines.Take(4).Any(l => TocTitleRegex().IsMatch(l.Text.Trim()));
            var isToc = tocLines >= 3 && tocLines * 2 >= page.Lines.Count(l => !InMargin(page, l)) || startsToc && tocLines >= 2
                        || inToc && tocLines >= 2;
            inToc = isToc;

            foreach (var line in page.Lines)
            {
                var text = line.Text.Trim();
                if (text.Length == 0) continue;
                string? reason = null;
                if (isToc) reason = "sumário antigo";
                else if (InMargin(page, line) && PageNumberRegex().IsMatch(text)) reason = "número de página";
                else if (InMargin(page, line) && repeated.Contains(Key(text))) reason = "cabeçalho ou rodapé";

                if (reason is not null) removed.Add(new RemovedText(page.Number, text, reason));
                else result.Add(new Line(page.Number, line, Markup(line), page.Width));
            }
        }
        return result;
    }

    private static string Markup(TextLine line)
    {
        var sb = new StringBuilder();
        var body = line.Size;
        foreach (var span in line.Spans)
        {
            var text = span.Text;
            var trimmed = text.Trim();
            if (trimmed.Length == 0) { sb.Append(text); continue; }
            if (span.Size < body * 0.8 && NoteNumberRegex().IsMatch(trimmed)) { sb.Append("[^").Append(trimmed).Append(']'); continue; }
            var lead = text[..(text.Length - text.TrimStart().Length)];
            var tail = text[text.TrimEnd().Length..];
            var mark = (span.Bold ? "**" : "") + (span.Italic ? "*" : "");
            var close = (span.Italic ? "*" : "") + (span.Bold ? "**" : "");
            sb.Append(lead).Append(mark).Append(InlineMarkup.Escape(trimmed)).Append(close).Append(tail);
        }
        return TextRules.NormalizeDashes(sb.ToString().Replace("\u00AD", "-").Trim());
    }

    private static bool EndsSentence(string plain) =>
        plain.TrimEnd().TrimEnd('"', '”', '’', ')', ']').LastOrDefault() is '.' or '!' or '?' or '…' or ':';

    private static bool Continues(Line previous, Line line, double left, double right, double bodySize)
    {
        var prev = InlineMarkup.ToPlainText(previous.Text).TrimEnd();
        var next = InlineMarkup.ToPlainText(line.Text).TrimStart();
        if (next.Length == 0) return true;
        if (prev.EndsWith('-')) return true;
        if (Math.Abs(previous.Size - line.Size) > 1) return false;
        var samePage = previous.Page == line.Page;
        if (samePage && line.Source.Y - previous.Source.Y > line.Size * 2.1) return false;
        var indented = line.Source.Left > left + 8;
        if (!EndsSentence(prev))
            return char.IsLower(next[0]) || !indented && (previous.Source.Right > right - 40 || prev.EndsWith(','));
        if (indented || next.StartsWith('—')) return false;
        // frase terminada: só continua se a linha anterior foi até o fim e não há recuo
        return previous.Source.Right > right - 6 && line.Source.Left <= left + 4 && !prev.EndsWith(':');
    }

    private static void Append(Block block, string next, HashSet<string> vocabulary, List<Suggestion> suggestions)
    {
        next = next.Trim();
        var text = block.Text;
        // o mesmo estilo continua na linha seguinte: une as marcas
        foreach (var mark in new[] { "**", "*" })
            if (text.EndsWith(mark) && !text.EndsWith("\\" + mark) && next.StartsWith(mark) && (mark == "**" || !next.StartsWith("**") && !text.EndsWith("**")))
            {
                text = text[..^mark.Length];
                next = next[mark.Length..];
                break;
            }

        var m = EndHyphenRegex().Match(text);
        var r = StartWordRegex().Match(next);
        if (m.Success && r.Success && char.IsLower(r.Value[0]))
        {
            var (keep, doubtful) = TextRules.JoinAtLineEnd(m.Groups[1].Value, r.Value, vocabulary);
            block.Text = keep ? text + next : text[..^1] + next;
            if (doubtful)
                suggestions.Add(new Suggestion
                {
                    Kind = SuggestionKind.BrokenWord, BlockId = block.Id, Page = block.SourcePage,
                    Before = m.Groups[1].Value + "-" + r.Value, After = m.Groups[1].Value + r.Value,
                    Context = m.Groups[1].Value + "-" + r.Value
                });
        }
        else block.Text = text.EndsWith('-') && !text.EndsWith(" -") ? text + next : text + " " + next;
    }

    private sealed record Footnote(int Page, string Number, string Text);

    /// <summary>Notas no pé da página: letra menor, começando pelo número.</summary>
    private static List<Footnote> ExtractFootnotes(IReadOnlyList<PageText> pages, List<Line> lines, double bodySize)
    {
        var notes = new List<Footnote>();
        foreach (var page in pages)
        {
            var small = lines.Where(l => l.Page == page.Number && l.Source.Y > page.Height * 0.62 && l.Size <= bodySize * 0.88).ToList();
            var open = false;
            foreach (var line in small)
            {
                var text = line.Text.StartsWith("[^") ? line.Text[2..].Replace("]", " ") : line.Text;
                var m = FootnoteStartRegex().Match(text);
                if (m.Success)
                {
                    notes.Add(new Footnote(page.Number, m.Groups[1].Value, m.Groups[2].Value.Trim()));
                    open = true;
                }
                else if (open) notes[^1] = notes[^1] with { Text = notes[^1].Text.TrimEnd('-') + (notes[^1].Text.EndsWith('-') ? "" : " ") + text };
                else continue;
                lines.Remove(line);
            }
        }
        return notes;
    }

    private static void AttachFootnotes(Book book, List<Footnote> notes)
    {
        var next = 1;
        foreach (var note in notes)
        {
            var id = (next++).ToString();
            var mark = "[^" + note.Number + "]";
            var target = book.Chapters.SelectMany(c => c.Blocks.Select(b => (Chapter: c, Block: b)))
                .FirstOrDefault(x => x.Block.Type != BlockType.Footnote && x.Block.SourcePage <= note.Page
                                     && x.Block.SourcePage >= note.Page - 1 && x.Block.Text.Contains(mark));
            var block = new Block { Type = BlockType.Footnote, NoteId = id, Text = note.Text, SourcePage = note.Page };
            if (target.Block is not null)
            {
                var at = target.Block.Text.IndexOf(mark, StringComparison.Ordinal);
                target.Block.Text = target.Block.Text[..at] + "[^\u0001" + id + "]" + target.Block.Text[(at + mark.Length)..];
                target.Chapter.Blocks.Add(block);
            }
            else if (book.Chapters.LastOrDefault(c => c.Blocks.Any(b => b.SourcePage <= note.Page)) is { } chapter)
                chapter.Blocks.Add(block);
        }
        foreach (var b in book.AllBlocks) b.Text = b.Text.Replace("\u0001", "");
    }

    /// <summary>"(N. do T.: ...)" no meio do parágrafo vira nota de rodapé.</summary>
    private static void MoveTranslatorNotes(Book book, int firstFree)
    {
        var next = firstFree + 1;
        foreach (var chapter in book.Chapters)
            foreach (var block in chapter.Blocks.ToList())
            {
                if (block.Type == BlockType.Footnote) continue;
                block.Text = TranslatorNoteRegex().Replace(block.Text, m =>
                {
                    var id = (next++).ToString();
                    var note = m.Groups["a"].Success ? m.Groups["a"].Value : m.Groups["b"].Value;
                    chapter.Blocks.Add(new Block { Type = BlockType.Footnote, NoteId = id, Text = note.Trim(), SourcePage = block.SourcePage });
                    return "[^\u0001" + id + "]";
                });
            }
    }

    private static void AddSuggestions(Book book, HashSet<string> vocabulary, List<Suggestion> suggestions)
    {
        foreach (var block in book.AllBlocks.Where(b => b.Type is not (BlockType.Image or BlockType.Separator)))
        {
            var plain = InlineMarkup.ToPlainText(block.Text);

            void Add(SuggestionKind kind, string before, string after, int at)
            {
                var from = Math.Max(0, at - 30);
                suggestions.Add(new Suggestion
                {
                    Kind = kind, BlockId = block.Id, Page = block.SourcePage, Before = before, After = after,
                    Context = plain.Substring(from, Math.Min(plain.Length - from, before.Length + 60))
                });
            }

            foreach (Match m in TextRules.InnerHyphenRegex().Matches(plain))
            {
                var joined = m.Groups[1].Value + m.Groups[3].Value;
                var spaced = m.Groups[2].Value.Length > 0;
                // "tornou-se" e "arco-íris" ficam quietos: só o que forma palavra conhecida ou tem espaço
                var known = vocabulary.Contains(joined);
                if (spaced || known) Add(SuggestionKind.BrokenWord, m.Value, joined, m.Index);
            }

            if (block.Type == BlockType.Paragraph && block.Text.StartsWith('*') && !block.Text.StartsWith("**")
                && block.Text.EndsWith('*') && !plain.StartsWith('—') && TextRules.SpeechVerbRegex().Match(plain) is { Success: true })
                Add(SuggestionKind.MissingDash, block.Text, "— " + block.Text.Trim('*'), 0);

            foreach (var (before, after) in TextRules.ReadingErrors(plain, vocabulary))
                Add(SuggestionKind.ReadingError, before, after, plain.IndexOf(before, StringComparison.Ordinal));
        }
    }

    [GeneratedRegex(@"^\s*(?:\*\s*){3,}$|^\s*(?:⁂|~{1,3}|[•◆]\s*[•◆]\s*[•◆])\s*$")]
    private static partial Regex SeparatorRegex();
    [GeneratedRegex(@"^(?:cap[ií]tulo|parte|livro)\s+[\p{L}\d]+|^(?:pr[óo]logo|ep[íi]logo|pref[áa]cio|introdu[çc][ãa]o)$", RegexOptions.IgnoreCase)]
    private static partial Regex ChapterRegex();
    [GeneratedRegex(@"^(?:cap[ií]tulo|parte|livro)\s+[\p{L}\d-]+$", RegexOptions.IgnoreCase)]
    private static partial Regex ChapterNumberOnlyRegex();
    [GeneratedRegex(@"\d+")]
    private static partial Regex DigitsRegex();
    [GeneratedRegex(@"(?:\.\s?){4,}\s*\d+\s*$|…{2,}\s*\d+\s*$")]
    private static partial Regex TocEntryRegex();
    [GeneratedRegex(@"^(?:sum[áa]rio|[íi]ndice|conte[úu]do)$", RegexOptions.IgnoreCase)]
    private static partial Regex TocTitleRegex();
    [GeneratedRegex(@"^[-–—\s|]*(?:\d{1,4}|[ivxlc]{1,7})[-–—\s|]*$", RegexOptions.IgnoreCase)]
    private static partial Regex PageNumberRegex();
    [GeneratedRegex(@"^\d{1,3}$")]
    private static partial Regex NoteNumberRegex();
    [GeneratedRegex(@"(\p{L}+)-$")]
    private static partial Regex EndHyphenRegex();
    [GeneratedRegex(@"^\p{L}+")]
    private static partial Regex StartWordRegex();
    [GeneratedRegex(@"^\s*(\d{1,3})[\s\.\)]+(.+)$")]
    private static partial Regex FootnoteStartRegex();
    [GeneratedRegex(@"\s*(?:\((?:N\.\s?(?:do|da)?\s?T\.?|Nota d[oa] [Tt]radutora?)\s*[:\-–—]?\s*(?<a>(?:[^()]|\([^()]*\))+)\)|\\?\[(?:N\.\s?(?:do|da)?\s?T\.?|Nota d[oa] [Tt]radutora?)\s*[:\-–—]?\s*(?<b>[^\]]+)\])")]
    private static partial Regex TranslatorNoteRegex();
}
