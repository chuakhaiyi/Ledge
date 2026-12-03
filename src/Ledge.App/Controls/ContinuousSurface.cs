namespace Ledge.App.Controls;

using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Ledge.Core.Models;

/// <summary>A shared superelliptic surface, with a continuous curve into each straight edge.</summary>
public class ContinuousSurface : Border
{
    private static readonly Brush PaperGrain = CreatePaperGrain();

    private static Brush CreatePaperGrain()
    {
        var tile = new DrawingGroup();
        using (var dc = tile.Open())
        {
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, 48, 48));
            var random = new Random(17);
            var light = new SolidColorBrush(Color.FromArgb(18, 255, 255, 255));
            var dark = new SolidColorBrush(Color.FromArgb(12, 20, 20, 20));
            for (var i = 0; i < 240; i++)
                dc.DrawEllipse(i % 3 == 0 ? dark : light, null,
                    new Point(1 + random.NextDouble() * 46, 1 + random.NextDouble() * 46),
                    .25 + random.NextDouble() * .55, .2);
        }
        var brush = new DrawingBrush(tile)
        {
            Viewport = new Rect(0, 0, 48, 48), ViewportUnits = BrushMappingMode.Absolute,
            TileMode = TileMode.Tile, Stretch = Stretch.None
        };
        brush.Freeze();
        return brush;
    }

    public bool ClipContent { get; set; } = true;
    public static readonly DependencyProperty ElevationProperty = DependencyProperty.Register(
        nameof(Elevation), typeof(double), typeof(ContinuousSurface), new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender));
    public double Elevation { get => (double)GetValue(ElevationProperty); set => SetValue(ElevationProperty, value); }
    public static readonly DependencyProperty PaperTextureProperty = DependencyProperty.Register(
        nameof(PaperTexture), typeof(bool), typeof(ContinuousSurface), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));
    public bool PaperTexture { get => (bool)GetValue(PaperTextureProperty); set => SetValue(PaperTextureProperty, value); }
    /// <summary>A theme pattern drawn over the background (Paper fibres, Midnight stars); null draws nothing.</summary>
    public static readonly DependencyProperty DecorationProperty = DependencyProperty.Register(
        nameof(Decoration), typeof(Brush), typeof(ContinuousSurface), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public Brush? Decoration { get => (Brush?)GetValue(DecorationProperty); set => SetValue(DecorationProperty, value); }

    public static Geometry Outline(Rect rect, double radius)
    {
        radius = Math.Clamp(radius, 0, Math.Min(rect.Width, rect.Height) / 2);
        var geometry = new StreamGeometry();
        using (var context = geometry.Open())
        {
            var centers = new[] { new Point(rect.Right - radius, rect.Top + radius), new Point(rect.Right - radius, rect.Bottom - radius),
                new Point(rect.Left + radius, rect.Bottom - radius), new Point(rect.Left + radius, rect.Top + radius) };
            context.BeginFigure(new Point(rect.Left + radius, rect.Top), true, true);
            for (var corner = 0; corner < 4; corner++)
            {
                for (var step = 0; step <= 24; step++)
                {
                    var angle = (-90 + corner * 90 + step * 90.0 / 24) * Math.PI / 180;
                    var x = Math.Cos(angle); var y = Math.Sin(angle);
                    context.LineTo(new Point(centers[corner].X + radius * Math.CopySign(Math.Sqrt(Math.Abs(x)), x),
                        centers[corner].Y + radius * Math.CopySign(Math.Sqrt(Math.Abs(y)), y)), true, false);
                }
            }
        }
        geometry.Freeze();
        return geometry;
    }

    protected override void OnRender(DrawingContext dc)
    {
        var bounds = new Rect(.5, .5, Math.Max(0, ActualWidth - 1), Math.Max(0, ActualHeight - 1));
        var shape = Outline(bounds, CornerRadius.TopLeft);
        if (Elevation > 0 && !SystemParameters.HighContrast)
        {
            // Two shadow lobes: broad ambient separation and a small contact shadow.
            for (var i = 10; i >= 1; i--)
            {
                dc.PushTransform(new TranslateTransform(0, 2 + Elevation * .25));
                dc.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromArgb((byte)(i < 3 ? 7 : 3), 0, 0, 0)), i * Elevation / 5), shape);
                dc.Pop();
            }
        }
        dc.DrawGeometry(Background, BorderBrush == null ? null : new Pen(BorderBrush, Math.Max(BorderThickness.Left, BorderThickness.Top)), shape);
        if (Decoration != null && !SystemParameters.HighContrast) dc.DrawGeometry(Decoration, null, shape);
        if (PaperTexture && !SystemParameters.HighContrast && ActualWidth > 2 && ActualHeight > 2)
        {
            // Share a frozen tile so grain stays stable during resizing, without masks or bitmap assets.
            dc.DrawGeometry(PaperGrain, null, shape);
            dc.DrawLine(new Pen(new SolidColorBrush(Color.FromArgb(22, 255, 255, 255)), 1),
                new Point(CornerRadius.TopLeft, .8), new Point(Math.Max(CornerRadius.TopLeft, ActualWidth - CornerRadius.TopRight), .8));
        }
        if (Elevation > 0 && BorderThickness.Left > 0 && !PaperTexture && !SystemParameters.HighContrast)
            dc.DrawGeometry(null, new Pen(new LinearGradientBrush(Color.FromArgb(95, 255, 255, 255), Colors.Transparent, 90), 1), shape);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var result = base.ArrangeOverride(finalSize);
        if (Child != null)
        {
            var x = Padding.Left + BorderThickness.Left;
            var y = Padding.Top + BorderThickness.Top;
            Child.Clip = ClipContent ? Outline(new Rect(-x + .5, -y + .5, Math.Max(0, finalSize.Width - 1), Math.Max(0, finalSize.Height - 1)), CornerRadius.TopLeft) : null;
        }
        return result;
    }

    public static Brush NotePaperFill(string? color)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color.ToHex()));
        brush.Freeze();
        return brush;
    }
}
