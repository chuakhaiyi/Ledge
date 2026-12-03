namespace Ledge.App.Services;

using System.Windows.Threading;
using Ledge.Core.Services;

/// <summary>Pops up notes whose reminder time has come, including ones missed while Ledge was closed.</summary>
public sealed class ReminderService : IDisposable
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(15) };
    private NoteStore? _notes;
    private WindowManager? _windows;

    public void Initialize(NoteStore notes, WindowManager windows)
    {
        _notes = notes;
        _windows = windows;
        _timer.Tick += (_, _) => CheckNow();
        _timer.Start();
        CheckNow();
    }

    public void CheckNow()
    {
        if (_notes == null || _windows == null) return;
        // At most a few at once: a PC that was off for a week must not bury the screen in notes.
        foreach (var note in _notes.DueReminders(DateTime.UtcNow).Take(5)) _windows.ShowReminder(note);
    }

    public void Dispose() => _timer.Stop();
}
