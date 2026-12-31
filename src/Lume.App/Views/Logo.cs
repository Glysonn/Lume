using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Lume.App.Views;

/// <summary>A logo "Marcador", desenhada na mesma grade de 64 do SVG.</summary>
public sealed class Logo : Control
{
    public override void Render(DrawingContext context)
    {
        var scale = Math.Min(Bounds.Width, Bounds.Height) / 64;
        using var _ = context.PushTransform(Matrix.CreateScale(scale, scale));
        context.DrawRectangle(Brush.Parse("#1E5A48"), null, new RoundedRect(new Rect(0, 0, 64, 64), 14));
        context.DrawGeometry(Brush.Parse("#F6F2E8"), null, Geometry.Parse("M18,0 H35 V48 L26.5,40.5 L18,48 Z"));
        context.FillRectangle(Brush.Parse("#E3A63A"), new Rect(41, 34, 11, 11));
    }
}
