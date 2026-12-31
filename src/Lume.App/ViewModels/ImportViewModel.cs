using System.Collections.ObjectModel;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lume.App.Services;
using Lume.Core.Conversion;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Exceptions;

namespace Lume.App.ViewModels;

public sealed partial class PageItem(int number) : ObservableObject
{
    public int Number { get; } = number;
    [ObservableProperty] private bool _included = true;
    [ObservableProperty] private Bitmap? _thumbnail;
    [ObservableProperty] private string _note = "";
    public string Label => "Página " + Number;
}

public sealed partial class ImportViewModel(MainViewModel main, string path) : ObservableObject
{
    private CancellationTokenSource? _cancel;
    private bool _closed;

    public string FileName { get; } = Path.GetFileName(path);
    public ObservableCollection<PageItem> Pages { get; } = [];

    [ObservableProperty] private bool _needsPassword;
    [ObservableProperty] private bool _isReady;
    [ObservableProperty] private bool _isConverting;
    [ObservableProperty] private string _password = "";
    [ObservableProperty] private string _message = "Abrindo o PDF…";
    [ObservableProperty] private double _percent;

    public async Task Load()
    {
        try
        {
            var (count, notices) = await Task.Run(() =>
            {
                var options = new ParsingOptions();
                if (Password.Length > 0) options.Password = Password;
                using var doc = PdfDocument.Open(path, options);
                var found = Enumerable.Range(1, doc.NumberOfPages)
                    .Where(n => n <= 8 || n > doc.NumberOfPages - 4)
                    .Where(n => Converter.IsDistributorNotice(doc.GetPage(n).Text)).ToHashSet();
                return (doc.NumberOfPages, found);
            });
            NeedsPassword = false;
            IsReady = true;
            Message = count == 1 ? "1 página. Desmarque o que não faz parte do livro." : $"{count} páginas. Desmarque o que não faz parte do livro.";
            Pages.Clear();
            for (var i = 1; i <= count; i++)
                Pages.Add(notices.Contains(i) ? new PageItem(i) { Included = false, Note = "Aviso de quem distribuiu" } : new PageItem(i));
            _ = LoadThumbnails();
        }
        catch (PdfDocumentEncryptedException)
        {
            NeedsPassword = true;
            Message = Password.Length == 0 ? "Este PDF tem senha. Digite a senha para abrir." : "A senha não abriu o arquivo. Tente de novo.";
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Message = "Não foi possível ler este PDF: " + ex.Message;
        }
    }

    private async Task LoadThumbnails()
    {
        foreach (var page in Pages.ToList())
        {
            if (_closed) return;
            page.Thumbnail = Pdf.ToBitmap(await Pdf.RenderPng(path, page.Number, 24, Password.Length > 0 ? Password : null));
        }
    }

    [RelayCommand]
    private Task Unlock() => Load();

    [RelayCommand]
    private async Task Convert()
    {
        _closed = true;
        IsReady = false;
        IsConverting = true;
        _cancel = new CancellationTokenSource();
        var progress = new Progress<(string Stage, double Percent)>(p => (Message, Percent) = p);
        var excluded = Pages.Where(p => !p.Included).Select(p => p.Number).ToList();
        var password = Password.Length > 0 ? Password : null;
        try
        {
            var result = await Task.Run(() => Converter.ConvertFile(path, password, null, progress, _cancel.Token));
            _cancel.Token.ThrowIfCancellationRequested();
            var book = result.Book;
            // páginas desmarcadas ficam guardadas e podem voltar depois
            book.RemovedPages.UnionWith(excluded);
            if (excluded.Contains(1)) book.CoverImageId = null;
            if (book.CoverImageId is null && await Pdf.RenderPng(path, Pages.FirstOrDefault(p => p.Included)?.Number ?? 1, 150, password) is { } cover)
                book.CoverImageId = book.AddImage(cover, "image/png");
            _cancel.Token.ThrowIfCancellationRequested();
            if (result.Lost.Count > 0)
                await main.Dialogs.Ask("Confira o texto", $"{result.Lost.Count} trecho(s) do PDF não apareceram no livro:\n\n" + string.Join("\n", result.Lost.Take(12)), "Entendi");
            await main.AddBook(book, path, null);
        }
        // se outro arquivo já tomou a tela, não há para onde voltar
        catch (OperationCanceledException) { if (main.Page == this) main.GoHomeCommand.Execute(null); }
        catch (Exception ex) when (ex is NoTextException or PdfPasswordRequiredException or IOException or InvalidDataException)
        {
            IsConverting = false;
            Message = ex.Message;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            IsConverting = false;
            Message = "A conversão falhou: " + ex.Message;
        }
    }

    /// <summary>Para o que estiver fazendo, sem mudar de tela.</summary>
    public void Abort()
    {
        _closed = true;
        _cancel?.Cancel();
    }

    [RelayCommand]
    private void Cancel()
    {
        var converting = IsConverting;
        Abort();
        if (!converting) main.GoHomeCommand.Execute(null);
    }
}
