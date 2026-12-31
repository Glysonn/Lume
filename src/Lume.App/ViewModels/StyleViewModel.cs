using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lume.App.Services;
using Lume.Core.Model;

namespace Lume.App.ViewModels;

public sealed partial class StyleViewModel : ObservableObject
{
    private readonly MainViewModel _main;

    public StyleViewModel(MainViewModel main, Book book)
    {
        _main = main;
        Book = book;
        LoadCover();
    }

    public Book Book { get; }
    public bool CanStyleText => _main.MetadataOnlySource is null;
    public bool HasPdf => Book.SourcePdfPath is { } p && File.Exists(p);
    private BookMetadata M => Book.Metadata;

    public event Action? PreviewChanged;

    private void Set(Action action, bool preview = false)
    {
        action();
        _main.BookTitle = M.Title;
        _main.Touch();
        if (preview) PreviewChanged?.Invoke();
    }

    public string Title { get => M.Title; set => Set(() => M.Title = value ?? ""); }
    public string Authors { get => string.Join("; ", M.Authors); set => Set(() => M.Authors = Split(value)); }
    public string Series { get => M.Series; set => Set(() => M.Series = value ?? ""); }
    public string SeriesNumber { get => M.SeriesNumber; set => Set(() => M.SeriesNumber = value ?? ""); }
    public string Publisher { get => M.Publisher; set => Set(() => M.Publisher = value ?? ""); }
    public string Date { get => M.Date; set => Set(() => M.Date = value ?? ""); }
    public string Language { get => M.Language; set => Set(() => M.Language = value ?? ""); }
    public string Isbn { get => M.Isbn; set => Set(() => M.Isbn = value ?? ""); }
    public string Subjects { get => string.Join("; ", M.Subjects); set => Set(() => M.Subjects = Split(value)); }
    public string Description { get => M.Description; set => Set(() => M.Description = value ?? ""); }
    private static List<string> Split(string? s) => (s ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

    public string[] Fonts { get; } = ["Serifada", "Do leitor", "Sem serifa"];
    public string[] Indents { get; } = ["Médio", "Pequeno", "Nenhum"];
    public string[] Spacings { get; } = ["Normal", "Compacta", "Ampla"];
    public string[] Aligns { get; } = ["Justificado", "À esquerda"];
    public int Font { get => (int)Book.Style.Font; set => Set(() => Book.Style.Font = (FontChoice)Math.Max(0, value), true); }
    public int Indent { get => (int)Book.Style.Indent; set => Set(() => Book.Style.Indent = (IndentChoice)Math.Max(0, value), true); }
    public int Spacing { get => (int)Book.Style.Spacing; set => Set(() => Book.Style.Spacing = (LineSpacing)Math.Max(0, value), true); }
    public int Align { get => (int)Book.Style.Align; set => Set(() => Book.Style.Align = (TextAlignChoice)Math.Max(0, value), true); }

    [ObservableProperty] private Bitmap? _cover;
    [ObservableProperty] private bool _showCrop;
    [ObservableProperty] private double _cropLeft;
    [ObservableProperty] private double _cropTop;
    [ObservableProperty] private double _cropRight;
    [ObservableProperty] private double _cropBottom;
    [ObservableProperty] private int _pdfPage = 1;

    private void LoadCover() => Cover = Book.Cover is { } c && c.MediaType != "image/svg+xml" ? new Bitmap(new MemoryStream(c.Data)) : null;

    private void SetCover(byte[] data, string type)
    {
        Set(() => Book.CoverImageId = Book.AddImage(data, type));
        _main.CoverChanged = true;
        LoadCover();
    }

    [RelayCommand]
    private async Task ChooseCover()
    {
        if (await _main.Dialogs.OpenFile("Escolher imagem da capa", "*.png", "*.jpg", "*.jpeg") is not { } path) return;
        var data = await File.ReadAllBytesAsync(path);
        if (BookImage.DetectType(data) is { } type) SetCover(data, type);
    }

    [RelayCommand]
    private async Task CoverFromPdf()
    {
        if (HasPdf && await Pdf.RenderPng(Book.SourcePdfPath!, Math.Clamp(PdfPage, 1, Math.Max(1, Book.PageCount)), 150) is { } png)
            SetCover(png, "image/png");
    }

    [RelayCommand] private void Crop() => ShowCrop = !ShowCrop;

    [RelayCommand]
    private void ApplyCrop()
    {
        if (Book.Cover is not { } c) return;
        SetCover(Pdf.Crop(c.Data, CropLeft, CropTop, CropRight, CropBottom), "image/png");
        CropLeft = CropTop = CropRight = CropBottom = 0;
        ShowCrop = false;
    }

    [RelayCommand]
    private void RemoveCover()
    {
        Set(() => Book.CoverImageId = null);
        _main.CoverChanged = true;
        LoadCover();
    }
}
