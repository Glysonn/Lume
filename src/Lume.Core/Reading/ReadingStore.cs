using System.Text.Json;

namespace Lume.Core.Reading;

/// <summary>Um lugar no livro: o capítulo e quanto dele já passou (de 0 a 1), para valer em qualquer tamanho de letra.</summary>
public sealed record Place(int Chapter, double Fraction);
public sealed record Bookmark(Place Place, string Snippet);

public sealed class ReadingData
{
    public Place? Last { get; set; }
    public List<Bookmark> Bookmarks { get; set; } = [];
}

/// <summary>Onde a pessoa parou e os marcadores de cada livro, num arquivo só, neste computador.</summary>
public sealed class ReadingStore(string folder)
{
    private string FilePath => Path.Combine(folder, "leitura.json");

    private Dictionary<string, ReadingData> All()
    {
        try { return File.Exists(FilePath) ? JsonSerializer.Deserialize<Dictionary<string, ReadingData>>(File.ReadAllText(FilePath)) ?? [] : []; }
        catch (Exception ex) when (ex is JsonException or IOException) { return []; }
    }

    public ReadingData Load(string book) => All().GetValueOrDefault(Path.GetFullPath(book)) ?? new();

    public void Save(string book, ReadingData data)
    {
        var all = All();
        all[Path.GetFullPath(book)] = data;
        try
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(FilePath + ".parcial", JsonSerializer.Serialize(all));
            File.Move(FilePath + ".parcial", FilePath, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* perder a posição não pode travar a leitura */ }
    }
}
