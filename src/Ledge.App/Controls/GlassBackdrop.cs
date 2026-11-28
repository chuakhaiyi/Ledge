namespace Ledge.App.Controls;

using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

/// <summary>One OS-composited backdrop per compatible window; layered windows keep the material fallback.</summary>
public static class GlassBackdrop
{
    private static readonly DependencyPropertyKey ActivePropertyKey = DependencyProperty.RegisterAttachedReadOnly(
        "Active", typeof(bool), typeof(GlassBackdrop), new PropertyMetadata(false));
    public static readonly DependencyProperty ActiveProperty = ActivePropertyKey.DependencyProperty;
    public static bool GetActive(DependencyObject target) => (bool)target.GetValue(ActiveProperty);
    public static readonly DependencyProperty EnabledProperty = DependencyProperty.RegisterAttached(
        "Enabled", typeof(bool), typeof(GlassBackdrop), new PropertyMetadata(false, OnEnabledChanged));
    public static void SetEnabled(DependencyObject target, bool value) => target.SetValue(EnabledProperty, value);
    public static bool GetEnabled(DependencyObject target) => (bool)target.GetValue(EnabledProperty);

    public static readonly DependencyProperty TintProperty = DependencyProperty.RegisterAttached(
        "Tint", typeof(Color), typeof(GlassBackdrop), new PropertyMetadata(Colors.White, OnTintChanged));
    public static void SetTint(DependencyObject target, Color value) => target.SetValue(TintProperty, value);
    public static Color GetTint(DependencyObject target) => (Color)target.GetValue(TintProperty);

    private static void OnEnabledChanged(DependencyObject target, DependencyPropertyChangedEventArgs e)
    {
        if (target is not Window window) return;
        if ((bool)e.NewValue)
        {
            window.SourceInitialized += OnSourceInitialized;
            window.SetResourceReference(TintProperty, "GlassBaseColor");
        }
        else window.SourceInitialized -= OnSourceInitialized;
        Apply(window);
    }

    private static void OnSourceInitialized(object? sender, EventArgs e) => Apply((Window)sender!);
    private static void OnTintChanged(DependencyObject target, DependencyPropertyChangedEventArgs e)
    {
        if (target is Window window && GetEnabled(window)) Apply(window);
    }

    private static void Apply(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == 0 || window.AllowsTransparency || !OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22621)) return;
        var backdrop = GetEnabled(window) && !SystemParameters.HighContrast ? 3 : 1; // Desktop Acrylic / none.
        var borderColor = backdrop == 3 ? -2 : -1; // DWMWA_COLOR_NONE / DEFAULT.
        DwmSetWindowAttribute(hwnd, 34, ref borderColor, sizeof(int));
        var tint = GetTint(window);
        var dark = tint.R + tint.G + tint.B < 384 ? 1 : 0;
        DwmSetWindowAttribute(hwnd, 20, ref dark, sizeof(int));
        var result = DwmSetWindowAttribute(hwnd, 38, ref backdrop, sizeof(int));
        if (result >= 0 && backdrop == 3)
        {
            var margins = new Margins { Left = -1, Right = -1, Top = -1, Bottom = -1 };
            if (DwmExtendFrameIntoClientArea(hwnd, ref margins) >= 0)
            {
                if (HwndSource.FromHwnd(hwnd)?.CompositionTarget is { } target) target.BackgroundColor = Colors.Transparent;
                window.SetCurrentValue(Window.BackgroundProperty, Brushes.Transparent);
                window.SetValue(ActivePropertyKey, true);
                return;
            }
        }
        window.SetResourceReference(Window.BackgroundProperty, "BackgroundBrush");
        window.SetValue(ActivePropertyKey, false);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Margins { public int Left, Right, Top, Bottom; }
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint hwnd, int attribute, ref int value, int size);
    [DllImport("dwmapi.dll")]
    private static extern int DwmExtendFrameIntoClientArea(nint hwnd, ref Margins margins);
}
