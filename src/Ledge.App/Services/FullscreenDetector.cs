namespace Ledge.App.Services;

using System.Windows.Threading;
using System.Text;
using Ledge.Native.Interop;
using Ledge.Core.Services;

public sealed class FullscreenDetector : IDisposable
{
    private readonly DispatcherTimer _timer;
    private WindowManager? _windowManager;
    private SettingsStore? _settingsStore;
    private bool? _dockSuppressed;
    private nint _lastForeground;

    public FullscreenDetector()
    {
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += CheckFullscreen;
    }

    public void Initialize(WindowManager windowManager, SettingsStore settingsStore)
    {
        _windowManager = windowManager;
        _settingsStore = settingsStore;
        _dockSuppressed = null;
        _lastForeground = 0;
        _timer.Start();
    }

    private void CheckFullscreen(object? sender, EventArgs e)
    {
        if (_windowManager == null) return;

        var foreground = User32.GetForegroundWindow();
        // Recheck the same HWND: its size, monitor, or the dock's monitor can change.
        var suppressDock = IsFullscreen(foreground);
        var foregroundChanged = foreground != _lastForeground;
        _lastForeground = foreground;
        if (_dockSuppressed == suppressDock)
        {
            if (!suppressDock && foregroundChanged) _windowManager.KeepDockAboveApplications();
            return;
        }
        _dockSuppressed = suppressDock;
        if (suppressDock)
        {
            _windowManager.HideDock();
        }
        else
        {
            _windowManager.ShowDock();
        }
    }

    private bool IsFullscreen(nint hwnd)
    {
        if (hwnd == nint.Zero) return false;
        if (IsDesktopShell(hwnd)) return false;
        // Maximized custom-titlebar windows can cover the monitor with no WS_CAPTION.
        if (User32.IsZoomed(hwnd)) return false;
        if (_settingsStore == null) return false;

        if (!User32.GetWindowRect(hwnd, out var rect)) return false;
        var dockMonitor = MonitorCatalog.Resolve(_settingsStore.DockMonitorId);
        var screen = System.Windows.Forms.Screen.AllScreens.FirstOrDefault(s => string.Equals(s.DeviceName, dockMonitor.Id, StringComparison.OrdinalIgnoreCase))
            ?? System.Windows.Forms.Screen.PrimaryScreen;
        if (screen == null) return false;
        var monitor = screen.Bounds;

        var style = User32.GetWindowLongPtr(hwnd, User32.GWL_STYLE);
        var hasCaption = (style & User32.WS_CAPTION) != 0;

        return rect.Left <= monitor.Left &&
               rect.Top <= monitor.Top &&
               rect.Right >= monitor.Right &&
               rect.Bottom >= monitor.Bottom &&
               !hasCaption;
    }

    private static bool IsDesktopShell(nint hwnd)
    {
        var className = new StringBuilder(256);
        var length = User32.GetClassName(hwnd, className, className.Capacity);
        return length > 0 && (className.ToString() is "Progman" or "WorkerW");
    }

    public void Dispose()
    {
        _timer.Stop();
        _timer.Tick -= CheckFullscreen;
        _windowManager = null;
        _settingsStore = null;
    }
}
