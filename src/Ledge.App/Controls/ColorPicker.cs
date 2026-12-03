namespace Ledge.App.Controls;

using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

/// <summary>
/// Pick a colour by sight: a square for how strong and how light the colour is, a rainbow bar for the colour itself,
/// and a row of ready-made swatches. No colour codes to type.
/// </summary>
internal sealed class ColorPicker : StackPanel
{
    private const double FieldWidth = 320, FieldHeight = 170, ThumbSize = 16;
    private readonly Border _field;
    private readonly Canvas _fieldLayer;
    private readonly Ellipse _fieldThumb;
    private readonly Canvas _hueLayer;
    private readonly Border _hueThumb;
    private double _hue, _saturation, _value;

    public event Action<Color>? ColorChanged;

    public ColorPicker(Color initial, IEnumerable<Color> swatches)
    {
        // Colour square: pure colour on the right, white on the left, black at the bottom.
        _field = new Border { Width = FieldWidth, Height = FieldHeight };
        var whiteFade = new Rectangle { Fill = new LinearGradientBrush(Colors.White, Color.FromArgb(0, 255, 255, 255), 0) };
        var blackFade = new Rectangle { Fill = new LinearGradientBrush(Color.FromArgb(0, 0, 0, 0), Colors.Black, 90) };
        _fieldThumb = Thumb();
        _fieldLayer = new Canvas { Width = FieldWidth, Height = FieldHeight, Background = Brushes.Transparent, Focusable = true, Cursor = Cursors.Cross, ClipToBounds = false };
        _fieldLayer.Children.Add(_fieldThumb);
        var field = new Grid { Width = FieldWidth, Height = FieldHeight, Clip = new RectangleGeometry(new Rect(0, 0, FieldWidth, FieldHeight), 12, 12) };
        field.Children.Add(_field);
        field.Children.Add(whiteFade);
        field.Children.Add(blackFade);
        var fieldHost = new Grid { HorizontalAlignment = HorizontalAlignment.Left };
        fieldHost.Children.Add(field);
        fieldHost.Children.Add(_fieldLayer);
        System.Windows.Automation.AutomationProperties.SetName(_fieldLayer, "Colour strength and lightness. Arrow keys adjust.");
        Track(_fieldLayer, p => { _saturation = Math.Clamp(p.X / FieldWidth, 0, 1); _value = 1 - Math.Clamp(p.Y / FieldHeight, 0, 1); Changed(); });
        _fieldLayer.KeyDown += (_, e) =>
        {
            var step = Keyboard.Modifiers == ModifierKeys.Shift ? .1 : .02;
            if (e.Key == Key.Left) _saturation = Math.Max(0, _saturation - step);
            else if (e.Key == Key.Right) _saturation = Math.Min(1, _saturation + step);
            else if (e.Key == Key.Up) _value = Math.Min(1, _value + step);
            else if (e.Key == Key.Down) _value = Math.Max(0, _value - step);
            else return;
            e.Handled = true;
            Changed();
        };

        // Rainbow bar: the colour itself.
        var rainbow = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
        foreach (var (offset, color) in new[] { (0.0, "#FF0000"), (1 / 6.0, "#FFFF00"), (2 / 6.0, "#00FF00"), (3 / 6.0, "#00FFFF"), (4 / 6.0, "#0000FF"), (5 / 6.0, "#FF00FF"), (1.0, "#FF0000") })
            rainbow.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(color), offset));
        var hueBar = new Border { Width = FieldWidth, Height = 14, CornerRadius = new CornerRadius(7), Background = rainbow };
        _hueThumb = new Border { Width = 8, Height = 22, CornerRadius = new CornerRadius(4), BorderBrush = Brushes.White, BorderThickness = new Thickness(2), Background = Brushes.Transparent, IsHitTestVisible = false };
        _hueThumb.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 4, ShadowDepth = 0, Opacity = .5 };
        _hueLayer = new Canvas { Width = FieldWidth, Height = 22, Background = Brushes.Transparent, Focusable = true, Cursor = Cursors.Hand };
        _hueLayer.Children.Add(_hueThumb);
        var hueHost = new Grid { HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 12, 0, 0) };
        hueHost.Children.Add(hueBar);
        hueHost.Children.Add(_hueLayer);
        System.Windows.Automation.AutomationProperties.SetName(_hueLayer, "Colour. Left and right arrow keys adjust.");
        Track(_hueLayer, p => { _hue = Math.Clamp(p.X / FieldWidth, 0, 1) * 359.9; Changed(); });
        _hueLayer.KeyDown += (_, e) =>
        {
            var step = Keyboard.Modifiers == ModifierKeys.Shift ? 20 : 4;
            if (e.Key == Key.Left) _hue = Math.Max(0, _hue - step);
            else if (e.Key == Key.Right) _hue = Math.Min(359.9, _hue + step);
            else return;
            e.Handled = true;
            Changed();
        };

        // Ready-made swatches.
        var row = new WrapPanel { Margin = new Thickness(0, 14, 0, 0), MaxWidth = FieldWidth, HorizontalAlignment = HorizontalAlignment.Left };
        foreach (var swatch in swatches)
        {
            var button = new Button { Width = 26, Height = 26, Margin = new Thickness(0, 0, 8, 8), Cursor = Cursors.Hand, ToolTip = "Use this colour" };
            button.Template = SwatchTemplate();
            button.Background = new SolidColorBrush(swatch);
            button.Click += (_, _) => { Color = swatch; ColorChanged?.Invoke(swatch); };
            System.Windows.Automation.AutomationProperties.SetName(button, "Swatch");
            row.Children.Add(button);
        }

        Children.Add(fieldHost);
        Children.Add(hueHost);
        Children.Add(row);
        Color = initial;
    }

    public Color Color
    {
        get => FromHsv(_hue, _saturation, _value);
        set
        {
            (var hue, _saturation, _value) = ToHsv(value);
            if (_saturation > 0.01 && _value > 0.01) _hue = hue; // greys and black have no colour of their own: keep the bar where it was
            Refresh();
        }
    }

    private void Changed()
    {
        Refresh();
        ColorChanged?.Invoke(Color);
    }

    private void Refresh()
    {
        _field.Background = new SolidColorBrush(FromHsv(_hue, 1, 1));
        Canvas.SetLeft(_fieldThumb, _saturation * FieldWidth - ThumbSize / 2);
        Canvas.SetTop(_fieldThumb, (1 - _value) * FieldHeight - ThumbSize / 2);
        _fieldThumb.Fill = new SolidColorBrush(Color);
        Canvas.SetLeft(_hueThumb, _hue / 360 * FieldWidth - 4);
        Canvas.SetTop(_hueThumb, 0);
    }

    private static Ellipse Thumb() => new()
    {
        Width = ThumbSize, Height = ThumbSize, Stroke = Brushes.White, StrokeThickness = 2.5, IsHitTestVisible = false,
        Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 5, ShadowDepth = 0, Opacity = .6 }
    };

    private static void Track(FrameworkElement layer, Action<Point> moved)
    {
        layer.MouseLeftButtonDown += (_, e) => { layer.Focus(); layer.CaptureMouse(); moved(e.GetPosition(layer)); e.Handled = true; };
        layer.MouseMove += (_, e) => { if (layer.IsMouseCaptured) moved(e.GetPosition(layer)); };
        layer.MouseLeftButtonUp += (_, _) => layer.ReleaseMouseCapture();
    }

    private static ControlTemplate SwatchTemplate()
    {
        var template = new ControlTemplate(typeof(Button));
        var ring = new FrameworkElementFactory(typeof(Border));
        ring.SetValue(Border.CornerRadiusProperty, new CornerRadius(13));
        ring.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
        ring.SetValue(Border.BorderThicknessProperty, new Thickness(1));
        ring.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
        template.VisualTree = ring;
        return template;
    }

    public static Color FromHsv(double hue, double saturation, double value)
    {
        var c = value * saturation;
        var x = c * (1 - Math.Abs(hue / 60 % 2 - 1));
        var m = value - c;
        var (r, g, b) = (hue % 360) switch
        {
            < 60 => (c, x, 0d), < 120 => (x, c, 0d), < 180 => (0d, c, x),
            < 240 => (0d, x, c), < 300 => (x, 0d, c), _ => (c, 0d, x)
        };
        return Color.FromRgb((byte)Math.Round((r + m) * 255), (byte)Math.Round((g + m) * 255), (byte)Math.Round((b + m) * 255));
    }

    public static (double Hue, double Saturation, double Value) ToHsv(Color color)
    {
        double r = color.R / 255.0, g = color.G / 255.0, b = color.B / 255.0;
        var max = Math.Max(r, Math.Max(g, b));
        var delta = max - Math.Min(r, Math.Min(g, b));
        var hue = delta == 0 ? 0 : max == r ? 60 * ((g - b) / delta % 6) : max == g ? 60 * ((b - r) / delta + 2) : 60 * ((r - g) / delta + 4);
        return (hue < 0 ? hue + 360 : hue, max == 0 ? 0 : delta / max, max);
    }

    public static string Hex(Color color) => $"#{color.R:X2}{color.G:X2}{color.B:X2}";
}
