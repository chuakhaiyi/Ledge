namespace Ledge.App.Controls;

using System.Windows;
using System.Windows.Controls;
using Ledge.Core.Services;
using Ledge.Core.Models;
using Ledge.App.Services;

public partial class SettingsPanel : UserControl
{
    private readonly SettingsStore _settingsStore;
    private bool _loadingMonitors;

    public SettingsPanel(SettingsStore settingsStore)
    {
        _settingsStore = settingsStore;
        InitializeComponent();
        NoteFontComboBox.ItemsSource = System.Windows.Media.Fonts.SystemFontFamilies.Select(f => f.Source)
            .Append(Settings.Default.NoteFontFamily).Append(_settingsStore.NoteFontFamily)
            .Distinct().OrderBy(name => name).ToArray();
        DataContext = _settingsStore;
        Loaded += (_, _) => _settingsStore.PropertyChanged += OnSettingsChanged;
        Unloaded += (_, _) => _settingsStore.PropertyChanged -= OnSettingsChanged;
    }

    private void OnSettingsChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SettingsStore.IsPro)) Dispatcher.BeginInvoke(RefreshPro);
        if (e.PropertyName == nameof(SettingsStore.Theme)) Dispatcher.BeginInvoke(RefreshThemeButton);
    }

    private void RefreshThemeButton()
        => CustomiseThemeButton.Visibility = _settingsStore.Theme == AppTheme.Custom ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>Opens the theme designer and saves the result. False when the person cancelled.</summary>
    private bool DesignCustomTheme()
    {
        var result = Dialogs.CustomTheme(Window.GetWindow(this), _settingsStore.CustomThemeBackground, _settingsStore.CustomThemeAccent, _settingsStore.CustomThemeTexture);
        if (result is not { } theme) return false;
        _settingsStore.SetCustomTheme(theme.Background, theme.Accent, theme.Texture);
        return true;
    }

    private void CustomiseTheme_Click(object sender, RoutedEventArgs e)
    {
        if (Dialogs.RequirePro(Window.GetWindow(this), ProFeature.Looks)) DesignCustomTheme();
    }

    private void RefreshPro()
    {
        var pro = _settingsStore.IsPro;
        ProStatusText.Text = pro ? "Ledge Pro is active on this PC. Thank you for your support!" : "You are using Ledge Free. One upgrade unlocks all of these:";
        ProFeaturesHost.Content = ProFeatures.Grid(owned: pro);
        RefreshThemeButton();
        ProBuyButtons.Visibility = pro ? Visibility.Collapsed : Visibility.Visible;
        // Only a licence key can be removed; the Pro-unlocked build has none.
        DeactivateButton.Visibility = pro && _settingsStore.LicenseKey != null ? Visibility.Visible : Visibility.Collapsed;
        var backups = NoteBackups.List(_settingsStore.DataPath);
        BackupStatusText.Text = (pro ? "Ledge copies your notes once a day and keeps the last 30 days." : "Automatic daily backups are part of Ledge Pro.")
            + (backups.Count > 0 ? $" Latest backup: {System.IO.File.GetLastWriteTime(backups[0]):dddd d MMMM yyyy}." : "");
    }

    private void ThemeComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ThemeComboBox.SelectedItem is not AppTheme theme || theme == _settingsStore.Theme) return;
        if (SettingsStore.IsProTheme(theme) && !Dialogs.RequirePro(Window.GetWindow(this), ProFeature.Looks))
        {
            ThemeComboBox.SelectedItem = _settingsStore.Theme;
            return;
        }
        // Choosing Custom opens the designer straight away; cancelling keeps the current theme.
        if (theme == AppTheme.Custom && !DesignCustomTheme())
        {
            ThemeComboBox.SelectedItem = _settingsStore.Theme;
            return;
        }
        _settingsStore.Theme = theme;
    }

    private void BuyPro_Click(object sender, RoutedEventArgs e) => Dialogs.OpenCheckout();
    private void EnterKey_Click(object sender, RoutedEventArgs e) => Dialogs.EnterLicenseKey(Window.GetWindow(this));

    private async void Deactivate_Click(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show("Remove Ledge Pro from this PC so you can use your licence key on another PC?\n\nYour notes are not changed, and locked notes still open with their passwords.",
                "Ledge Pro", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
        DeactivateButton.IsEnabled = false;
        try
        {
            var result = await App.GetService<ProService>().DeactivateAsync();
            MessageBox.Show(result.Message, "Ledge Pro", MessageBoxButton.OK, result.Definitive ? MessageBoxImage.Information : MessageBoxImage.Warning);
        }
        finally { DeactivateButton.IsEnabled = true; }
    }

    private void RestoreBackup_Click(object sender, RoutedEventArgs e)
    {
        var folder = NoteBackups.FolderFor(_settingsStore.DataPath);
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Choose a Ledge backup", Filter = "Ledge backups (*.json)|*.json",
            InitialDirectory = System.IO.Directory.Exists(folder) ? folder : System.IO.Path.GetDirectoryName(_settingsStore.DataPath)
        };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true && Application.Current is App app) app.RestoreBackup(dialog.FileName);
    }

    private void OpenBackups_Click(object sender, RoutedEventArgs e)
    {
        var folder = NoteBackups.FolderFor(_settingsStore.DataPath);
        System.IO.Directory.CreateDirectory(folder);
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo { FileName = folder, UseShellExecute = true });
    }

    private void Panel_Loaded(object sender, RoutedEventArgs e)
    {
        DataPathText.Text = _settingsStore.DataPath;
        RefreshPro();
        _loadingMonitors = true;
        var monitors = MonitorCatalog.GetAvailable();
        MonitorComboBox.ItemsSource = monitors;
        MonitorComboBox.SelectedItem = monitors.FirstOrDefault(m => string.Equals(m.Id, _settingsStore.DockMonitorId, StringComparison.OrdinalIgnoreCase))
            ?? monitors.FirstOrDefault(m => m.IsPrimary);
        _loadingMonitors = false;
    }

    private void MonitorComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_loadingMonitors && MonitorComboBox.SelectedItem is DockMonitor monitor)
            _settingsStore.DockMonitorId = monitor.Id;
    }

    private void OpenDataFolder_Click(object sender, RoutedEventArgs e)
    {
        var folder = System.IO.Path.GetDirectoryName(_settingsStore.DataPath);
        if (!string.IsNullOrEmpty(folder) && System.IO.Directory.Exists(folder))
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = folder,
                UseShellExecute = true
            });
        }
    }

    private void PortableMode_Click(object sender, RoutedEventArgs e)
    {
        // Switching moves where notes live, so it goes through a confirmed copy-and-restart, never a plain toggle.
        var wanted = PortableModeCheckBox.IsChecked == true;
        var allowed = !wanted || _settingsStore.CanUsePortableMode || Dialogs.RequirePro(Window.GetWindow(this), ProFeature.Portable);
        if (!allowed || Application.Current is not App app || !app.SwitchDataLocation(wanted))
            PortableModeCheckBox.SetBinding(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty,
                new System.Windows.Data.Binding(nameof(SettingsStore.PortableMode)) { Mode = System.Windows.Data.BindingMode.OneWay });
    }

    private void ResetSettings_Click(object sender, RoutedEventArgs e)
    {
        var result = MessageBox.Show(
            "Reset all settings to defaults? This cannot be undone.",
            "Confirm Reset",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        if (result == MessageBoxResult.Yes)
        {
            _settingsStore.DockEdge = DockEdge.Right;
            _settingsStore.DockMonitorId = null;
            _settingsStore.Theme = AppTheme.System;
            _settingsStore.NoteFontFamily = Settings.Default.NoteFontFamily;
            _settingsStore.NoteFontSize = Settings.Default.NoteFontSize;
            _settingsStore.ShowDockOnHover = true;
            _settingsStore.StartWithWindows = false;
            _settingsStore.NewNoteHotkey = new HotkeyBinding(1 | 2, (int)VirtualKey.N);
            _settingsStore.LibraryHotkey = new HotkeyBinding(1 | 2, (int)VirtualKey.A);
            _settingsStore.ArchiveHotkey = new HotkeyBinding(1 | 2, (int)VirtualKey.L);
            _settingsStore.FocusDockHotkey = new HotkeyBinding(1 | 2, (int)VirtualKey.D);
        }
    }

}
