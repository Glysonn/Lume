using Lume.Core.Model;
using SkiaSharp;

namespace Lume.Tests;

public class ImageTests
{
    private static byte[] Png()
    {
        using var bitmap = new SKBitmap(20, 30);
        bitmap.Erase(SKColors.Orange);
        using var data = bitmap.Encode(SKEncodedImageFormat.Png, 90);
        return data.ToArray();
    }

    [Fact]
    public void ImagemBoaEhLegivel() => Assert.True(BookImage.IsReadable(Png()));

    [Theory]
    [InlineData(new byte[] { })]
    [InlineData(new byte[] { 0x89, (byte)'P', (byte)'N', (byte)'G', 1, 2, 3, 4 })]
    [InlineData(new byte[] { 0xFF, 0xD8, 0xFF, 0, 1, 2, 3, 4 })]
    public void ImagemCorrompidaNaoEhLegivelNemLancaErro(byte[] data) => Assert.False(BookImage.IsReadable(data));
}
