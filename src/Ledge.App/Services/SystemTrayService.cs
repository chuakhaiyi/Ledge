namespace Ledge.App.Services;

using System.Drawing;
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
    private bool _disposed;

    public SystemTrayService()
    {
        using var stream = Application.GetResourceStream(new Uri("pack://application:,,,/Ledge.App;component/assets/icon.ico"))!.Stream;
        _icon = new Icon(stream);
        _notifyIcon = new TaskbarIcon { ToolTipText = "Ledge — Sticky Notes", Icon = _icon };
        _notifyIcon.PreviewTrayToolTipOpen += (_, e) =>
        {
            e.Handled = true;
            ShowContextMenu();
        };
        _notifyIcon.TrayMouseDoubleClick += (_, _) => DeferTrayAction(() => _windowManager?.ShowLibrary());
        _notifyIcon.TrayRightMouseUp += (_, _) => ShowContextMenu();
    }

    public void Initialize(WindowManager windowManager) => _windowManager = windowManager;

    private void ShowContextMenu()
    {
        if (_windowManager == null) return;
        if (_contextMenu?.IsOpen == true) return;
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
        HwndSource? menuSource = null;
        nint OnMenuMessage(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
        {
            // A tray popup has no active owner to dismiss it when another application gains focus.
            if ((message == 0x0006 && (wParam.ToInt64() & 0xffff) == 0) ||
                (message == 0x001C && wParam == 0))
                menu.IsOpen = false;
            return 0;
        }
        menu.Opened += (_, _) =>
        {
            menuSource = PresentationSource.FromVisual(menu) as HwndSource;
            if (menuSource == null) return;
            menuSource.AddHook(OnMenuMessage);
            User32.SetForegroundWindow(menuSource.Handle);
            menu.Focus();
            Keyboard.Focus(menu);
        };
        menu.Closed += (_, _) =>
        {
            menuSource?.RemoveHook(OnMenuMessage);
            menuSource = null;
            if (ReferenceEquals(_contextMenu, menu)) _contextMenu = null;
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
        _notifyIcon.Dispose();
        _icon.Dispose();
    }
}
