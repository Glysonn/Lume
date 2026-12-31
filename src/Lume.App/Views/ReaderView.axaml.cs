using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Styling;
using Lume.Core.Epub;
using Lume.Core.Model;
using Lume.Core.Reading;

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
    /// <summary>Script que leva ao lugar pedido assim que a página carregar.</summary>
    private string? _target;

    /// <summary>Avisa quando a página aberta muda, para lembrar onde parou.</summary>
    public event Action<Place>? PlaceChanged;
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"lume-leitor-{Environment.ProcessId}-{Guid.NewGuid():N}.html");

    public ReaderView()
    {
        InitializeComponent();
        DeviceBox.ItemsSource = Devices;
        DeviceBox.SelectedIndex = 0;
        Paper.ItemsSource = new[] { "Claro", "Sépia", "Escuro" };
        Paper.SelectedIndex = 0;
        DeviceBox.SelectionChanged += (_, _) => Restyle(Resize);
        Paper.SelectionChanged += (_, _) => Restyle(() => { });
        Smaller.Click += (_, _) => Restyle(() => _fontSize = Math.Max(11, _fontSize - 1));
        Bigger.Click += (_, _) => Restyle(() => _fontSize = Math.Min(26, _fontSize + 1));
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
            _web.NavigationCompleted += async (_, _) =>
            {
                if (_target is { } target) await Script(target);
                else ScrollToBlock();
                await Report();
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
        _target = null;
        var same = _book == book && _chapter?.Id == chapter.Id && blockId is not null && blockId == _block;
        _book = book;
        _chapter = chapter;
        _block = blockId;
        ListChapters();
        if (same) ScrollToBlock();
        else Render();
    }

    private void ListChapters()
    {
        if (_book is not { } book || _chapter is not { } chapter) return;
        _filling = true;
        var entries = book.Chapters.Where(c => c.Id == chapter.Id || c.Blocks.Any(book.IsVisible)).Select(c => new Entry(c.Id, string.IsNullOrWhiteSpace(c.Title) ? "(sem título)" : c.Title)).ToList();
        Toc.ItemsSource = entries;
        Toc.SelectedItem = entries.FirstOrDefault(e => e.Id == chapter.Id);
        _filling = false;
    }

    public void ShowPlace(Book book, Place place)
    {
        if (book.Chapters.Count == 0) return;
        var fraction = Math.Clamp(place.Fraction, 0, 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
        var index = Math.Clamp(place.Chapter, 0, book.Chapters.Count - 1);
        // capítulo só com páginas removidas não tem o que mostrar: vai para o seguinte
        while (index < book.Chapters.Count - 1 && !book.Chapters[index].Blocks.Any(book.IsVisible)) index++;
        Open(book, index,
            $"(function(){{var w=window.innerWidth;window.scrollTo(Math.floor({fraction}*document.documentElement.scrollWidth/w+0.02)*w,0);}})()");
    }

    /// <summary>Abre o capítulo, marca o trecho achado e vai para a página dele.</summary>
    public void ShowHit(Book book, SearchHit hit)
    {
        if (!hit.BlockId.All(char.IsLetterOrDigit)) return;
        Open(book, hit.Chapter, $$"""
            (function(){
              document.querySelectorAll('mark').forEach(function(m){m.replaceWith(m.textContent);});
              var block=document.querySelector('[data-block="{{hit.BlockId}}"]'); if(!block) return;
              block.normalize();
              var word={{JsonSerializer.Serialize(hit.Match)}}, left={{hit.Nth}}, spot=block, walk=document.createTreeWalker(block,NodeFilter.SHOW_TEXT), node;
              while((node=walk.nextNode())){
                var at=node.data.indexOf(word);
                while(at>=0&&left>0){left--;at=node.data.indexOf(word,at+word.length);}
                if(at<0) continue;
                var range=document.createRange(); range.setStart(node,at); range.setEnd(node,at+word.length);
                spot=document.createElement('mark'); range.surroundContents(spot); break;
              }
              var x=spot.getClientRects()[0].left+window.scrollX;
              window.scrollTo(Math.floor(x/window.innerWidth)*window.innerWidth,0);
            })()
            """);
    }

    private void Open(Book book, int chapter, string script)
    {
        var next = book.Chapters[chapter];
        var loaded = _book == book && _chapter == next;
        _book = book;
        _chapter = next;
        _block = null;
        _target = script;
        ListChapters();
        if (!loaded) Render();
        else _ = Script(script).ContinueWith(_ => Report(), TaskScheduler.FromCurrentSynchronizationContext());
    }

    /// <summary>Lugar e primeiras palavras da página aberta.</summary>
    public async Task<(Place Place, string Snippet)?> CurrentPage()
    {
        if (_book is null || _chapter is null) return null;
        var answer = await Script("""
            (function(){
              var f=window.scrollX/document.documentElement.scrollWidth, t='';
              var r=document.caretRangeFromPoint&&document.caretRangeFromPoint(26,30);
              if(r&&r.startContainer.nodeType===3) t=r.startContainer.data.substring(r.startOffset).trim().substring(0,70);
              return f+'|'+t;
            })()
            """);
        if (answer is null) return null;
        if (answer.StartsWith('"')) answer = JsonSerializer.Deserialize<string>(answer) ?? "";
        var parts = answer.Split('|', 2);
        if (!double.TryParse(parts[0], System.Globalization.CultureInfo.InvariantCulture, out var fraction) || !double.IsFinite(fraction)) return null;
        var snippet = parts.Length > 1 && parts[1].Length > 0 ? parts[1] : _chapter.Title;
        return (new Place(_book.Chapters.IndexOf(_chapter), fraction), snippet);
    }

    private async Task Report()
    {
        if (PlaceChanged is not null && await CurrentPage() is var (place, _)) PlaceChanged(place);
    }

    /// <summary>Troca tamanho, fonte ou papel sem perder o lugar.</summary>
    private async void Restyle(Action change)
    {
        var page = await CurrentPage();
        change();
        if (page is var (place, _) && _book is not null) _target = $"(function(){{var w=window.innerWidth;window.scrollTo(Math.floor({place.Fraction.ToString(System.Globalization.CultureInfo.InvariantCulture)}*document.documentElement.scrollWidth/w+0.02)*w,0);}})()";
        Render();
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
            mark { background: #e3a63a; color: #1d1d1b; }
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
        _target = null;
        _block = null;
        if (result?.Contains("fim") != true || Toc.ItemsSource is not IEnumerable<Entry> entries)
        {
            await Report();
            return;
        }
        var next = Toc.SelectedIndex + direction;
        if (next < 0 || next >= entries.Count()) return;
        // voltando de capítulo, abre na última página
        _target = direction < 0 ? "window.scrollTo(document.documentElement.scrollWidth, 0)" : null;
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
