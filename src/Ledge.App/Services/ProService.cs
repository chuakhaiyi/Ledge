namespace Ledge.App.Services;

using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Threading;
using Ledge.Core.Services;

/// <summary>Ledge Pro: licence activation, periodic licence checks and the automatic daily backups.</summary>
public sealed class ProService : IDisposable
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };
    private static readonly TimeSpan RecheckAfter = TimeSpan.FromDays(7);
    private SettingsStore? _settings;
    private string _storePath = "";
    private readonly DispatcherTimer _backupTimer = new() { Interval = TimeSpan.FromHours(1) };

    public bool IsPro => _settings?.IsPro == true;
    public SettingsStore Settings => _settings ?? throw new InvalidOperationException("ProService is not initialized.");

    public void Initialize(SettingsStore settings, string storePath)
    {
        _settings = settings;
        _storePath = storePath;
        settings.MarkProVersionSeen();
        _backupTimer.Tick += (_, _) => BackupNow();
        _backupTimer.Start();
        BackupNow();
        _ = RevalidateIfDueAsync();
    }

    public async Task<LicenseResult> ActivateAsync(string key)
    {
        var result = await new ProLicense(Http).ActivateAsync(key, Environment.MachineName);
        if (result.Ok)
        {
            Settings.SetLicense(ProLicense.NormalizeKey(key), result.InstanceId);
            BackupNow();
        }
        return result;
    }

    /// <summary>Frees this PC's activation. Pro is removed locally unless the server could not be reached.</summary>
    public async Task<LicenseResult> DeactivateAsync()
    {
        if (Settings.LicenseKey is not { } key || Settings.LicenseInstanceId is not { } instance)
            return new(true, null, "Ledge Pro is not active on this PC.", true);
        var result = await new ProLicense(Http).DeactivateAsync(key, instance);
        if (result.Definitive) Settings.SetLicense(null, null);
        return result;
    }

    public void BackupNow()
    {
        if (!IsPro) return;
        try { NoteBackups.CreateDaily(_storePath, DateTime.Today); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Trace.TraceWarning("Daily backup failed: {0}", e.Message); }
    }

    // A refunded or moved licence turns Pro off; being offline never does.
    private async Task RevalidateIfDueAsync()
    {
        if (!IsPro || Settings.LicenseKey is null || Settings.LicenseInstanceId is null || Settings.LicenseCheckedAt is { } checkedAt && DateTime.UtcNow - checkedAt < RecheckAfter) return;
        var result = await new ProLicense(Http).ValidateAsync(Settings.LicenseKey!, Settings.LicenseInstanceId!);
        if (!result.Definitive) return;
        if (result.Ok) { Settings.MarkLicenseChecked(); return; }
        Settings.SetLicense(null, null);
        MessageBox.Show("Ledge Pro is no longer active on this PC (" + result.Message.TrimEnd('.') + ").\n\nYour notes are safe, and locked notes still open with their passwords. Pro features such as new reminders, tags and backups are turned off.",
            "Ledge Pro", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    public void Dispose() => _backupTimer.Stop();
}
