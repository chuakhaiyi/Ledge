namespace Ledge.App.Controls;

using System.Windows;
using System.Windows.Media;
using Ledge.Core.Models;

/// <summary>
/// Patterns drawn over window backgrounds: crumpled paper for Paper, a starry sky for Midnight.
/// Drawn in code as small repeating tiles, so there are no image files and they stay sharp at any size.
/// </summary>
public static class ThemeArt
{
    /// <summary>Used by Colors.Paper.xaml.</summary>
    public static Brush? PaperFibres => For(ThemeTexture.Paper, onDark: false);
    /// <summary>Used by Colors.Midnight.xaml.</summary>
    public static Brush? NightSky => For(ThemeTexture.Stars, onDark: true);

    private static readonly Dictionary<(ThemeTexture, bool), Brush?> Cache = new();

    /// <summary>The pattern for <paramref name="texture"/>; <paramref name="onDark"/> picks light marks for dark backgrounds.</summary>
    public static Brush? For(ThemeTexture texture, bool onDark)
    {
        if (texture == ThemeTexture.None) return null;
        if (!Cache.TryGetValue((texture, onDark), out var brush))
            Cache[(texture, onDark)] = brush = texture == ThemeTexture.Paper ? Paper(onDark) : Stars(onDark);
        return brush;
    }

    private static Brush Paper(bool onDark)
    {
        // Crumpled paper: the sheet is broken into uneven flat facets, each catching the light a little
        // differently, with sharp creases where the facets meet. The grid wraps around, so tiles join seamlessly.
        const int cells = 7;
        const double size = 560, cell = size / cells, margin = 24;
        var random = new Random(31);
        var jitter = new Vector[cells, cells];
        var flip = new bool[cells, cells];
        var shade = new double[cells, cells, 2];
        var crease = new bool[cells, cells, 3];
        for (var x = 0; x < cells; x++)
        for (var y = 0; y < cells; y++)
        {
            jitter[x, y] = new Vector((random.NextDouble() - .5) * cell * .8, (random.NextDouble() - .5) * cell * .8);
            flip[x, y] = random.Next(2) == 0;
            shade[x, y, 0] = random.NextDouble() * 2 - 1;
            shade[x, y, 1] = random.NextDouble() * 2 - 1;
            for (var k = 0; k < 3; k++) crease[x, y, k] = random.NextDouble() < .45;
        }
        int Wrap(int v) => ((v % cells) + cells) % cells;
        Point Corner(int x, int y) => new Point(x * cell, y * cell) + jitter[Wrap(x), Wrap(y)];
        Color Tone(double value) => onDark
            ? (value > 0 ? Color.FromArgb((byte)(value * 16), 255, 255, 255) : Color.FromArgb((byte)(-value * 30), 0, 0, 0))
            : (value > 0 ? Color.FromArgb((byte)(value * 48), 255, 255, 255) : Color.FromArgb((byte)(-value * 26), 96, 72, 44));

        // Facets, softened with a blur so they read as paper rather than flat shapes.
        var facets = new DrawingVisual { Effect = new System.Windows.Media.Effects.BlurEffect { Radius = 14 } };
        using (var dc = facets.RenderOpen())
        {
            dc.PushTransform(new TranslateTransform(margin, margin));
            for (var x = -1; x <= cells; x++)
            for (var y = -1; y <= cells; y++)
            {
                var (a, b, c, d) = (Corner(x, y), Corner(x + 1, y), Corner(x + 1, y + 1), Corner(x, y + 1));
                var triangles = flip[Wrap(x), Wrap(y)] ? new[] { (a, b, c), (a, c, d) } : new[] { (a, b, d), (b, c, d) };
                for (var t = 0; t < 2; t++)
                {
                    var value = shade[Wrap(x), Wrap(y), t];
                    var (p1, p2, p3) = triangles[t];
                    var fill = new LinearGradientBrush(Tone(value), Tone(value * .55), new Point(0, 0), new Point(1, 1));
                    var geometry = new StreamGeometry();
                    using (var g = geometry.Open()) { g.BeginFigure(p1, true, true); g.LineTo(p2, false, false); g.LineTo(p3, false, false); }
                    dc.DrawGeometry(fill, null, geometry);
                }
            }
            dc.Pop();
        }
        var pixels = (int)(size + margin * 2);
        var render = new System.Windows.Media.Imaging.RenderTargetBitmap(pixels, pixels, 96, 96, PixelFormats.Pbgra32);
        render.Render(facets);
        var soft = new System.Windows.Media.Imaging.CroppedBitmap(render, new Int32Rect((int)margin, (int)margin, (int)size, (int)size));
        soft.Freeze();

        var group = new DrawingGroup { ClipGeometry = new RectangleGeometry(new Rect(0, 0, size, size)) };
        using (var dc = group.Open())
        {
            dc.DrawImage(soft, new Rect(0, 0, size, size));
            // Creases: a fine dark fold with a light edge beside it, on some of the facet edges.
            var fold = new Pen(new SolidColorBrush(onDark ? Color.FromArgb(46, 0, 0, 0) : Color.FromArgb(34, 80, 58, 34)), .8);
            var lit = new Pen(new SolidColorBrush(onDark ? Color.FromArgb(18, 255, 255, 255) : Color.FromArgb(70, 255, 255, 255)), .8);
            for (var x = -1; x <= cells; x++)
            for (var y = -1; y <= cells; y++)
            {
                var (a, b, c, d) = (Corner(x, y), Corner(x + 1, y), Corner(x + 1, y + 1), Corner(x, y + 1));
                var edges = new[] { (a, b), (a, d), flip[Wrap(x), Wrap(y)] ? (a, c) : (b, d) };
                for (var k = 0; k < 3; k++)
                {
                    if (!crease[Wrap(x), Wrap(y), k]) continue;
                    var (from, to) = edges[k];
                    // Real creases wander a little, so bend each one at two points instead of drawing a ruler line.
                    var along = to - from;
                    var across = new Vector(-along.Y, along.X) / Math.Max(along.Length, 1);
                    var wobble = new Random((Wrap(x) * cells + Wrap(y)) * 3 + k); // same bend wherever the tile repeats
                    var bends = new[] { from + along * .33 + across * ((wobble.NextDouble() - .5) * 9), from + along * .67 + across * ((wobble.NextDouble() - .5) * 9) };
                    var line = new StreamGeometry();
                    using (var g = line.Open()) { g.BeginFigure(from, false, false); g.PolyLineTo(new[] { bends[0], bends[1], to }, true, true); }
                    dc.DrawGeometry(null, fold, line);
                    dc.PushTransform(new TranslateTransform(.9, .9));
                    dc.DrawGeometry(null, lit, line);
                    dc.Pop();
                }
            }
            // Fine fibres and specks on top.
            for (var i = 0; i < 600; i++)
            {
                var light = i % 3 == 0;
                var alpha = (byte)(light ? 24 + random.Next(26) : 10 + random.Next(18));
                var color = onDark
                    ? (light ? Color.FromArgb((byte)(alpha / 2), 255, 255, 255) : Color.FromArgb(alpha, 0, 0, 0))
                    : (light ? Color.FromArgb(alpha, 255, 255, 255) : Color.FromArgb(alpha, 92, 70, 44));
                var start = new Point(random.NextDouble() * size, random.NextDouble() * size);
                var angle = random.NextDouble() * Math.PI;
                var length = 2 + random.NextDouble() * 7;
                var pen = new Pen(new SolidColorBrush(color), .3 + random.NextDouble() * .4) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                dc.DrawLine(pen, start, new Point(start.X + Math.Cos(angle) * length, start.Y + Math.Sin(angle) * length));
            }
        }
        return Tile(group, size);
    }

    private static Brush Stars(bool onDark)
    {
        const double size = 420;
        var random = new Random(7);
        var group = new DrawingGroup();
        using (var dc = group.Open())
        {
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, size, size));
            Color Star(byte alpha) => onDark ? Color.FromArgb(alpha, 255, 255, 255) : Color.FromArgb((byte)(alpha / 2), 40, 52, 96);
            for (var i = 0; i < 90; i++)
            {
                var radius = .35 + Math.Pow(random.NextDouble(), 3) * .9;
                dc.DrawEllipse(new SolidColorBrush(Star((byte)(60 + random.Next(170)))), null,
                    new Point(random.NextDouble() * size, random.NextDouble() * size), radius, radius);
            }
            // A few bright stars with a soft glow and a faint sparkle.
            for (var i = 0; i < 4; i++)
            {
                var center = new Point(10 + random.NextDouble() * (size - 20), 10 + random.NextDouble() * (size - 20));
                var glow = 4 + random.NextDouble() * 3;
                dc.DrawEllipse(new RadialGradientBrush(Star(90), Star(0)), null, center, glow, glow);
                dc.DrawEllipse(new SolidColorBrush(Star(240)), null, center, 1.2, 1.2);
                var sparkle = new Pen(new SolidColorBrush(Star(70)), .5);
                dc.DrawLine(sparkle, new Point(center.X - glow * 1.4, center.Y), new Point(center.X + glow * 1.4, center.Y));
                dc.DrawLine(sparkle, new Point(center.X, center.Y - glow * 1.4), new Point(center.X, center.Y + glow * 1.4));
            }
        }
        return Tile(group, size);
    }

    private static Brush Tile(Drawing drawing, double size)
    {
        var brush = new DrawingBrush(drawing)
        {
            Viewport = new Rect(0, 0, size, size), ViewportUnits = BrushMappingMode.Absolute,
            Viewbox = new Rect(0, 0, size, size), ViewboxUnits = BrushMappingMode.Absolute,
            TileMode = TileMode.Tile, Stretch = Stretch.None
        };
        brush.Freeze();
        return brush;
    }
}
