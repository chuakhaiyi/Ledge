namespace Ledge.App.Tests;

using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using Ledge.App.Controls;
using Ledge.App.Services;
using Ledge.Core.Models;
using Ledge.Core.Services;
using Xunit;

public class AttachmentTests
{
    [Fact]
    public async Task CopiesOriginalAndRejectsPathsOutsideStorage()
    {
        var directory = Path.Combine(Path.GetTempPath(), "Ledge-files-" + Guid.NewGuid());
        Directory.CreateDirectory(directory);
        try
        {
            var original = Path.Combine(directory, "My report.txt");
            await File.WriteAllTextAsync(original, "Important contents");
            var files = new NoteAttachments(directory);
            var name = await files.SaveAsync(original);
            File.Delete(original);
            Assert.Equal("Important contents", await File.ReadAllTextAsync(files.Resolve(name)));
            Assert.EndsWith("_My report.txt", name);
            foreach (var invalid in new[] { "../store.json", name + ":hidden", name[..33] + "../evil.txt", "C:\\elsewhere.txt" })
                Assert.Throws<InvalidDataException>(() => files.Resolve(invalid));
            Assert.Throws<InvalidDataException>(() => files.Resolve(name[..32] + "xfile.txt"));
            var note = Note.Create("Project site My report");
            note = note with { Content = [new NotePart("Project site", Link: "https://example.com/"), new NotePart("My report", AttachmentFile: name)] };
            var persistence = new FilePersistence(Settings.Default, directory);
            await persistence.SaveAsync([note]);
            Assert.Equal(note.Content, Assert.Single((await persistence.LoadAsync()).Notes).Content);
            var legacy = JsonSerializer.Deserialize<NotePart>("{\"Text\":\"old note\"}")!;
            Assert.Null(legacy.Link);
            Assert.Null(legacy.AttachmentFile);
        }
        finally { Directory.Delete(directory, true); }
    }

    [Fact]
    public void LinksAndAttachmentsSurviveReopenAndUndo()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            var directory = Path.Combine(Path.GetTempPath(), "Ledge-inline-" + Guid.NewGuid());
            Directory.CreateDirectory(directory);
            try
            {
                var box = new NoteDocumentBox { Attachments = new NoteAttachments(directory) };
                var attachmentStyle = new Style(typeof(Button));
                box.Resources.Add("NoteAttachmentButton", attachmentStyle);
                box.ApplyTemplate();
                box.Text = "Visit https://example.com/page, then www.example.org. Normal text.";
                var parts = box.ReadContent();
                Assert.Equal(2, parts.Count(p => p.Link != null));
                Assert.Equal("https://example.com/page", parts.First(p => p.Link != null).Link);
                Assert.Contains(", then ", parts.First(p => p.Text.Contains("then")).Text);
                Assert.Equal("Visit https://example.com/page, then www.example.org. Normal text.", box.Text);
                box.CaretIndex = box.Text.Length;
                Assert.Equal(box.Text.Length, box.CaretIndex);
                box.LoadContent([new NotePart("Project website", Link: "https://example.com/")]);
                Assert.Equal("Project website", box.Text);
                Assert.Equal("https://example.com/", Assert.Single(box.ReadContent()).Link);
                box.CaretIndex = box.Text.Length;
                box.SelectedText = " outside";
                Assert.Equal("Project website outside", box.Text);
                Assert.Equal("Project website", box.ReadContent().Single(p => p.Link != null).Text);
                box.LoadContent([new NotePart("Project website", Link: "https://example.com/")]);
                var link = box.Document.Blocks.OfType<Paragraph>().Single().Inlines.OfType<Hyperlink>().Single();
                Assert.NotNull(link.ContextMenu);
                Assert.Contains(link.ContextMenu.Items.OfType<MenuItem>(), i => (string)i.Header == "Rename link");
                ((MenuItem)link.ContextMenu.Items[^1]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                Assert.Null(Assert.Single(box.ReadContent()).Link);
                Assert.True(box.Undo());
                Assert.Equal("https://example.com/", Assert.Single(box.ReadContent()).Link);
                box.LoadContent([new NotePart("Unsafe", Link: "file:///C:/Windows/notepad.exe")]);
                Assert.Null(Assert.Single(box.ReadContent()).Link);
                var path = Path.Combine(directory, "A document.txt");
                File.WriteAllText(path, "Contents");
                box.CaretIndex = box.Text.Length;
                // No UI synchronization context is installed in this isolated STA test.
                var name = box.Attachments.SaveAsync(path).GetAwaiter().GetResult();
                var part = new NotePart("Custom display name", AttachmentFile: name);
                box.LoadContent([new NotePart("Before "), part, new NotePart(" after")]);
                Assert.Equal("Before \uFFFC after", box.Text);
                var original = box.ReadContent();
                var container = box.Document.Blocks.OfType<Paragraph>().Single().Inlines.OfType<InlineUIContainer>().Single();
                var button = Assert.IsType<Button>(((Grid)container.Child).Children[0]);
                Assert.Equal(BaselineAlignment.Center, container.BaselineAlignment);
                Assert.Equal("📎 Custom display name", button.Content);
                Assert.Same(attachmentStyle, button.Style);
                ((MenuItem)button.ContextMenu.Items[^1]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                Assert.DoesNotContain(box.ReadContent(), p => p.AttachmentFile != null);
                Assert.True(box.Undo());
                Assert.Equal(original, box.ReadContent());
                container = box.Document.Blocks.OfType<Paragraph>().Single().Inlines.OfType<InlineUIContainer>().Single();
                Assert.Equal(BaselineAlignment.Center, container.BaselineAlignment);
                Assert.NotNull(Assert.IsType<Button>(((Grid)container.Child).Children[0]).ContextMenu);
                button = (Button)((Grid)container.Child).Children[0];
                Assert.Same(attachmentStyle, button.Style);
                Assert.NotNull(System.Windows.Data.BindingOperations.GetBinding(button, Control.ForegroundProperty));
                Assert.True(box.Redo());
                Assert.DoesNotContain(box.ReadContent(), p => p.AttachmentFile != null);
                box.LoadContent(original);
                Assert.Equal(original, box.ReadContent());
                Assert.Equal(BaselineAlignment.Center, box.Document.Blocks.OfType<Paragraph>().Single()
                    .Inlines.OfType<InlineUIContainer>().Single().BaselineAlignment);
                box.Text = "Prefix ";
                box.CaretIndex = box.Text.Length;
                var pastedLinks = new DataObject(DataFormats.UnicodeText, "https://example.com/\nhttps://example.org/");
                box.RaiseEvent(new DataObjectPastingEventArgs(pastedLinks, false, DataFormats.UnicodeText));
                Assert.Equal(2, box.ReadContent().Count(p => p.Link != null));
                Assert.True(box.Undo());
                Assert.Equal("Prefix ", box.Text);
                Assert.True(box.Redo());
                Assert.Equal(2, box.ReadContent().Count(p => p.Link != null));
            }
            catch (Exception ex) { failure = ex; }
            finally { Directory.Delete(directory, true); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(30)));
        Assert.Null(failure);
    }
}
