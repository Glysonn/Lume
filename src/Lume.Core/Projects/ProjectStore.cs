using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Serialization;
using Lume.Core.Epub;
using Lume.Core.Model;
using Lume.Core.Reading;

namespace Lume.Core.Projects;

public sealed record RecentProject(string Path, string Title, string Authors, string Status, DateTime Changed);

public sealed record KindleDevice(string Name, string Email);

public sealed class Settings
{
    public string? LastExportFolder { get; set; }
    public ReadingPrefs Reading { get; set; } = new();
    /// <summary>Painel com as ações do livro à mostra ao lado da leitura.</summary>
    public bool PanelOpen { get; set; } = true;
    /// <summary>Tema escolhido no botão. Sem escolha, o app segue o do sistema.</summary>
    public bool? DarkTheme { get; set; }
    public List<KindleDevice> Kindles { get; set; } = [];
    public string? GmailAddress { get; set; }
    /// <summary>Senha de app já cifrada pelo sistema; nunca em texto puro.</summary>
    public string? GmailSecret { get; set; }
    public List<RecentProject> Recent { get; set; } = [];
}

/// <summary>Projeto (.lume) é um ZIP com book.json e as imagens. Configurações em JSON.</summary>
public sealed class ProjectStore(string folder)
{
    private static readonly JsonSerializerOptions Json = new() { Converters = { new JsonStringEnumConverter() } };
    private readonly Lock _gate = new();

    public string Folder { get; } = Directory.CreateDirectory(folder).FullName;
    private string SettingsPath => Path.Combine(Folder, "configuracoes.json");

    /// <summary>LUME_DADOS troca a pasta, para testar sem mexer nos livros de quem usa.</summary>
    public static string DefaultFolder => Environment.GetEnvironmentVariable("LUME_DADOS") is { Length: > 0 } other ? other : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Lume");

    public string NewProjectPath()
    {
        var dir = Directory.CreateDirectory(Path.Combine(Folder, "projetos")).FullName;
        return Path.Combine(dir, Guid.NewGuid().ToString("N") + ".lume");
    }

    public static byte[] Serialize(Book book)
    {
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            var images = book.Images;
            using (var s = zip.CreateEntry("book.json").Open())
            {
                // as imagens vão como arquivos à parte; no JSON fica só o tipo
                var copy = JsonSerializer.SerializeToNode(book, Json)!.AsObject();
                copy["Images"] = JsonSerializer.SerializeToNode(images.ToDictionary(i => i.Key, i => i.Value.MediaType), Json);
                using var writer = new Utf8JsonWriter(s);
                copy.WriteTo(writer, Json);
            }
            foreach (var (id, img) in images)
            {
                using var s = zip.CreateEntry("images/" + id, CompressionLevel.NoCompression).Open();
                s.Write(img.Data);
            }
        }
        return ms.ToArray();
    }

    public static Book Load(string path)
    {
        using var stream = File.OpenRead(path);
        var files = SafeZip.Read(stream);
        if (!files.TryGetValue("book.json", out var json)) throw new InvalidDataException("Este arquivo não é um projeto do Lume.");
        var node = System.Text.Json.Nodes.JsonNode.Parse(json)!.AsObject();
        var types = node["Images"].Deserialize<Dictionary<string, string>>(Json) ?? [];
        node.Remove("Images");
        var book = node.Deserialize<Book>(Json)!;
        foreach (var (id, type) in types)
            if (files.TryGetValue("images/" + id, out var data)) book.Images[id] = new BookImage { Data = data, MediaType = type };
        return book;
    }

    public void Save(string path, byte[] serialized)
    {
        lock (_gate)
        {
            File.WriteAllBytes(path + ".parcial", serialized);
            File.Move(path + ".parcial", path, overwrite: true);
        }
    }

    public Settings LoadSettings()
    {
        try { return File.Exists(SettingsPath) ? JsonSerializer.Deserialize<Settings>(File.ReadAllText(SettingsPath), Json) ?? new() : new(); }
        catch (Exception ex) when (ex is JsonException or IOException) { return new(); }
    }

    public void SaveSettings(Settings settings) => Save(SettingsPath, JsonSerializer.SerializeToUtf8Bytes(settings, Json));

    public void Forget(string path)
    {
        var settings = LoadSettings();
        if (settings.Recent.RemoveAll(r => r.Path == path) > 0) SaveSettings(settings);
    }

    public void Remember(string path, Book book, string status)
    {
        var settings = LoadSettings();
        settings.Recent.RemoveAll(r => r.Path == path);
        settings.Recent.Insert(0, new RecentProject(path, book.Metadata.Title, string.Join(", ", book.Metadata.Authors), status, DateTime.Now));
        if (settings.Recent.Count > 30) settings.Recent.RemoveRange(30, settings.Recent.Count - 30);
        SaveSettings(settings);
    }
}
