namespace Ledge.App.Services;

using System.Windows;
using Ledge.Core.Services;
using Ledge.Core.Models;

public sealed class ThemeManager : IDisposable
{
    private SettingsStore? _settingsStore;
    private ResourceDictionary? _lightDict;
    private ResourceDictionary? _darkDict;
    private readonly Dictionary<AppTheme, ResourceDictionary> _proDicts = new();
    private ResourceDictionary? _customDict;
    private static readonly Uri LightUri = new("pack://application:,,,/Ledge.App;component/Resources/Colors.Light.xaml", UriKind.Absolute);
    private static readonly Uri DarkUri = new("pack://application:,,,/Ledge.App;component/Resources/Colors.Dark.xaml", UriKind.Absolute);

    public void Initialize(SettingsStore settingsStore)
    {
        _settingsStore = settingsStore;
        _settingsStore.PropertyChanged += OnSettingsChanged;

        _lightDict = new ResourceDictionary { Source = LightUri };
        _darkDict = new ResourceDictionary { Source = DarkUri };
        foreach (var pro in new[] { AppTheme.Midnight, AppTheme.Paper })
            _proDicts[pro] = new ResourceDictionary { Source = new Uri($"pack://application:,,,/Ledge.App;component/Resources/Colors.{pro}.xaml", UriKind.Absolute) };

        ApplyTheme(_settingsStore.Theme);
        SystemParameters.StaticPropertyChanged += OnSystemThemeChanged;
    }

    private void OnSettingsChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(SettingsStore.Theme) or nameof(SettingsStore.IsPro) or nameof(SettingsStore.CustomThemeBackground))
        {
            ApplyTheme(_settingsStore!.Theme);
        }
    }

    private void OnSystemThemeChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == "HighContrast" || _settingsStore?.Theme == AppTheme.System)
        {
            ApplyTheme(_settingsStore?.Theme ?? AppTheme.System);
        }
    }

    private void ApplyTheme(AppTheme theme)
    {
        var app = Application.Current;
        var dicts = app.Resources.MergedDictionaries;

        dicts.Remove(_lightDict!);
        dicts.Remove(_darkDict!);
        foreach (var pro in _proDicts.Values) dicts.Remove(pro);
        if (_customDict != null) dicts.Remove(_customDict);
        _customDict = null;

        // Pro themes fall back to the system theme if Pro is no longer active.
        if (SettingsStore.IsProTheme(theme) && _settingsStore?.IsPro != true) theme = AppTheme.System;
        var effectiveTheme = theme == AppTheme.System ? GetSystemTheme() : theme;

        if (effectiveTheme == AppTheme.Custom)
        {
            _customDict = CustomPalette.Build(_settingsStore!, LightUri, DarkUri);
            dicts.Add(_customDict);
        }
        else if (_proDicts.TryGetValue(effectiveTheme, out var proDict))
        {
            dicts.Add(proDict);
        }
        else if (effectiveTheme == AppTheme.Dark)
        {
            dicts.Add(_darkDict!);
        }
        else
        {
            dicts.Add(_lightDict!);
        }
    }

    public void Dispose()
    {
        if (_settingsStore != null)
        {
            _settingsStore.PropertyChanged -= OnSettingsChanged;
        }

        SystemParameters.StaticPropertyChanged -= OnSystemThemeChanged;
    }

    private static AppTheme GetSystemTheme()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            var value = key?.GetValue("AppsUseLightTheme");
            return value is int i && i == 0 ? AppTheme.Dark : AppTheme.Light;
        }
        catch
        {
            return AppTheme.Light;
        }
    }
}