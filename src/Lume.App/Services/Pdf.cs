using Avalonia.Media.Imaging;
using PDFtoImage;
using SkiaSharp;

namespace Lume.App.Services;

/// <summary>Miniaturas e páginas do PDF. O PDFium não aceita chamadas simultâneas.</summary>
public static class Pdf
{
    private static readonly SemaphoreSlim Gate = new(1);

    public static async Task<byte[]?> RenderPng(string path, int page, int dpi, string? password = null)
    {
        await Gate.WaitAsync();
        try
        {
            return await Task.Run(() =>
            {
                using var stream = File.OpenRead(path);
#pragma warning disable CA1416
                using var bitmap = Conversion.ToImage(stream, page - 1, password: password, options: new RenderOptions(Dpi: dpi));
#pragma warning restore CA1416
                using var data = bitmap.Encode(SKEncodedImageFormat.Png, 90);
                return data.ToArray();
            });
        }
        catch (Exception) { return null; }
        finally { Gate.Release(); }
    }

    public static Bitmap? ToBitmap(byte[]? png) => png is null ? null : new Bitmap(new MemoryStream(png));

    /// <summary>Recorta a imagem tirando uma porcentagem de cada lado.</summary>
    public static byte[] Crop(byte[] data, double left, double top, double right, double bottom)
    {
        using var source = SKBitmap.Decode(data);
        var area = new SKRectI((int)(source.Width * left / 100), (int)(source.Height * top / 100),
            (int)(source.Width * (1 - right / 100)), (int)(source.Height * (1 - bottom / 100)));
        if (area.Width < 10 || area.Height < 10) return data;
        using var target = new SKBitmap(area.Width, area.Height);
        source.ExtractSubset(target, area);
        using var png = target.Encode(SKEncodedImageFormat.Png, 95);
        return png.ToArray();
    }
}
