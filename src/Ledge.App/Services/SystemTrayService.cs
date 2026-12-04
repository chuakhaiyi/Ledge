namespace Ledge.App.Services;

using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Hardcodet.Wpf.TaskbarNotification;
using Ledge.Native.Interop;

public sealed class SystemTrayService : IDisposable
{
    private readonly TaskbarIcon _notifyIcon;
    private readonly Icon _icon;
    private WindowManager? _windowManager;
    private ContextMenu? _contextMenu;
    private readonly User32.HookProc _mouseHookCallback;
    private nint _mouseHook;
    private nint _menuHandle;
    private bool _disposed;

    public SystemTrayService()
    {
        _mouseHookCallback = OnGlobalMouse;
        using var stream = Application.GetResourceStream(new Uri("pack://application:,,,/Ledge.App;component/assets/icon.ico"))!.Stream;
        _icon = new Icon(stream);
        _notifyIcon = new TaskbarIcon { ToolTipText = "Ledge — Sticky Notes", Icon = _icon };
        _notifyIcon.PreviewTrayToolTipOpen += (_, e) =>
        {
            e.Handled = true;
        };
        _notifyIcon.TrayMouseDoubleClick += (_, _) => DeferTrayAction(() => _windowManager?.ShowLibrary());
        _notifyIcon.TrayRightMouseUp += (_, _) => ShowContextMenu();
    }

    public void Initialize(WindowManager windowManager) => _windowManager = windowManager;

    private void ShowContextMenu()
    {
        if (_windowManager == null) return;
        if (_contextMenu?.IsOpen == true) return;
        ReleaseMouseHook();
        // Assigning TaskbarIcon.ContextMenu makes its native callback reposition
        // the popup again at the hidden tray window. Own the WPF popup instead.
        var menu = new ContextMenu { Placement = PlacementMode.MousePoint, StaysOpen = false };
        _contextMenu = menu;
        void Add(string title, Action action)
        {
            var item = new MenuItem { Header = title };
            item.Click += (_, _) => { menu.IsOpen = false; DeferTrayAction(action); };
            menu.Items.Add(item);
        }
        Add("New Note", _windowManager.CreateNewNote);
        Add("All Notes", _windowManager.ShowLibrary);
        Add("Archived", _windowManager.ShowArchive);
        Add(_windowManager.IsDockHidden ? "Unhide notes" : "Hide notes", _windowManager.ToggleNotesVisibility);
        menu.Items.Add(new Separator());
        Add("Settings", _windowManager.ShowSettings);
        menu.Items.Add(new Separator());
        Add("Exit Ledge", () => Application.Current.Shutdown());
        var foregroundAtOpen = User32.GetForegroundWindow();
        var focusWatch = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        focusWatch.Tick += (_, _) =>
        {
            User32.GetCursorPos(out var cursor);
            foregroundAtOpen = CheckForegroundChange(menu, foregroundAtOpen, User32.GetForegroundWindow(), cursor);
        };
        // Opened can run before the popup has an HWND; Loaded guarantees its visual is attached.
        menu.Loaded += (_, _) =>
        {
            if (!ReferenceEquals(_contextMenu, menu) || !menu.IsOpen) return;
            var menuSource = PresentationSource.FromVisual(menu) as HwndSource;
            if (menuSource == null) return;
            _menuHandle = menuSource.Handle;
            // Shell/desktop clicks can bypass WPF capture without changing foreground focus.
            _mouseHook = User32.SetWindowsHookEx(14 /* WH_MOUSE_LL */, _mouseHookCallback, User32.GetModuleHandle(null), 0);
            if (_mouseHook == 0)
                System.Diagnostics.Trace.TraceError("Tray outside-click hook failed: {0}", Marshal.GetLastWin32Error());
            focusWatch.Start();
            menu.Focus();
            Keyboard.Focus(menu);
        };
        menu.Closed += (_, _) =>
        {
            focusWatch.Stop();
            if (ReferenceEquals(_contextMenu, menu))
            {
                ReleaseMouseHook();
                _contextMenu = null;
            }
        };
        menu.AddHandler(Mouse.PreviewMouseDownOutsideCapturedElementEvent,
            new MouseButtonEventHandler((_, _) => menu.IsOpen = false));
        menu.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            menu.IsOpen = false;
            e.Handled = true;
        };
        menu.IsOpen = true;
    }

    private nint OnGlobalMouse(int code, nint wParam, nint lParam)
    {
        if (code >= 0 && (wParam == User32.WM_LBUTTONDOWN || wParam == User32.WM_RBUTTONDOWN ||
            wParam == 0x0207 /* middle down */ || wParam == 0x020B /* X button down */))
        {
            try
            {
                // MSLLHOOKSTRUCT starts with a POINT in physical screen pixels, as does GetWindowRect.
                DismissOnOutsideClick(Marshal.PtrToStructure<User32.POINT>(lParam));
            }
            catch (Exception exception) { System.Diagnostics.Trace.TraceError("Tray dismissal failed: {0}", exception); }
        }
        return User32.CallNextHookEx(0, code, wParam, lParam);
    }

    private void DismissOnOutsideClick(User32.POINT point)
    {
        var menu = _contextMenu;
        if (menu?.IsOpen == true && _menuHandle != 0 && !IsInsideMenu(point))
            menu.Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() => menu.IsOpen = false));
    }

    private bool IsInsideMenu(User32.POINT point)
        => User32.GetWindowRect(_menuHandle, out var bounds) &&
           point.X >= bounds.Left && point.X < bounds.Right && point.Y >= bounds.Top && point.Y < bounds.Bottom;

    /// <summary>Closes the menu when another app takes the foreground; returns the foreground window to compare against next.</summary>
    private nint CheckForegroundChange(ContextMenu menu, nint baseline, nint foreground, User32.POINT cursor)
    {
        if (!menu.IsOpen || foreground == baseline || foreground == _menuHandle) return baseline;
        // Opened from the hidden-icons flyout, pressing a menu item makes Windows close that flyout and move the
        // foreground. Closing here (between mouse down and up) swallowed every click, so a change caused by
        // pressing on the menu itself becomes the new baseline instead.
        if (IsInsideMenu(cursor)) return foreground;
        menu.IsOpen = false;
        return baseline;
    }

    private void ReleaseMouseHook()
    {
        if (_mouseHook != 0) User32.UnhookWindowsHookEx(_mouseHook);
        _mouseHook = 0;
        _menuHandle = 0;
    }

    private static void DeferTrayAction(Action action)
    {
        Application.Current.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
        {
            try { action(); }
            catch (Exception exception)
            {
                MessageBox.Show($"The requested action could not be completed.\n\n{exception.Message}", "Ledge", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }));
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_contextMenu != null) _contextMenu.IsOpen = false;
        ReleaseMouseHook();
        _notifyIcon.Dispose();
        _icon.Dispose();
    }
}
