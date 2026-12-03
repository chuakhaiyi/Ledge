namespace Ledge.App.Controls;

using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using Path = System.Windows.Shapes.Path;
using System.Windows.Shell;

/// <summary>Replaces the Windows title bar with Ledge's own glass caption and minimise / maximise / close buttons.</summary>
internal static class WindowCaption
{
    private const int GwlStyle = -16;
    private const int WsSysMenu = 0x00080000;
    private const int DwmCaptionColor = 35;
    private const int DwmColorNone = unchecked((int)0xFFFFFFFE);

    /// <summary>
    /// Removes the system title bar. <paramref name="captionHeight"/> is the draggable strip at the top;
    /// controls inside it need <c>WindowChrome.IsHitTestVisibleInChrome</c> to stay clickable.
    /// </summary>
    public static void Apply(Window window, double captionHeight, bool resizable)
    {
        WindowChrome.SetWindowChrome(window, new WindowChrome
        {
            CaptionHeight = captionHeight,
            ResizeBorderThickness = resizable ? SystemParameters.WindowResizeBorderThickness : new Thickness(0),
            // -1 matches GlassBackdrop's frame extension, so the acrylic glass keeps filling the window.
            GlassFrameThickness = GlassBackdrop.GetEnabled(window) ? new Thickness(-1) : new Thickness(0),
            CornerRadius = new CornerRadius(0),
            UseAeroCaptionButtons = false,
        });
        // Windows still paints its own buttons into an extended glass frame while the window has a system menu.
        if (GlassBackdrop.GetEnabled(window)) window.SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(window).Handle;
            SetWindowLong(hwnd, GwlStyle, GetWindowLong(hwnd, GwlStyle) & ~WsSysMenu);
            // ...and its title-bar colour, which shows through the see-through glass as a dark band in dark themes.
            var none = DwmColorNone;
            DwmSetWindowAttribute(hwnd, DwmCaptionColor, ref none, sizeof(int));
        };
        // Without a system menu Windows no longer turns Alt+F4 into "close".
        window.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.System && e.SystemKey == Key.F4 && Keyboard.Modifiers == ModifierKeys.Alt) { window.Close(); e.Handled = true; }
        };
        // A maximised custom-chrome window hangs past the screen edges by its frame width; pad it back in.
        window.StateChanged += (_, _) => Pad(window);
        window.Loaded += (_, _) => Pad(window);
    }

    private static void Pad(Window window)
    {
        if (window.Content is not FrameworkElement content) return;
        var frame = SystemParameters.WindowResizeBorderThickness;
        content.Margin = window.WindowState == WindowState.Maximized
            ? new Thickness(frame.Left + 4, frame.Top + 4, frame.Right + 4, frame.Bottom + 4)
            : new Thickness(0);
    }

    /// <summary>The minimise, maximise/restore and close buttons, drawn with Ledge's own icons.</summary>
    public static StackPanel Buttons(Window window, bool minimize = true, bool maximize = true)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (minimize) panel.Children.Add(Button("Minimise", "M0,5 H10", "CaptionButton", () => window.WindowState = WindowState.Minimized));
        if (maximize)
        {
            const string maximizeIcon = "M0.5,0.5 H9.5 V9.5 H0.5 Z";
            const string restoreIcon = "M2.5,0.5 H9.5 V7.5 M0.5,2.5 H7.5 V9.5 H0.5 Z";
            var button = Button("Maximise", maximizeIcon, "CaptionButton",
                () => window.WindowState = window.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized);
            void Sync()
            {
                var maximized = window.WindowState == WindowState.Maximized;
                ((Path)button.Content).Data = Geometry.Parse(maximized ? restoreIcon : maximizeIcon);
                var name = maximized ? "Restore" : "Maximise";
                button.ToolTip = name;
                System.Windows.Automation.AutomationProperties.SetName(button, name);
            }
            window.StateChanged += (_, _) => Sync();
            panel.Children.Add(button);
        }
        panel.Children.Add(Button("Close", "M0,0 L10,10 M10,0 L0,10", "CaptionCloseButton", window.Close));
        return panel;
    }

    private static Button Button(string name, string icon, string style, Action click)
    {
        var glyph = new Path { Data = Geometry.Parse(icon), StrokeThickness = 1.2, Width = 10, Height = 10, Stretch = Stretch.None, SnapsToDevicePixels = true };
        glyph.SetBinding(Shape.StrokeProperty, new System.Windows.Data.Binding(nameof(Control.Foreground))
        {
            RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.FindAncestor, typeof(Button), 1)
        });
        var button = new Button { Content = glyph, ToolTip = name, Focusable = false };
        button.SetResourceReference(FrameworkElement.StyleProperty, style);
        System.Windows.Automation.AutomationProperties.SetName(button, name);
        WindowChrome.SetIsHitTestVisibleInChrome(button, true);
        button.Click += (_, _) => click();
        return button;
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint hwnd, int attribute, ref int value, int size);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLong(nint hwnd, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
    private static extern int SetWindowLong(nint hwnd, int index, int value);
}
