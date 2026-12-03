namespace Ledge.App;

using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using Ledge.App.Services;
using Ledge.Core.Services;
using Ledge.Core.Models;
using System.Diagnostics;
using System.IO;

public partial class App : Application
{
    private readonly ServiceProvider _services;
    private NoteStore? _noteStore;
    private SettingsStore? _settingsStore;
    private FilePersistence? _persistence;
    private WindowManager? _windowManager;
    private HotkeyManager? _hotkeyManager;
    private ThemeManager? _themeManager;
    private SystemTrayService? _systemTray;
    private bool _isExiting;
    private Mutex? _instanceMutex;
    private EventWaitHandle? _showLibraryEvent;
    private RegisteredWaitHandle? _showLibraryWait;
    private bool _openLibraryRequested;
    private bool _errorShown;
    private DateTime _lastSaveWarning = DateTime.MinValue;

    public App()
    {
        var collection = new ServiceCollection();
        collection.AddSingleton<HotkeyManager>();
        collection.AddSingleton<ThemeManager>();
        collection.AddSingleton<FullscreenDetector>();
        collection.AddSingleton<WindowManager>();
        collection.AddSingleton<SystemTrayService>();
        collection.AddSingleton<ProService>();
        collection.AddSingleton<ReminderService>();
        _services = collection.BuildServiceProvider();
    }

    private async void Application_Startup(object sender, StartupEventArgs e)
    {
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            LogError("Unhandled background error", args.ExceptionObject as Exception);
            TrySaveNotes();
        };
        TaskScheduler.UnobservedTaskException += (_, args) => { LogError("Unobserved task error", args.Exception); args.SetObserved(); };
        // Windows may end the process soon after sign-out/shutdown starts; write pending edits first.
        SessionEnding += (_, _) =>
        {
            TrySaveNotes();
            try { _settingsStore?.SaveAsync().GetAwaiter().GetResult(); } catch (Exception exception) { LogError("Settings save at sign-out failed", exception); }
        };
        try { await StartAsync(e); }
        catch (Exception exception)
        {
            LogError("Startup failed", exception);
            MessageBox.Show(exception is IOException or UnauthorizedAccessException
                    ? "Ledge could not open your notes because another program is using the file. Please wait a moment and start Ledge again."
                    : "Ledge could not start. Please restart your computer and try again.",
                "Ledge", MessageBoxButton.OK, MessageBoxImage.Error);
            _noteStore = null; // never save a half-loaded store over the user's notes
            Shutdown(1);
        }
    }

    private async Task StartAsync(StartupEventArgs e)
    {
        var startupClock = Stopwatch.StartNew();
        ShutdownMode = ShutdownMode.OnExplicitShutdown;

        _persistence = new FilePersistence(Settings.Default with { PortableMode = DataLocation.IsPortable(DataLocation.PortableDirectory) });
        var data = await _persistence.LoadAsync();

        _settingsStore = new SettingsStore(_persistence, data.Settings);
        var startupOption = e.Args.FirstOrDefault(a => a.StartsWith("--configure-startup="));
        if (startupOption != null)
        {
            try
            {
                _settingsStore.StartWithWindows = startupOption == "--configure-startup=true";
                await _settingsStore.SaveAsync();
                Environment.Exit(0);
            }
            catch (Exception exception)
            {
                Trace.TraceError("Startup configuration failed: {0}", exception);
                Environment.Exit(1);
            }
            return;
        }

        _instanceMutex = new Mutex(true, "Local\\Ledge", out var firstInstance);
        if (!firstInstance && e.Args.Contains("--restarted"))
        {
            // The previous instance is still finishing its exit after a data-location switch.
            try { firstInstance = _instanceMutex.WaitOne(TimeSpan.FromSeconds(15)); }
            catch (AbandonedMutexException) { firstInstance = true; }
        }
        if (!firstInstance)
        {
            if (!e.Args.Contains("--background") && EventWaitHandle.TryOpenExisting("Local\\Ledge.ShowLibrary", out var existingEvent))
            { using (existingEvent) existingEvent.Set(); }
            // A second launch must not flush its older settings over the running app.
            _settingsStore = null;
            Environment.Exit(0);
            return;
        }
        _showLibraryEvent = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\Ledge.ShowLibrary");
        _showLibraryWait = ThreadPool.RegisterWaitForSingleObject(_showLibraryEvent, (_, _) => Dispatcher.BeginInvoke(new Action(() =>
        {
            _openLibraryRequested = true;
            _windowManager?.ShowLibrary();
        })), null, Timeout.Infinite, false);
        var dataDirectory = Path.GetDirectoryName(_persistence.GetStorePath())!;
        var noteStore = new NoteStore(_persistence, new NoteHistory(dataDirectory));
        await noteStore.LoadAsync();
        noteStore.History!.Prune(noteStore.Notes.Select(n => n.Id));
        _services.GetRequiredService<ProService>().Initialize(_settingsStore, _persistence.GetStorePath());
        _noteStore = noteStore;
        _noteStore.SaveFailed += OnSaveFailed;

        _windowManager = _services.GetRequiredService<WindowManager>();
        _windowManager.Initialize(_noteStore, _settingsStore);

        _themeManager = _services.GetRequiredService<ThemeManager>();
        _themeManager.Initialize(_settingsStore);

        _hotkeyManager = _services.GetRequiredService<HotkeyManager>();
        _hotkeyManager.Initialize(_settingsStore, _windowManager);

        var fullscreenDetector = _services.GetRequiredService<FullscreenDetector>();
        fullscreenDetector.Initialize(_windowManager, _settingsStore);

        _systemTray = _services.GetRequiredService<SystemTrayService>();
        _systemTray.Initialize(_windowManager);

        // Monitor plugged/unplugged, resolution or taskbar change: keep the dock and notes on a visible screen.
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += (_, _) => Dispatcher.BeginInvoke(() => _windowManager?.OnDisplayChanged());
        SystemParameters.StaticPropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(SystemParameters.WorkArea)) Dispatcher.BeginInvoke(() => _windowManager?.OnDisplayChanged());
        };

        _settingsStore.ApplyStartupSettings();
        _windowManager.ShowDock();
        if (!e.Args.Contains("--background") || _openLibraryRequested) _windowManager.ShowLibrary();
        if (!_settingsStore.WelcomeShown)
        {
            // First start only: someone who already has notes (an upgrade or a restored folder) gets no welcome.
            if (_noteStore.Notes.Count == 0 && _persistence.LoadWarning == null) _windowManager.ShowNoteWindow(WelcomeNotes.AddTo(_noteStore));
            _settingsStore.MarkWelcomeShown();
        }
        _services.GetRequiredService<ReminderService>().Initialize(_noteStore, _windowManager);
        Trace.WriteLine($"Ledge startup ready in {startupClock.ElapsedMilliseconds} ms");
        if (_persistence.LoadWarning is { } warning)
            MessageBox.Show(warning, "Ledge", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    /// <summary>Copies all notes to the other data folder, then restarts Ledge there. Returns false if nothing changed.</summary>
    public bool SwitchDataLocation(bool portable)
    {
        if (_noteStore is null || _settingsStore is null || _persistence is null || _settingsStore.PortableMode == portable) return false;
        var source = Path.GetDirectoryName(_persistence.GetStorePath())!;
        var target = portable ? DataLocation.PortableDirectory : DataLocation.DefaultDirectory;
        var question = portable
            ? $"Ledge will copy your notes, pictures and attachments into the Ledge program folder:\n\n{target}\n\nYou can then copy that whole folder (for example to a USB stick) and your notes go with it. Ledge will restart. Continue?"
            : $"Ledge will copy your notes, pictures and attachments back to your Windows user folder:\n\n{target}\n\nLedge will restart. Continue?";
        if (MessageBox.Show(question, "Ledge — Portable mode", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return false;
        if (!DataLocation.CanWrite(target))
        {
            MessageBox.Show($"Ledge cannot save files in:\n\n{target}\n\nNothing was changed. Move the Ledge folder somewhere you can save files, such as your Documents folder or a USB stick, and try again.",
                "Ledge — Portable mode", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
        try
        {
            _noteStore.ForceSave();
            DataLocation.CopyData(source, target);
            var switched = _settingsStore.Settings with { PortableMode = portable };
            // The target's settings.json marks a portable folder; the source copy is updated by the store below.
            new FilePersistence(switched, target).SaveSettingsAsync(switched).GetAwaiter().GetResult();
            _settingsStore.PortableMode = portable;
            _settingsStore.SaveAsync().GetAwaiter().GetResult();
        }
        catch (Exception exception)
        {
            LogError("Data location switch failed", exception);
            MessageBox.Show("Ledge could not copy your notes, so nothing was changed. Your notes are still in their usual place.",
                "Ledge — Portable mode", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
        Process.Start(new ProcessStartInfo(Environment.ProcessPath!, "--restarted") { UseShellExecute = false });
        Shutdown();
        return true;
    }

    /// <summary>Replaces the notes with a backup copy and restarts. The current notes are kept as a backup first.</summary>
    public bool RestoreBackup(string backupPath)
    {
        if (_noteStore is null || _persistence is null) return false;
        if (!NoteBackups.IsValid(backupPath))
        {
            MessageBox.Show("That file is not a Ledge notes backup, so nothing was changed.", "Ledge — Restore", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
        var question = $"Replace all your current notes with the backup from {File.GetLastWriteTime(backupPath):dddd d MMMM yyyy}?\n\nYour current notes are saved as a backup first, so you can switch back. Ledge will restart.";
        if (MessageBox.Show(question, "Ledge — Restore", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return false;
        var storePath = _persistence.GetStorePath();
        try
        {
            _noteStore.ForceSave();
            var folder = NoteBackups.FolderFor(storePath);
            Directory.CreateDirectory(folder);
            File.Copy(storePath, Path.Combine(folder, $"before-restore-{DateTime.Now:yyyyMMdd-HHmmss}.json"), false);
            // Stop saving before the swap, or the exit save would write the old notes over the restored ones.
            _noteStore.Dispose();
            _noteStore = null;
            File.Copy(backupPath, storePath + ".tmp", true);
            File.Move(storePath + ".tmp", storePath, true);
        }
        catch (Exception exception)
        {
            LogError("Backup restore failed", exception);
            MessageBox.Show("Ledge could not restore that backup. Your notes were not changed. Please restart Ledge.", "Ledge — Restore", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
        Process.Start(new ProcessStartInfo(Environment.ProcessPath!, "--restarted") { UseShellExecute = false });
        Shutdown();
        return true;
    }

    private void OnDispatcherUnhandledException(object sender, System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e)
    {
        LogError("Unhandled UI error", e.Exception);
        TrySaveNotes();
        // Keep running: notes are saved and the failed action is the only thing lost.
        e.Handled = true;
        if (_errorShown) return;
        _errorShown = true;
        MessageBox.Show("Something went wrong, but your notes are safe. If this keeps happening, please restart Ledge.",
            "Ledge", MessageBoxButton.OK, MessageBoxImage.Warning);
        _errorShown = false;
    }

    private void OnSaveFailed(Exception exception)
    {
        LogError("Automatic save failed", exception);
        Dispatcher.BeginInvoke(() =>
        {
            if (DateTime.UtcNow - _lastSaveWarning < TimeSpan.FromMinutes(5)) return;
            _lastSaveWarning = DateTime.UtcNow;
            MessageBox.Show("Ledge could not save your notes just now. It will keep trying. Check that your disk is not full.",
                "Ledge", MessageBoxButton.OK, MessageBoxImage.Warning);
        });
    }

    private void TrySaveNotes()
    {
        try { _noteStore?.ForceSave(); } catch (Exception exception) { LogError("Emergency save failed", exception); }
    }

    private void LogError(string context, Exception? exception)
    {
        try
        {
            var folder = _persistence is null ? Path.GetTempPath() : Path.GetDirectoryName(_persistence.GetStorePath())!;
            File.AppendAllText(Path.Combine(folder, "error.log"), $"{DateTime.Now:u} {context}: {exception}{Environment.NewLine}");
        }
        catch { }
    }

    private void Application_Exit(object sender, ExitEventArgs e)
    {
        if (_isExiting) return;
        _isExiting = true;

        try
        {
            _noteStore?.ForceSave();
            _settingsStore?.SaveAsync().GetAwaiter().GetResult();
        }
        catch (Exception exception)
        {
            MessageBox.Show($"Your latest changes could not be saved.\n\n{exception.Message}",
                "Ledge — Save failed", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            _showLibraryWait?.Unregister(null);
            _showLibraryEvent?.Dispose();
            try { _instanceMutex?.ReleaseMutex(); } catch (ApplicationException) { }
            _instanceMutex?.Dispose();
            _noteStore?.Dispose();
            _services.Dispose();
        }
    }

    public static T GetService<T>() where T : notnull
        => ((App)Current)._services.GetRequiredService<T>();
}
