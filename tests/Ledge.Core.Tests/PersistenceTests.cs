namespace Ledge.Core.Tests;

using Ledge.Core.Models;
using Ledge.Core.Services;
using Xunit;

public class PersistenceTests
{
    [Fact]
    public async Task UndoDeadlineExpiresAndRepeatedDeletionRestartsIt()
    {
        var directory = Path.Combine(Path.GetTempPath(), "Ledge-undo-test-" + Guid.NewGuid());
        try
        {
            using var store = new NoteStore(new FilePersistence(Settings.Default, directory));
            var first = store.Add("First");
            var second = store.Add("Second");
            store.Delete(first);
            await Task.Delay(100);
            var remaining = store.UndoRemaining;
            store.Delete(second);
            Assert.True(store.UndoRemaining > remaining);
            Assert.True(store.UndoDelete());
            Assert.Equal("Second", Assert.Single(store.Notes).Text);
            Assert.Equal(TimeSpan.Zero, store.UndoRemaining);
            store.Delete(second);
            await Task.Delay(store.UndoRemaining + TimeSpan.FromMilliseconds(30));
            Assert.False(store.UndoDelete());
            Assert.Equal(TimeSpan.Zero, store.UndoRemaining);
            Assert.Empty(store.Notes);
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [Fact]
    public async Task SettingsChangesPersistAndConcurrentWritesKeepAValidStore()
    {
        var directory = Path.Combine(Path.GetTempPath(), "Ledge-test-" + Guid.NewGuid());
        try
        {
            var persistence = new FilePersistence(Settings.Default, directory);
            var settings = new SettingsStore(persistence, Settings.Default);
            var changed = new List<string?>();
            settings.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
            settings.DockEdge = DockEdge.Left;
            settings.Theme = AppTheme.Dark;
            settings.ShowDockOnHover = false;
            settings.NewNoteHotkey = HotkeyBinding.Empty;
            await settings.SaveAsync();
            var loaded = await persistence.LoadAsync();
            Assert.Equal(settings.Settings, loaded.Settings);
            Assert.Contains(nameof(SettingsStore.DockEdge), changed);

            await Task.WhenAll(Enumerable.Range(0, 20).Select(i => persistence.SaveAsync([Note.Create($"Note {i}")])));
            using var notes = new NoteStore(persistence);
            var note = notes.Add("Before");
            notes.SetText(note, "Latest text");
            notes.Delete(note); // The caller can hold an earlier version of a record.
            Assert.Empty(notes.Notes);
            Assert.True(notes.UndoDelete());
            notes.ForceSave();
            loaded = await persistence.LoadAsync();
            Assert.Equal("Latest text", Assert.Single(loaded.Notes).Text);
            await File.WriteAllTextAsync(persistence.GetStorePath(), "broken JSON");
            Assert.NotEmpty((await persistence.LoadAsync()).Notes);
        }
        finally { Directory.Delete(directory, true); }
    }

    [Fact]
    public async Task LoadAssignsNewIdsToDuplicateNotesWithoutDroppingThem()
    {
        var directory = Path.Combine(Path.GetTempPath(), "Ledge-duplicate-test-" + Guid.NewGuid());
        Directory.CreateDirectory(directory);
        try
        {
            var duplicateId = "same-note-id";
            var json = $$"""
            {
              "version": 1,
              "notes": [
                { "id": "{{duplicateId}}", "text": "First" },
                { "id": "{{duplicateId}}", "text": "Second" }
              ],
              "settings": {}
            }
            """;
            await File.WriteAllTextAsync(Path.Combine(directory, "store.json"), json);

            var persistence = new FilePersistence(Settings.Default, directory);
            var loaded = await persistence.LoadAsync();

            Assert.Equal(2, loaded.Notes.Count);
            Assert.Equal(2, loaded.Notes.Select(note => note.Id).Distinct().Count());
            Assert.Equal(["First", "Second"], loaded.Notes.Select(note => note.Text));
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }
    }

    [Fact]
    public async Task LoadFillsMissingLegacyPositionDimensions()
    {
        var directory = Path.Combine(Path.GetTempPath(), "Ledge-position-test-" + Guid.NewGuid());
        Directory.CreateDirectory(directory);
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory, "store.json"), """
            { "version": 1, "notes": [{ "id": "old", "text": "Legacy", "position": { "x": 12, "y": 20 } }], "settings": {} }
            """);
            var loaded = await new FilePersistence(Settings.Default, directory).LoadAsync();
            Assert.Equal(NotePosition.Default.Width, Assert.Single(loaded.Notes).Position!.Width);
            Assert.Equal(12, loaded.Notes[0].Position!.X);
        }
        finally { Directory.Delete(directory, true); }
    }

    [Fact]
    public async Task MovingANoteDoesNotCountAsAnEdit()
    {
        var directory = Path.Combine(Path.GetTempPath(), "Ledge-move-test-" + Guid.NewGuid());
        try
        {
            using var store = new NoteStore(new FilePersistence(Settings.Default, directory));
            var note = store.Add("Text");
            var edited = store.Notes[0].ModifiedAt;
            await Task.Delay(20);
            store.SetPosition(note, new NotePosition(10, 20, 300, 200));
            Assert.Equal(edited, store.Notes[0].ModifiedAt);
            Assert.Equal(new NotePosition(10, 20, 300, 200), store.Notes[0].Position);
            store.SetPosition(store.Notes[0] with { Text = "stale copy" }, new NotePosition(1, 2, 300, 200));
            Assert.Equal("Text", store.Notes[0].Text);
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [Fact]
    public async Task DamagedStoreIsKeptAndBackupIsRestoredWithAWarning()
    {
        var directory = Path.Combine(Path.GetTempPath(), "Ledge-corrupt-test-" + Guid.NewGuid());
        try
        {
            var persistence = new FilePersistence(Settings.Default, directory);
            await persistence.SaveAsync([Note.Create("Older")]);
            await persistence.SaveAsync([Note.Create("Newer")]);
            await File.WriteAllTextAsync(persistence.GetStorePath(), "{ \"notes\": [ trunc");

            var loaded = await persistence.LoadAsync();
            Assert.Equal("Older", Assert.Single(loaded.Notes).Text);
            Assert.NotNull(persistence.LoadWarning);
            Assert.Single(Directory.GetFiles(directory, "store.json.unreadable-*"));

            File.Delete(persistence.GetStorePath() + ".bak");
            await File.WriteAllTextAsync(persistence.GetStorePath(), "");
            loaded = await persistence.LoadAsync();
            Assert.Empty(loaded.Notes);
            Assert.NotNull(persistence.LoadWarning);
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [Fact]
    public async Task SaveWaitsOutABriefLockAndLoadRefusesALockedFile()
    {
        var directory = Path.Combine(Path.GetTempPath(), "Ledge-lock-test-" + Guid.NewGuid());
        try
        {
            var persistence = new FilePersistence(Settings.Default, directory);
            await persistence.SaveAsync([Note.Create("First")]);
            var locked = new FileStream(persistence.GetStorePath(), FileMode.Open, FileAccess.Read, FileShare.None);
            var save = persistence.SaveAsync([Note.Create("Second")]);
            await Task.Delay(250);
            locked.Dispose();
            await save;
            Assert.Equal("Second", Assert.Single((await persistence.LoadAsync()).Notes).Text);

            using (new FileStream(persistence.GetStorePath(), FileMode.Open, FileAccess.Read, FileShare.None))
                await Assert.ThrowsAnyAsync<IOException>(persistence.LoadAsync);
            Assert.Empty(Directory.GetFiles(directory, "store.json.unreadable-*"));
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [Fact]
    public async Task ConcurrentEditsAndForcedSavesKeepTheNewestNotes()
    {
        var directory = Path.Combine(Path.GetTempPath(), "Ledge-stress-test-" + Guid.NewGuid());
        try
        {
            var persistence = new FilePersistence(Settings.Default, directory);
            using (var store = new NoteStore(persistence))
            {
                for (var i = 0; i < 300; i++) store.Add(new string('x', 2000) + i);
                var target = store.Notes[0];
                for (var i = 0; i < 400; i++)
                {
                    store.SetText(store.Notes.First(n => n.Id == target.Id), "edit " + i);
                    if (i % 50 == 0) store.ForceSave();
                    if (i % 7 == 0) await Task.Delay(1);
                }
                store.ForceSave();
            }
            var loaded = await new FilePersistence(Settings.Default, directory).LoadAsync();
            Assert.Equal(300, loaded.Notes.Count);
            Assert.Contains(loaded.Notes, n => n.Text == "edit 399");
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [Fact]
    public async Task SwitchingDataLocationCopiesEverythingAndOverwritesNothing()
    {
        var root = Path.Combine(Path.GetTempPath(), "Ledge-portable-test-" + Guid.NewGuid());
        var source = Path.Combine(root, "appdata");
        var target = Path.Combine(root, "usb");
        try
        {
            var from = new FilePersistence(Settings.Default, source);
            await from.SaveAsync([Note.Create("Current")]);
            await from.SaveAsync([Note.Create("Current")]);
            Directory.CreateDirectory(Path.Combine(source, "images"));
            File.WriteAllText(Path.Combine(source, "images", "a.png"), "image");
            Directory.CreateDirectory(Path.Combine(source, "attachments"));
            File.WriteAllText(Path.Combine(source, "attachments", "b_file.txt"), "file");
            await new FilePersistence(Settings.Default, target).SaveAsync([Note.Create("Older portable copy")]);

            Assert.False(DataLocation.IsPortable(target));
            DataLocation.CopyData(source, target);
            var portable = Settings.Default with { PortableMode = true };
            await new FilePersistence(portable, target).SaveSettingsAsync(portable);

            Assert.True(DataLocation.IsPortable(target));
            var loaded = await new FilePersistence(Settings.Default, target).LoadAsync();
            Assert.Equal("Current", Assert.Single(loaded.Notes).Text);
            Assert.Equal("image", File.ReadAllText(Path.Combine(target, "images", "a.png")));
            Assert.Equal("file", File.ReadAllText(Path.Combine(target, "attachments", "b_file.txt")));
            var kept = Assert.Single(Directory.GetFiles(target, "store.json.before-switch-*"));
            Assert.Contains("Older portable copy", File.ReadAllText(kept));
            Assert.True(File.Exists(Path.Combine(source, "store.json")), "The source copy must stay in place.");
            Assert.True(DataLocation.CanWrite(target));
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }
}
