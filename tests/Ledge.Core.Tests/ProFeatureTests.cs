namespace Ledge.Core.Tests;

using System.Net;
using System.Net.Http;
using Ledge.Core.Models;
using Ledge.Core.Services;
using Xunit;

public class ProFeatureTests
{
    private static string NewDirectory() => Path.Combine(Path.GetTempPath(), "Ledge-pro-test-" + Guid.NewGuid());

    [Fact]
    public async Task LockedNoteNeverReachesDiskAsReadableTextAndOpensOnlyWithItsPassword()
    {
        var directory = NewDirectory();
        try
        {
            var persistence = new FilePersistence(Settings.Default, directory);
            var history = new NoteHistory(directory);
            using (var store = new NoteStore(persistence, history))
            {
                var note = store.Add("bank pin 4821");
                store.SetText(note, "bank pin 4821 and safe code 77");
                Assert.NotEmpty(history.Load(note.Id));
                store.LockNote(note, "correct horse");
                Assert.Empty(history.Load(note.Id));
                // Still open after locking, and edits while open are kept.
                var open = store.Notes.Single();
                store.SetText(open, "bank pin 4821 and safe code 78");
                Assert.Empty(history.Load(note.Id));
                store.ForceSave();
                Assert.DoesNotContain("4821", File.ReadAllText(persistence.GetStorePath()));
                store.Relock(note.Id);
                Assert.True(store.Notes.Single().IsSealed);
                Assert.Equal("", store.Notes.Single().Text);
                store.ForceSave();
            }

            Assert.DoesNotContain("safe code", File.ReadAllText(persistence.GetStorePath()));
            using var reopened = new NoteStore(new FilePersistence(Settings.Default, directory), new NoteHistory(directory));
            await reopened.LoadAsync();
            var locked = reopened.Notes.Single();
            Assert.True(locked.IsSealed);
            Assert.False(reopened.Unlock(locked, "wrong"));
            Assert.True(reopened.Notes.Single().IsSealed);
            Assert.True(reopened.Unlock(locked, "correct horse"));
            Assert.Equal("bank pin 4821 and safe code 78", reopened.Notes.Single().Text);

            // A stale sealed copy (from a dock tab) must not wipe the open text or the lock.
            reopened.Update(locked with { Pinned = true });
            Assert.Equal("bank pin 4821 and safe code 78", reopened.Notes.Single().Text);
            Assert.NotNull(reopened.Notes.Single().Lock);

            reopened.RemoveLock(reopened.Notes.Single());
            reopened.ForceSave();
            Assert.Contains("safe code 78", File.ReadAllText(Path.Combine(directory, "store.json")));
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [Fact]
    public async Task DeletedLockedNoteWaitsForUndoEncrypted()
    {
        var directory = NewDirectory();
        try
        {
            using var store = new NoteStore(new FilePersistence(Settings.Default, directory));
            var note = store.Add("secret words");
            store.LockNote(note, "pw");
            store.Delete(store.Notes.Single());
            Assert.True(store.UndoDelete());
            var restored = store.Notes.Single();
            Assert.True(restored.IsSealed);
            Assert.Equal("", restored.Text);
            Assert.True(store.Unlock(restored, "pw"));
            Assert.Equal("secret words", store.Notes.Single().Text);
            await Task.CompletedTask;
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [Fact]
    public void WelcomeNotesArePinnedWithTheWelcomeOnTop()
    {
        var directory = NewDirectory();
        try
        {
            using var store = new NoteStore(new FilePersistence(Settings.Default, directory));
            var welcome = WelcomeNotes.AddTo(store);
            Assert.Equal(WelcomeNotes.WelcomeText, welcome.Text);
            Assert.Equal(new[] { WelcomeNotes.WelcomeText, WelcomeNotes.TutorialText }, store.PinnedNotes.Select(n => n.Text).ToArray());
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [Fact]
    public void HistoryKeepsAVersionPerEditingSessionAndRestoresIt()
    {
        var directory = NewDirectory();
        try
        {
            var now = new DateTime(2026, 1, 1, 9, 0, 0, DateTimeKind.Utc);
            var history = new NoteHistory(directory, () => now);
            using var store = new NoteStore(new FilePersistence(Settings.Default, directory), history);
            var note = store.Add("v1");
            store.SetText(store.Notes.Single(), "v2");
            store.SetText(store.Notes.Single(), "v3");
            Assert.Equal(["v1"], history.Load(note.Id).Select(v => v.Text));
            now += NoteHistory.Pause;
            store.SetText(store.Notes.Single(), "v4");
            Assert.Equal(["v3", "v1"], history.Load(note.Id).Select(v => v.Text));

            store.RestoreVersion(store.Notes.Single(), history.Load(note.Id)[1]);
            Assert.Equal("v1", store.Notes.Single().Text);
            Assert.Equal("v4", history.Load(note.Id)[0].Text);

            history.Prune([]);
            Assert.Empty(history.Load(note.Id));
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [Fact]
    public void DailyBackupsAreMadeOncePerDayAndOnlyTheNewestAreKept()
    {
        var directory = NewDirectory();
        try
        {
            Directory.CreateDirectory(directory);
            var store = Path.Combine(directory, "store.json");
            File.WriteAllText(store, "{\"version\":2,\"notes\":[]}");
            var day = new DateTime(2026, 1, 1);
            Assert.NotNull(NoteBackups.CreateDaily(store, day));
            Assert.Null(NoteBackups.CreateDaily(store, day));
            for (var i = 1; i <= NoteBackups.Keep + 5; i++) NoteBackups.CreateDaily(store, day.AddDays(i));
            var backups = NoteBackups.List(store);
            Assert.Equal(NoteBackups.Keep, backups.Count);
            Assert.EndsWith($"store-{day.AddDays(NoteBackups.Keep + 5):yyyy-MM-dd}.json", backups[0]);
            Assert.True(NoteBackups.IsValid(backups[0]));
            File.WriteAllText(backups[^1], "not json");
            Assert.False(NoteBackups.IsValid(backups[^1]));
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [Fact]
    public async Task TagsRemindersAndCustomColoursSurviveARestart()
    {
        var directory = NewDirectory();
        try
        {
            var due = new DateTime(2026, 5, 1, 8, 0, 0, DateTimeKind.Utc);
            using (var store = new NoteStore(new FilePersistence(Settings.Default, directory)))
            {
                var note = store.Add("plan");
                var modified = store.Notes.Single().ModifiedAt;
                store.SetTags(note, NoteTags.Parse("#Work, ideas work  home"));
                store.SetColor(store.Notes.Single(), "#12ab34");
                store.SetReminder(store.Notes.Single(), due);
                Assert.Empty(store.DueReminders(due.AddMinutes(-1)));
                Assert.Single(store.DueReminders(due));
                store.ForceSave();
            }
            using var reopened = new NoteStore(new FilePersistence(Settings.Default, directory));
            await reopened.LoadAsync();
            var loaded = reopened.Notes.Single();
            Assert.Equal(new[] { "Work", "ideas", "home" }, loaded.Tags!);
            Assert.Equal("#12AB34", loaded.Color);
            Assert.Equal(due, loaded.ReminderAt);
            reopened.SetReminder(loaded, null);
            Assert.Empty(reopened.DueReminders(due.AddYears(1)));
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [Fact]
    public async Task PortableModeStaysFreeOnlyForPeopleWhoUsedItBeforePro()
    {
        var directory = NewDirectory();
        try
        {
            var persistence = new FilePersistence(Settings.Default, directory);
            var existing = new SettingsStore(persistence, Settings.Default with { PortableMode = true });
            existing.MarkProVersionSeen();
            existing.PortableMode = false;
            Assert.True(existing.CanUsePortableMode);

            var newcomer = new SettingsStore(persistence, Settings.Default);
            newcomer.MarkProVersionSeen();
            Assert.False(newcomer.CanUsePortableMode);
            newcomer.SetLicense("KEY-1234-5678", "instance-1");
            Assert.True(newcomer.IsPro && newcomer.CanUsePortableMode);
            newcomer.SetLicense(null, null);
            Assert.False(newcomer.IsPro);
            // Settings save in the background; let those writes finish before the folder is deleted.
            await existing.SaveAsync();
            await newcomer.SaveAsync();
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [Fact]
    public async Task LicenceActivationChecksTheProductAndReportsOfflineSeparately()
    {
        const string good = """{"id":"lki_1","business_id":"b","name":"PC","license_key_id":"lic_1","product":{"product_id":"pdt_ledge"}}""";
        const string otherProduct = """{"id":"lki_2","business_id":"b","name":"PC","license_key_id":"lic_2","product":{"product_id":"pdt_other"}}""";
        var replies = new Queue<(HttpStatusCode, string)>([(HttpStatusCode.Created, good), (HttpStatusCode.Created, otherProduct),
            (HttpStatusCode.OK, ""), (HttpStatusCode.NotFound, ""), (HttpStatusCode.UnprocessableEntity, ""),
            (HttpStatusCode.OK, """{"valid":true}"""), (HttpStatusCode.BadGateway, "oops")]);
        var sent = new List<string>();
        var license = new ProLicense(new HttpClient(new FakeHandler(request =>
        {
            sent.Add(request.RequestUri!.AbsolutePath + "?" + request.Content!.ReadAsStringAsync().Result);
            var (status, body) = replies.Dequeue();
            return new HttpResponseMessage(status) { Content = new StringContent(body) };
        })), productId: "pdt_ledge");

        var ok = await license.ActivateAsync("  KEY-ABCD-1234  ", "PC");
        Assert.True(ok.Ok);
        Assert.Equal("lki_1", ok.InstanceId);
        Assert.Contains("/licenses/activate?{\"license_key\":\"KEY-ABCD-1234\",\"name\":\"PC\"}", sent[0]);

        var wrong = await license.ActivateAsync("KEY-OTHER-999", "PC");
        Assert.False(wrong.Ok);
        Assert.True(wrong.Definitive);
        Assert.Contains("/deactivate", sent[2]);
        Assert.Contains("lki_2", sent[2]);

        var missing = await license.ActivateAsync("KEY-MISSING-1", "PC");
        Assert.False(missing.Ok);
        Assert.Contains("not found", missing.Message);
        Assert.Contains("maximum number", (await license.ActivateAsync("KEY-FULL-1", "PC")).Message);
        Assert.True((await license.ValidateAsync("KEY-ABCD-1234", "lki_1")).Ok);
        Assert.Contains("license_key_instance_id", sent[^1]);

        var offline = await license.ValidateAsync("KEY-ABCD-1234", "lki_1");
        Assert.False(offline.Ok);
        Assert.False(offline.Definitive);
        Assert.False((await license.ActivateAsync("short", "PC")).Ok);
    }

    private sealed class FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> reply) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(reply(request));
    }
}
