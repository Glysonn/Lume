using Avalonia.Controls;
using Avalonia.Styling;
using Lume.Core.Epub;
using Lume.Core.Model;

namespace Lume.App.Views;

/// <summary>Pré-visualização que imita um e-reader. O HTML vem do nosso modelo, nunca do arquivo original.</summary>
public partial class ReaderView : UserControl
{
    private sealed record Screenshape(string Name, int Width, int Height)
    {
        public override string ToString() => Name;
    }

    private sealed record Entry(string Id, string Title)
    {
        public override string ToString() => Title;
    }

    private static readonly Screenshape[] Devices =
    [
        new("Kindle Paperwhite", 340, 452), new("Kindle (básico)", 300, 400), new("Kindle Scribe", 420, 560), new("Kindle Oasis", 360, 450),
    ];

    private NativeWebView? _web;
    private Book? _book;
    private Chapter? _chapter;
    private string? _block;
    private int _fontSize = 15;
    private bool _filling;
    private bool _openAtEnd;
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"lume-leitor-{Environment.ProcessId}-{Guid.NewGuid():N}.html");

    public ReaderView()
    {
        InitializeComponent();
        DeviceBox.ItemsSource = Devices;
        DeviceBox.SelectedIndex = 0;
        Paper.ItemsSource = new[] { "Claro", "Sépia", "Escuro" };
        Paper.SelectedIndex = 0;
        DeviceBox.SelectionChanged += (_, _) => { Resize(); Render(); };
        Paper.SelectionChanged += (_, _) => Render();
        Smaller.Click += (_, _) => { _fontSize = Math.Max(11, _fontSize - 1); Render(); };
        Bigger.Click += (_, _) => { _fontSize = Math.Min(26, _fontSize + 1); Render(); };
        Previous.Click += (_, _) => Turn(-1);
        Next.Click += (_, _) => Turn(1);
        Toc.SelectionChanged += (_, _) =>
        {
            if (_filling || Toc.SelectedItem is not Entry entry || _book is null) return;
            _chapter = _book.Chapters.FirstOrDefault(c => c.Id == entry.Id);
            _block = null;
            Render();
        };
        Resize();
        AttachedToVisualTree += (_, _) => CreateWeb();
        DetachedFromVisualTree += (_, _) => { try { File.Delete(_file); } catch (IOException) { } };
    }

    private ComboBox DeviceBox => Device;

    private void Resize()
    {
        var device = (Screenshape)(DeviceBox.SelectedItem ?? Devices[0]);
        Screen.Width = device.Width + 2;
        Screen.Height = device.Height + 2;
    }

    private void CreateWeb()
    {
        if (_web is not null) return;
        try
        {
            _web = new NativeWebView();
            // o leitor só abre a própria página: nada de links para fora
            _web.NavigationStarted += (_, e) => { if (e.Request is { IsFile: false } uri && uri.Scheme != "about") e.Cancel = true; };
            _web.NewWindowRequested += (_, e) => e.Handled = true;
            _web.NavigationCompleted += (_, _) =>
            {
                // voltando de capítulo, abre na última página
                if (_openAtEnd) _ = Script("window.scrollTo(document.documentElement.scrollWidth, 0)");
                else ScrollToBlock();
                _openAtEnd = false;
            };
            Screen.Child = _web;
            Render();
        }
        catch (Exception ex)
        {
            Screen.Child = new TextBlock { Text = "O leitor não está disponível neste computador: " + ex.Message, TextWrapping = Avalonia.Media.TextWrapping.Wrap };
        }
    }

    public void Show(Book book, Chapter chapter, string? blockId)
    {
        var same = _book == book && _chapter?.Id == chapter.Id && blockId is not null && blockId == _block;
        _book = book;
        _chapter = chapter;
        _block = blockId;
        _filling = true;
        var entries = book.Chapters.Where(c => c.Id == chapter.Id || c.Blocks.Any(book.IsVisible)).Select(c => new Entry(c.Id, string.IsNullOrWhiteSpace(c.Title) ? "(sem título)" : c.Title)).ToList();
        Toc.ItemsSource = entries;
        Toc.SelectedItem = entries.FirstOrDefault(e => e.Id == chapter.Id);
        _filling = false;
        if (same) ScrollToBlock();
        else Render();
    }

    private void Render()
    {
        if (_web is null || _book is null || _chapter is null) return;
        var (background, ink) = Paper.SelectedIndex switch { 1 => ("#f1e4c6", "#3a2f1d"), 2 => ("#1f1f1d", "#d6d6cf"), _ => ("#fcfcfa", "#222220") };
        var css = $$"""
            html { background: {{background}}; color: {{ink}}; font-size: {{_fontSize}}px; }
            body { margin: 0; padding: 22px; height: calc(100vh - 44px); column-width: calc(100vw - 44px); column-gap: 44px; column-fill: auto; overflow: visible; hyphens: auto; }
            html { overflow: hidden; }
            a { color: inherit; }
            img { max-height: calc(100vh - 110px); }
            """;
        try
        {
            // por arquivo, para capítulos com muitas imagens não estourarem o limite do navegador interno
            File.WriteAllText(_file, Xhtml.Preview(_book, _chapter, css));
            _web.Source = new Uri(_file + "");
            _web.Refresh();
        }
        catch (IOException) { }
    }

    /// <summary>Vira a página; no começo ou no fim do capítulo, passa para o vizinho.</summary>
    private async void Turn(int direction)
    {
        var edge = direction > 0 ? "window.scrollX >= document.documentElement.scrollWidth - window.innerWidth - 4" : "window.scrollX <= 4";
        var result = await Script($"(function(){{if({edge})return 'fim';window.scrollBy({{left: window.innerWidth * {direction}}});return 'ok';}})()");
        if (result?.Contains("fim") != true || Toc.ItemsSource is not IEnumerable<Entry> entries) return;
        var next = Toc.SelectedIndex + direction;
        if (next < 0 || next >= entries.Count()) return;
        _openAtEnd = direction < 0;
        Toc.SelectedIndex = next;
    }

    private void ScrollToBlock()
    {
        if (_block is not { } id || !id.All(char.IsLetterOrDigit)) return;
        _ = Script($"(function(){{var e=document.querySelector('[data-block=\"{id}\"]');if(!e)return;var x=e.getBoundingClientRect().left+window.scrollX;window.scrollTo(Math.floor(x/window.innerWidth)*window.innerWidth,0);}})()");
    }

    private async Task<string?> Script(string code)
    {
        if (_web is null) return null;
        try { return await _web.InvokeScript(code); }
        catch (Exception) { return null; /* a página ainda está carregando */ }
    }
}
