using System.Text.RegularExpressions;
using Lume.Core.Model;

namespace Lume.Core.Editing;

/// <summary>Todas as mudanças no livro passam por aqui, com desfazer e refazer.</summary>
public sealed class BookEditor(Book book)
{
    private sealed record Snapshot(List<Chapter> Chapters, List<Suggestion> Suggestions, int[] RemovedPages);
    private const int Limit = 100;
    private readonly LinkedList<Snapshot> _undo = new();
    private readonly Stack<Snapshot> _redo = new();

    public Book Book { get; } = book;
    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;
    public event Action? Changed;

    private Snapshot Take() => new(Book.Chapters.Select(c => c.Clone()).ToList(),
        Book.Suggestions.Select(s => new Suggestion { Id = s.Id, Kind = s.Kind, BlockId = s.BlockId, Before = s.Before, After = s.After, Context = s.Context, Page = s.Page, State = s.State, Automatic = s.Automatic, Offset = s.Offset }).ToList(),
        Book.RemovedPages.ToArray());

    private void Restore(Snapshot s)
    {
        Book.Chapters = s.Chapters;
        Book.Suggestions = s.Suggestions;
        Book.RemovedPages = [.. s.RemovedPages];
    }

    private void Change(Action action)
    {
        _undo.AddLast(Take());
        if (_undo.Count > Limit) _undo.RemoveFirst();
        _redo.Clear();
        action();
        Changed?.Invoke();
    }

    public void Undo()
    {
        if (!CanUndo) return;
        _redo.Push(Take());
        Restore(_undo.Last!.Value);
        _undo.RemoveLast();
        Changed?.Invoke();
    }

    public void Redo()
    {
        if (!CanRedo) return;
        _undo.AddLast(Take());
        Restore(_redo.Pop());
        Changed?.Invoke();
    }

    private (Chapter Chapter, int Index)? Find(string blockId)
    {
        foreach (var c in Book.Chapters)
            if (c.Blocks.FindIndex(b => b.Id == blockId) is var i and >= 0) return (c, i);
        return null;
    }

    public void SetText(string blockId, string text)
    {
        if (Find(blockId) is not var (c, i) || c.Blocks[i].Text == text) return;
        Change(() =>
        {
            c.Blocks[i].Text = text;
            if (c.Blocks[i].Type == BlockType.ChapterTitle && i == 0) c.Title = InlineMarkup.ToPlainText(text);
        });
    }

    public void SetType(IReadOnlyCollection<string> ids, BlockType type)
    {
        var targets = Book.AllBlocks.Where(b => ids.Contains(b.Id) && b.Type != type && b.Type != BlockType.Image).ToList();
        if (targets.Count == 0 || type == BlockType.Image) return;
        Change(() =>
        {
            foreach (var b in targets)
            {
                b.Type = type;
                if (type == BlockType.Footnote) b.NoteId ??= NextNoteId();
            }
        });
    }

    private string NextNoteId() =>
        (Book.AllBlocks.Select(b => int.TryParse(b.NoteId, out var n) ? n : 0).DefaultIfEmpty(0).Max() + 1).ToString();

    public Block Insert(string chapterId, string? afterBlockId, BlockType type, string text = "", string? imageId = null)
    {
        var chapter = Book.Chapters.First(c => c.Id == chapterId);
        var block = new Block { Type = type, Text = text, ImageId = imageId };
        Change(() =>
        {
            if (type == BlockType.Footnote) block.NoteId = NextNoteId();
            var i = chapter.Blocks.FindIndex(b => b.Id == afterBlockId);
            chapter.Blocks.Insert(i < 0 ? chapter.Blocks.Count : i + 1, block);
        });
        return block;
    }

    public void Delete(IReadOnlyCollection<string> ids)
    {
        if (!Book.AllBlocks.Any(b => ids.Contains(b.Id))) return;
        Change(() => { foreach (var c in Book.Chapters) c.Blocks.RemoveAll(b => ids.Contains(b.Id)); });
    }

    public void Duplicate(IReadOnlyCollection<string> ids)
    {
        if (!Book.AllBlocks.Any(b => ids.Contains(b.Id))) return;
        Change(() =>
        {
            foreach (var c in Book.Chapters)
                for (var i = c.Blocks.Count - 1; i >= 0; i--)
                    if (ids.Contains(c.Blocks[i].Id))
                    {
                        var copy = c.Blocks[i].Clone();
                        copy.Id = Block.NewId();
                        if (copy.Type == BlockType.Footnote) copy.NoteId = NextNoteId();
                        c.Blocks.Insert(i + 1, copy);
                    }
        });
    }

    /// <summary>Junta os blocos escolhidos; com um só, junta com o próximo.</summary>
    public void Merge(IReadOnlyCollection<string> ids)
    {
        var chapter = Book.Chapters.FirstOrDefault(c => c.Blocks.Any(b => ids.Contains(b.Id)));
        if (chapter is null) return;
        var chosen = chapter.Blocks.Where(b => ids.Contains(b.Id)).ToList();
        if (chosen.Count == 1)
        {
            var next = chapter.Blocks.IndexOf(chosen[0]) + 1;
            if (next < chapter.Blocks.Count) chosen.Add(chapter.Blocks[next]);
        }
        chosen = chosen.Where(b => b.Type is not (BlockType.Image or BlockType.Separator)).ToList();
        if (chosen.Count < 2) return;
        Change(() =>
        {
            chosen[0].Text = string.Join(" ", chosen.Select(b => b.Text.Trim()));
            foreach (var b in chosen.Skip(1)) chapter.Blocks.Remove(b);
        });
    }

    public void Split(string blockId, int position)
    {
        if (Find(blockId) is not var (c, i)) return;
        var text = c.Blocks[i].Text;
        if (position <= 0 || position >= text.Length) return;
        var left = text[..position].TrimEnd();
        var right = text[position..].TrimStart();
        // formatação aberta na divisão continua valendo nas duas metades
        foreach (var mark in new[] { "**", "*" })
        {
            var runs = InlineMarkup.Parse(left + "\u0001");
            var open = mark == "**" ? runs[^1].Bold : runs[^1].Italic;
            if (open) { left += mark; right = mark + right; }
        }
        Change(() =>
        {
            c.Blocks[i].Text = left;
            var second = c.Blocks[i].Clone();
            second.Id = Block.NewId();
            second.Text = right;
            c.Blocks.Insert(i + 1, second);
        });
    }

    /// <summary>Arrastar para reorganizar: leva os blocos para antes de outro (ou para o fim do capítulo).</summary>
    public void Move(IReadOnlyCollection<string> ids, string chapterId, string? beforeBlockId)
    {
        var target = Book.Chapters.FirstOrDefault(c => c.Id == chapterId);
        if (target is null || beforeBlockId is not null && ids.Contains(beforeBlockId)) return;
        var moving = Book.AllBlocks.Where(b => ids.Contains(b.Id)).ToList();
        if (moving.Count == 0) return;
        Change(() =>
        {
            foreach (var c in Book.Chapters) c.Blocks.RemoveAll(moving.Contains);
            var at = target.Blocks.FindIndex(b => b.Id == beforeBlockId);
            target.Blocks.InsertRange(at < 0 ? target.Blocks.Count : at, moving);
        });
    }

    public Chapter AddChapter(string title, int? index = null)
    {
        var chapter = new Chapter { Title = title, Blocks = [new Block { Type = BlockType.ChapterTitle, Text = InlineMarkup.Escape(title) }] };
        Change(() => Book.Chapters.Insert(Math.Clamp(index ?? Book.Chapters.Count, 0, Book.Chapters.Count), chapter));
        return chapter;
    }

    public void RenameChapter(string id, string title)
    {
        var c = Book.Chapters.FirstOrDefault(x => x.Id == id);
        if (c is null || c.Title == title || string.IsNullOrWhiteSpace(title)) return;
        Change(() =>
        {
            c.Title = title;
            if (c.Blocks.FirstOrDefault(b => b.Type == BlockType.ChapterTitle) is { } h) h.Text = InlineMarkup.Escape(title);
        });
    }

    public void MoveChapter(string id, int delta)
    {
        var i = Book.Chapters.FindIndex(c => c.Id == id);
        var to = i + delta;
        if (i < 0 || to < 0 || to >= Book.Chapters.Count) return;
        Change(() => (Book.Chapters[i], Book.Chapters[to]) = (Book.Chapters[to], Book.Chapters[i]));
    }

    public void MergeChapterWithPrevious(string id)
    {
        var i = Book.Chapters.FindIndex(c => c.Id == id);
        if (i <= 0) return;
        Change(() =>
        {
            // o título vira subtítulo, para o texto não se perder
            foreach (var b in Book.Chapters[i].Blocks.Where(b => b.Type == BlockType.ChapterTitle)) b.Type = BlockType.Subtitle;
            Book.Chapters[i - 1].Blocks.AddRange(Book.Chapters[i].Blocks);
            Book.Chapters.RemoveAt(i);
        });
    }

    public void SplitChapterAt(string blockId)
    {
        if (Find(blockId) is not var (c, i) || i == 0) return;
        Change(() =>
        {
            var rest = c.Blocks.Skip(i).ToList();
            c.Blocks.RemoveRange(i, rest.Count);
            rest[0].Type = BlockType.ChapterTitle;
            Book.Chapters.Insert(Book.Chapters.IndexOf(c) + 1, new Chapter { Title = InlineMarkup.ToPlainText(rest[0].Text), Blocks = rest });
        });
    }

    public void DeleteChapter(string id)
    {
        if (Book.Chapters.All(c => c.Id != id)) return;
        Change(() => Book.Chapters.RemoveAll(c => c.Id == id));
    }

    public void SetPageRemoved(int page, bool removed)
    {
        if (page <= 0 || Book.RemovedPages.Contains(page) == removed) return;
        Change(() => { if (removed) Book.RemovedPages.Add(page); else Book.RemovedPages.Remove(page); });
    }

    public int CountMatches(string search, bool matchCase) => search.Length == 0 ? 0
        : Book.AllBlocks.Sum(b => Regex.Matches(b.Text, Pattern(search), Options(matchCase)).Count);

    public int ReplaceAll(string search, string replacement, bool matchCase)
    {
        var count = CountMatches(search, matchCase);
        if (count == 0) return 0;
        var escaped = InlineMarkup.Escape(replacement);
        Change(() =>
        {
            foreach (var b in Book.AllBlocks) b.Text = Regex.Replace(b.Text, Pattern(search), _ => escaped, Options(matchCase));
            foreach (var c in Book.Chapters)
                if (c.Blocks.FirstOrDefault(b => b.Type == BlockType.ChapterTitle) is { } h) c.Title = InlineMarkup.ToPlainText(h.Text);
        });
        return count;
    }

    private static string Pattern(string search) => Regex.Escape(InlineMarkup.Escape(search));
    private static RegexOptions Options(bool matchCase) => matchCase ? RegexOptions.None : RegexOptions.IgnoreCase;

    /// <summary>Desfaz correções automáticas, devolvendo o texto que veio do PDF.</summary>
    public void Revert(IReadOnlyCollection<string> suggestionIds)
    {
        var targets = Book.Suggestions.Where(s => suggestionIds.Contains(s.Id) && s.Automatic && s.State == SuggestionState.Accepted).ToList();
        if (targets.Count == 0) return;
        Change(() =>
        {
            foreach (var s in targets)
            {
                if (Find(s.BlockId) is not var (c, i)) continue;
                var block = c.Blocks[i];
                // a ocorrência mais perto de onde a correção foi feita
                var at = Enumerable.Range(0, Math.Max(0, block.Text.Length - s.After.Length + 1))
                    .Where(p => string.CompareOrdinal(block.Text, p, s.After, 0, s.After.Length) == 0)
                    .OrderBy(p => Math.Abs(p - s.Offset)).Cast<int?>().FirstOrDefault();
                if (at is not { } start) continue;
                block.Text = block.Text[..start] + s.Before + block.Text[(start + s.After.Length)..];
                s.State = SuggestionState.Rejected;
            }
        });
    }

    public void Resolve(IReadOnlyCollection<string> suggestionIds, bool accept)
    {
        var targets = Book.Suggestions.Where(s => suggestionIds.Contains(s.Id) && s.State == SuggestionState.Pending).ToList();
        if (targets.Count == 0) return;
        Change(() =>
        {
            foreach (var s in targets)
            {
                if (!accept) { s.State = SuggestionState.Rejected; continue; }
                if (Find(s.BlockId) is not var (c, i)) { s.State = SuggestionState.Rejected; continue; }
                var block = c.Blocks[i];
                if (s.Kind == SuggestionKind.MissingDash)
                {
                    if (block.Text != s.Before) continue;
                    block.Text = s.After;
                }
                else
                {
                    var at = block.Text.IndexOf(InlineMarkup.Escape(s.Before), StringComparison.Ordinal);
                    // o trecho mudou desde a análise: fica pendente, sem mexer
                    if (at < 0) continue;
                    block.Text = block.Text[..at] + InlineMarkup.Escape(s.After) + block.Text[(at + InlineMarkup.Escape(s.Before).Length)..];
                }
                s.State = SuggestionState.Accepted;
            }
        });
    }
}
