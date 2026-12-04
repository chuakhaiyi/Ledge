namespace Ledge.Core.Services;

using System.ComponentModel;
using System.Runtime.CompilerServices;
using Microsoft.Win32;
using Ledge.Core.Models;

public sealed class SettingsStore : INotifyPropertyChanged
{
    private readonly FilePersistence _persistence;
    private Settings _settings;
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string AppRunValueName = "Ledge";

    public event PropertyChangedEventHandler? PropertyChanged;

    public Settings Settings => _settings;
    public string DataPath => _persistence.GetStorePath();
    public string NoteFontFamily { get => string.IsNullOrWhiteSpace(_settings.NoteFontFamily) ? Settings.Default.NoteFontFamily : _settings.NoteFontFamily; set => Set(string.IsNullOrWhiteSpace(value) ? Settings.Default.NoteFontFamily : value); }
    public double NoteFontSize { get => double.IsFinite(_settings.NoteFontSize) ? Math.Clamp(_settings.NoteFontSize, 10, 32) : 15; set => Set(double.IsFinite(value) ? Math.Clamp(value, 10, 32) : 15); }

    public DockEdge DockEdge
    {
        get => _settings.DockEdge;
        set => Set(value);
    }

    public string? DockMonitorId
    {
        get => _settings.DockMonitorId;
        set => Set(value);
    }

    public AppTheme Theme
    {
        get => _settings.Theme;
        set => Set(value);
    }

    public bool StartWithWindows
    {
        get => _settings.StartWithWindows;
        set
        {
            if (_settings.StartWithWindows != value)
            {
                Set(value);
                ApplyStartWithWindows(value);
            }
        }
    }

    public bool PortableMode
    {
        get => _settings.PortableMode;
        set { Set(value); OnPropertyChanged(nameof(CanUsePortableMode)); }
    }

    public bool ShowDockOnHover
    {
        get => _settings.ShowDockOnHover;
        set => Set(value);
    }

#if LEDGE_PRO_UNLOCKED
    public bool IsPro => true; // Pro-unlocked build: no licence key needed.
#else
    public bool IsPro => !string.IsNullOrWhiteSpace(_settings.LicenseKey) && !string.IsNullOrWhiteSpace(_settings.LicenseInstanceId);
#endif
    public string? LicenseKey => _settings.LicenseKey;
    public string? LicenseInstanceId => _settings.LicenseInstanceId;
    public DateTime? LicenseCheckedAt => _settings.LicenseCheckedAt;
    /// <summary>Turning portable mode off is always allowed; turning it on needs Pro unless it was in use before Pro existed.</summary>
    public bool CanUsePortableMode => IsPro || _settings.PortableGrandfathered || _settings.PortableMode;
    public static bool IsProTheme(AppTheme theme) => theme is AppTheme.Midnight or AppTheme.Paper or AppTheme.Custom;

    public string CustomThemeBackground => _settings.CustomThemeBackground;
    public string CustomThemeAccent => _settings.CustomThemeAccent;
    public ThemeTexture CustomThemeTexture => _settings.CustomThemeTexture;

    /// <summary>Saves the custom theme's colours together, so the theme is rebuilt once rather than three times.</summary>
    public void SetCustomTheme(string background, string accent, ThemeTexture texture)
    {
        if (!NoteColorExtensions.IsHex(background) || !NoteColorExtensions.IsHex(accent)) throw new ArgumentException("Colours must be #RRGGBB.");
        _settings = _settings with { CustomThemeBackground = background, CustomThemeAccent = accent, CustomThemeTexture = texture };
        OnPropertyChanged(nameof(CustomThemeBackground));
        _ = SaveAsync();
    }

    /// <summary>Stores an activated licence, or removes it when <paramref name="key"/> is null.</summary>
    public void SetLicense(string? key, string? instanceId)
    {
        _settings = _settings with { LicenseKey = key, LicenseInstanceId = key == null ? null : instanceId, LicenseCheckedAt = key == null ? null : DateTime.UtcNow };
        OnPropertyChanged(nameof(IsPro));
        OnPropertyChanged(nameof(CanUsePortableMode));
        _ = SaveAsync();
    }

    public void MarkLicenseChecked()
    {
        _settings = _settings with { LicenseCheckedAt = DateTime.UtcNow };
        _ = SaveAsync();
    }

    /// <summary>First start of the version that introduced Pro: anyone already using portable mode keeps it for free.</summary>
    public bool WelcomeShown => _settings.WelcomeShown;

    public void MarkWelcomeShown()
    {
        if (_settings.WelcomeShown) return;
        _settings = _settings with { WelcomeShown = true };
        _ = SaveAsync();
    }

    public void MarkProVersionSeen()
    {
        if (_settings.ProVersionSeen) return;
        _settings = _settings with { ProVersionSeen = true, PortableGrandfathered = _settings.PortableGrandfathered || _settings.PortableMode };
        _ = SaveAsync();
    }

    public HotkeyBinding NewNoteHotkey
    {
        get => _settings.NewNoteHotkey;
        set => Set(value);
    }

    public HotkeyBinding LibraryHotkey
    {
        get => _settings.LibraryHotkey;
        set => Set(value);
    }

    public HotkeyBinding ArchiveHotkey
    {
        get => _settings.ArchiveHotkey;
        set => Set(value);
    }

    public HotkeyBinding FocusDockHotkey
    {
        get => _settings.FocusDockHotkey;
        set => Set(value);
    }

    public SettingsStore(FilePersistence persistence, Settings initial)
    {
        _persistence = persistence;
        _settings = initial;
    }

    public void ApplyStartupSettings()
    {
        ApplyStartWithWindows(_settings.StartWithWindows);
    }

    private void ApplyStartWithWindows(bool enable)
    {
        try
        {
            using var key = enable
                ? Registry.CurrentUser.CreateSubKey(RunKeyPath, true)
                : Registry.CurrentUser.OpenSubKey(RunKeyPath, true);
            if (key == null) return;

            if (enable)
            {
                var exePath = Environment.ProcessPath ?? Environment.GetCommandLineArgs()[0];
                key.SetValue(AppRunValueName, $"\"{exePath}\" --background");
            }
            else
            {
                key.DeleteValue(AppRunValueName, false);
            }
        }
        catch
        {
            // Ignore registry errors
        }
    }

    public Task SaveAsync() => _persistence.SaveSettingsAsync(_settings);

    private void Set<T>(T value, [CallerMemberName] string propName = "")
    {
        var prop = typeof(Settings).GetProperty(propName);
        if (prop != null && !Equals(prop.GetValue(_settings), value))
        {
            var newSettings = _settings with { };
            prop.SetValue(newSettings, value);
            _settings = newSettings;
            OnPropertyChanged(propName);
            _ = SaveAsync();
        }
    }

    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
