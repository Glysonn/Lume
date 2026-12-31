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
        var (title, authors) = FromFileName(path);
        result.Book.Metadata.Title = title;
        if (authors.Count > 0) result.Book.Metadata.Authors = authors;
        return result;
    }

    /// <summary>Título e autor tirados do nome do arquivo ("Título -- Autor").</summary>
    public static (string Title, List<string> Authors) FromFileName(string path)
    {
        var name = CopyNumberRegex().Replace(Path.GetFileNameWithoutExtension(path), "").Trim();
        var parts = name.Split(" -- ", 2, StringSplitOptions.TrimEntries);
        return (parts[0], parts.Length == 2 ? [parts[1]] : []);
    }

    [GeneratedRegex(@"\s*\(\d{1,2}\)$")]
    private static partial Regex CopyNumberRegex();

    /// <summary>Páginas de aviso que quem distribui o arquivo acrescenta antes do livro.</summary>
    public static bool IsDistributorNotice(string pageText) => DistributorRegex().IsMatch(pageText);
    [GeneratedRegex(@"DADOS\s*DE\s*ODINRIGHT|Converted\s*by\s*ePub\s*to\s*PDF", RegexOptions.IgnoreCase)]
    private static partial Regex DistributorRegex();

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
        var words = lines.Select(l => InlineMarkup.ToPlainText(l.Text).TrimEnd('-')).ToList();
        var vocabulary = TextRules.Vocabulary(words);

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

        if (pages[0] is { Number: 1, Lines.Count: 0, Images.Count: 1 })
        {
            var cover = images[1].Dequeue();
            book.CoverImageId = book.AddImage(cover.Data, cover.MediaType);
        }

        var spacing = LineSpacingOf(lines);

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

        var notices = pages.Where(p => IsDistributorNotice(string.Join(" ", p.Lines.Select(l => l.Text)))).Select(p => p.Number).ToHashSet();
        var lastPage = 0;
        for (var i = 0; i < lines.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            var line = lines[i];
            if (line.Page != lastPage)
            {
                // o livro não continua dentro do capítulo do aviso de quem distribuiu
                if (notices.Contains(lastPage) && !notices.Contains(line.Page))
                {
                    Close();
                    if (chapter.Blocks.Count > 0) book.Chapters.Add(chapter);
                    chapter = new Chapter { Title = "Início" };
                    previous = null;
                }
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
                // título em duas linhas: "Capítulo Quatro" + nome, às vezes na página seguinte
                while (i + 1 < lines.Count && lines[i + 1] is var next
                       && InlineMarkup.ToPlainText(next.Text).Trim() is { Length: > 0 and < 70 } name
                       && !name.EndsWith('.')
                       && IsTitleContinuation(lines[i], next, title, name, bodySize, margins[next.Page % 2].Left))
                {
                    title = ChapterNumberOnlyRegex().IsMatch(title) ? title + " — " + TitleCase(name) : title + " " + name;
                    i++;
                }
                StartChapter(TitleCase(title), line.Page);
                previous = null;
                continue;
            }

            if (current is not null && previous is not null && Continues(previous, line, leftMargin, rightMargin, spacing))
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
        NormalizeSpacedDashes(book);
        MoveTranslatorNotes(book, footnotes.Count);
        AttachFootnotes(book, footnotes);
        AddSuggestions(book, words, vocabulary, suggestions);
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

            var tocFrom = 0;
            var tocTo = -1;
            if (isToc)
            {
                var all = page.Lines.ToList();
                var title = all.FindIndex(l => TocTitleRegex().IsMatch(l.Text.Trim()));
                tocFrom = title >= 0 ? title : 0;
                tocTo = all.FindLastIndex(l => TocEntryRegex().IsMatch(l.Text));
            }

            for (var index = 0; index < page.Lines.Count; index++)
            {
                var line = page.Lines[index];
                var text = line.Text.Trim();
                if (text.Length == 0) continue;
                string? reason = null;
                if (isToc && index >= tocFrom && index <= tocTo) reason = "sumário antigo";
                else if (ConverterMarkRegex().IsMatch(text)) reason = "marca do conversor";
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

    /// <summary>Distância normal entre linhas, quando o livro separa parágrafos por espaço em branco (senão 0).</summary>
    private static double LineSpacingOf(List<Line> lines)
    {
        var gaps = lines.Zip(lines.Skip(1)).Where(p => p.First.Page == p.Second.Page)
            .Select(p => Math.Round(p.Second.Source.Y - p.First.Source.Y)).Where(g => g > 0).ToList();
        if (gaps.Count < 20) return 0;
        var usual = gaps.GroupBy(g => g).OrderByDescending(g => g.Count()).First().Key;
        var wide = gaps.Count(g => g > usual * 1.5 && g < usual * 2.6);
        var left = lines.Min(l => l.Source.Left);
        var indented = lines.Count(l => l.Source.Left > left + 8 && l.Source.Left < left + 60);
        return wide > gaps.Count * 0.12 && indented < lines.Count * 0.05 ? usual : 0;
    }

    private static bool IsTitleContinuation(Line current, Line next, string title, string name, double bodySize, double leftMargin)
    {
        var numberOnly = ChapterNumberOnlyRegex().IsMatch(title);
        if (next.Page != current.Page)
            return numberOnly && next.Page == current.Page + 1 && next.Size >= bodySize * 1.25;
        if (next.Source.Y - current.Source.Y >= current.Size * 3) return false;
        return next.Size >= bodySize * 1.15 || IsCentered(next, leftMargin)
               || numberOnly && (next.Source.Spans.All(s => s.Bold || s.Text.Trim().Length == 0) || name == name.ToUpperInvariant());
    }

    private static readonly HashSet<string> SmallWords = ["a", "o", "as", "os", "de", "do", "da", "dos", "das", "e", "em", "no", "na", "nos", "nas", "um", "uma", "para", "por", "com", "ao", "à"];

    /// <summary>"A CASA DO LAGO" vira "A Casa do Lago". Títulos já em caixa mista ficam como estão.</summary>
    private static string TitleCase(string title)
    {
        if (title != title.ToUpperInvariant()) return title;
        var words = title.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i < words.Length; i++)
            if (i == 0 || words[i - 1] == "—" || !SmallWords.Contains(words[i]))
                words[i] = char.ToUpperInvariant(words[i][0]) + words[i][1..];
        return string.Join(' ', words);
    }

    private static bool IsAllItalic(Line line) => line.Source.Spans.All(s => s.Italic || s.Text.Trim().Length == 0);

    private static bool Continues(Line previous, Line line, double left, double right, double spacing)
    {
        var prev = InlineMarkup.ToPlainText(previous.Text).TrimEnd();
        var next = InlineMarkup.ToPlainText(line.Text).TrimStart();
        if (next.Length == 0) return true;
        if (prev.EndsWith('-')) return true;
        if (Math.Abs(previous.Size - line.Size) > 1) return false;
        var samePage = previous.Page == line.Page;
        if (spacing > 0)
        {
            if (samePage && line.Source.Y - previous.Source.Y <= spacing * 1.35) return true;
            if (!EndsSentence(prev))
                return char.IsLower(next[0]) || prev.EndsWith(',') || !next.StartsWith('—') && prev != prev.ToUpperInvariant() && IsAllItalic(previous) == IsAllItalic(line);
            if (samePage) return false;
        }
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

    /// <summary>Hífen solto entre espaços, em português, é travessão.</summary>
    private static void NormalizeSpacedDashes(Book book)
    {
        foreach (var block in book.AllBlocks.Where(b => b.Type is not (BlockType.Image or BlockType.Separator)))
            block.Text = GluedDashRegex().Replace(SpacedHyphenRegex().Replace(block.Text, " —"), "— ");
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
                    if (m.Groups["c"].Success) note = m.Groups["c"].Value.Trim().TrimEnd('.', ';', ',', '*') + ". (N. do T.)";
                    // itálico que começava ou terminava fora dos parênteses ficaria sem par
                    if (note.Count(ch => ch == '*') % 2 != 0) note = note.Replace("*", "");
                    chapter.Blocks.Add(new Block { Type = BlockType.Footnote, NoteId = id, Text = note.Trim(), SourcePage = block.SourcePage });
                    return "[^\u0001" + id + "]";
                });
            }
    }

    private static void AddSuggestions(Book book, List<string> words, HashSet<string> vocabulary, List<Suggestion> suggestions)
    {
        var counts = words.SelectMany(t => TextRules.WordRegex().Matches(t).Select(m => m.Value.ToLowerInvariant()))
            .GroupBy(w => w).ToDictionary(g => g.Key, g => g.Count());
        var blocks = book.AllBlocks.Where(b => b.Type is not (BlockType.Image or BlockType.Separator)).ToList();

        Suggestion New(Block block, SuggestionKind kind, string before, string after, int at)
        {
            var plain = InlineMarkup.ToPlainText(block.Text);
            var from = Math.Clamp(at - 30, 0, plain.Length);
            var suggestion = new Suggestion
            {
                Kind = kind, BlockId = block.Id, Page = block.SourcePage, Before = before, After = after, Offset = at,
                Context = plain.Substring(from, Math.Min(plain.Length - from, before.Length + 60))
            };
            suggestions.Add(suggestion);
            return suggestion;
        }

        // um PDF com muitas palavras partidas no meio da linha repete o mesmo defeito: aí dá para corrigir com segurança
        var hyphenated = blocks.SelectMany(b => TextRules.InnerHyphenRegex().Matches(InlineMarkup.ToPlainText(b.Text))
            .Select(m => (Block: b, Match: m))).ToList();
        var systematic = hyphenated.Count(h => h.Match.Groups[2].Length > 0 || vocabulary.Contains(h.Match.Groups[1].Value + h.Match.Groups[3].Value)) >= 5;

        foreach (var (block, m) in hyphenated)
        {
            var (left, right) = (m.Groups[1].Value, m.Groups[3].Value);
            var joined = left + right;
            var spaced = m.Groups[2].Length > 0;
            var known = vocabulary.Contains(joined);
            var compound = TextRules.IsCompound(left, right, vocabulary);
            var fragments = !vocabulary.Contains(left) || !vocabulary.Contains(right);

            if (systematic && !compound && (known || fragments))
            {
                var at = block.Text.IndexOf(m.Value, StringComparison.Ordinal);
                if (at < 0) continue;
                var done = New(block, SuggestionKind.BrokenWord, m.Value, joined, at);
                block.Text = block.Text[..at] + joined + block.Text[(at + m.Value.Length)..];
                (done.State, done.Automatic) = (SuggestionState.Accepted, true);
            }
            // "tornou-se" e "arco-íris" ficam quietos
            else if (known || spaced && !(counts.GetValueOrDefault(left.ToLowerInvariant()) > 1 && counts.GetValueOrDefault(right.ToLowerInvariant()) > 1))
                New(block, SuggestionKind.BrokenWord, m.Value, joined, m.Index);
        }

        // falas que perderam o travessão e viraram itálico
        var italic = blocks.Where(b => b.Type == BlockType.Paragraph && IsItalicWithoutDash(b.Text)).ToList();
        var evident = italic.Where(b => HasSpeechMark(InlineMarkup.ToPlainText(b.Text))).ToList();
        var pattern = evident.Count >= 8 && evident.Count * 3 >= italic.Count;
        foreach (var block in pattern ? italic : evident)
        {
            var before = block.Text;
            var after = "— " + ItalicMarkRegex().Replace(before, "");
            var suggestion = New(block, SuggestionKind.MissingDash, before, after, 0);
            if (!pattern) continue;
            block.Text = after;
            (suggestion.State, suggestion.Automatic) = (SuggestionState.Accepted, true);
        }

        // no mesmo livro, falas sem itálico também perdem o travessão: "Claro — disse a menina"
        if (pattern)
            foreach (var block in blocks.Where(b => b.Type == BlockType.Paragraph))
            {
                var plain = InlineMarkup.ToPlainText(block.Text);
                if (plain.Length == 0 || plain[0] is '—' or '"' or '“' || !TextRules.DialogueTagRegex().IsMatch(plain)) continue;
                var done = New(block, SuggestionKind.MissingDash, block.Text, "— " + block.Text, 0);
                block.Text = done.After;
                (done.State, done.Automatic) = (SuggestionState.Accepted, true);
            }

        foreach (var block in blocks)
        {
            var plain = InlineMarkup.ToPlainText(block.Text);
            foreach (var (before, after) in TextRules.ReadingErrors(plain, counts))
                New(block, SuggestionKind.ReadingError, before, after, plain.IndexOf(before, StringComparison.Ordinal));
        }
    }

    private static bool IsItalicWithoutDash(string text)
    {
        var runs = InlineMarkup.Parse(text).Where(r => r.NoteRef is null && r.Text.Trim().Length > 0).ToList();
        if (runs.Count == 0 || runs.Any(r => !r.Italic || r.Bold)) return false;
        return runs[0].Text.TrimStart()[0] is not ('—' or '"' or '“' or '(' or '*');
    }

    private static bool HasSpeechMark(string plain) => plain.Contains(" — ") || TextRules.SpeechVerbRegex().IsMatch(plain);

    [GeneratedRegex(@"^\s*(?:\*\s*){3,}$|^\s*(?:⁂|~{1,3}|[•◆]\s*[•◆]\s*[•◆])\s*$")]
    private static partial Regex SeparatorRegex();
    private const string ChapterNumber = @"(?:\d+|[IVXLC]+|um|uma|dois|duas|tr[êe]s|quatro|cinco|seis|sete|oito|nove|dez|onze|doze|treze|quatorze|catorze|quinze|dezesseis|dezessete|dezoito|dezenove|vinte(?:\s+e\s+\w+)?|trinta(?:\s+e\s+\w+)?|primeir[oa]|segund[oa]|terceir[oa]|quart[oa]|quint[oa]|sext[oa]|s[ée]tim[oa]|oitav[oa]|non[oa]|d[ée]cim[oa]|final|[úu]ltim[oa])";
    [GeneratedRegex(@"^(?:cap[ií]tulo|parte|livro)\s+" + ChapterNumber + @"(?:\s*$|\s*[-–—:.]\s*\S.*$)|^(?:pr[óo]logo|ep[íi]logo|pref[áa]cio|introdu[çc][ãa]o)$", RegexOptions.IgnoreCase)]
    private static partial Regex ChapterRegex();
    [GeneratedRegex(@"^(?:cap[ií]tulo|parte|livro)\s+" + ChapterNumber + "$", RegexOptions.IgnoreCase)]
    private static partial Regex ChapterNumberOnlyRegex();
    [GeneratedRegex(@"^converted by \S+$", RegexOptions.IgnoreCase)]
    private static partial Regex ConverterMarkRegex();
    [GeneratedRegex(@" -(?= |$)")]
    private static partial Regex SpacedHyphenRegex();
    [GeneratedRegex(@"(?<= )—(?=\p{L})")]
    private static partial Regex GluedDashRegex();
    [GeneratedRegex(@"(?<![\\*])\*(?!\*)")]
    private static partial Regex ItalicMarkRegex();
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
    [GeneratedRegex(@"\s*(?:\((?:N\.\s?(?:do|da)?\s?T\.?|Nota d[oa] [Tt]radutora?)\s*[:\-–—]?\s*(?<a>(?:[^()]|\([^()]*\))+)\)|\\?\[(?:N\.\s?(?:do|da)?\s?T\.?|Nota d[oa] [Tt]radutora?)\s*[:\-–—]?\s*(?<b>[^\]]+)\]|\((?<c>[^()]{8,}?)[\s*.;,\-–—]*N\.\s?do\s?T\.?\*?\))")]
    private static partial Regex TranslatorNoteRegex();
}
