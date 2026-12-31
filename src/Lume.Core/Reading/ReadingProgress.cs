using Lume.Core.Model;

namespace Lume.Core.Reading;

public static class ReadingProgress
{
    private const int CharsPerMinute = 1200;

    private static int Length(Book book, Chapter chapter) => chapter.Blocks.Where(book.IsVisible).Sum(b => InlineMarkup.ToPlainText(b.Text).Length);

    /// <summary>Quanto do livro já passou e quantos minutos faltam no capítulo.</summary>
    public static (int Percent, int Minutes) At(Book book, Place place)
    {
        var lengths = book.Chapters.Select(c => Length(book, c)).ToList();
        var total = lengths.Sum();
        if (total == 0 || place.Chapter < 0 || place.Chapter >= lengths.Count) return (0, 0);
        var inside = lengths[place.Chapter] * Math.Clamp(place.Fraction, 0, 1);
        var percent = (int)Math.Round(100 * (lengths.Take(place.Chapter).Sum() + inside) / total);
        return (percent, (int)Math.Ceiling((lengths[place.Chapter] - inside) / CharsPerMinute));
    }
}
