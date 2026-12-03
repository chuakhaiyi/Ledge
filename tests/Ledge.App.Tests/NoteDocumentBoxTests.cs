namespace Ledge.App.Tests;

using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Ledge.App.Controls;
using Ledge.App.Services;
using Ledge.Core.Models;
using Xunit;

public class NoteDocumentBoxTests
{
    [Fact]
    public void LargePastePreservesTextAndRemainsEditable()
    {
        Exception? failure = null;
        var report = new List<string>();
        var thread = new Thread(() =>
        {
            System.Windows.Interop.HwndSource? host = null;
            try
            {
                var box = new NoteDocumentBox { FontSize = 15 };
                host = new System.Windows.Interop.HwndSource(new System.Windows.Interop.HwndSourceParameters("Large paste check")
                    { Width = 300, Height = 360, WindowStyle = unchecked((int)0x90000000) });
                host.RootVisual = box;
                SpellCheck.SetIsEnabled(box, true);
                var publications = 0;
                box.ContentEdited += () => { _ = box.ReadContent(); publications++; };
                foreach (var lines in new[] { 300, 3000 })
                {
                    box.Text = "";
                    var text = string.Join("\n", Enumerable.Repeat("These meeting notes describe the project and the next actions.", lines));
                    publications = 0;
                    var watch = System.Diagnostics.Stopwatch.StartNew();
                    var data = new DataObject(DataFormats.UnicodeText, text);
                    box.RaiseEvent(new DataObjectPastingEventArgs(data, false, DataFormats.UnicodeText));
                    var paste = watch.Elapsed.TotalMilliseconds;
                    Assert.Equal(text, box.Text.Replace("\r\n", "\n"));
                    watch.Restart();
                    for (var i = 0; i < 10; i++) _ = box.ReadContent();
                    var read = watch.Elapsed.TotalMilliseconds / 10;
                    box.CaretIndex = box.Text.Length;
                    watch.Restart();
                    box.SelectedText = " extra";
                    var edit = watch.Elapsed.TotalMilliseconds;
                    watch.Restart();
                    box.UpdateLayout();
                    report.Add($"lines={lines}; chars={text.Length}; paste_ms={paste:F1}; read_ms={read:F1}; edit_ms={edit:F1}; layout_ms={watch.Elapsed.TotalMilliseconds:F1}; publications={publications}");
                    Assert.EndsWith(" extra", box.Text);
                    Assert.True(box.Undo());
                    Assert.Equal(text, box.Text.Replace("\r\n", "\n"));
                }
            }
            catch (Exception ex) { failure = ex; }
            finally { host?.Dispose(); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(120)), "Large paste stalled the editor.");
        if (Environment.GetEnvironmentVariable("LEDGE_PASTE_REPORT") is { } path) File.WriteAllLines(path, report);
        Assert.Null(failure);
    }

    [Fact]
    public void ImageDeletionHasItsOwnUndoUnit()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            var directory = Path.Combine(Path.GetTempPath(), "Ledge-document-" + Guid.NewGuid());
            try
            {
                var box = new NoteDocumentBox { Images = new NoteImages(directory) };
                var actions = new List<string>();
                box.TextChanged += (_, e) => actions.Add(e.UndoAction + ":" + string.Join("|", box.ReadContent().Select(p => p.ImageFile ?? p.Text)));
                box.Text = "Before\nAfter";
                box.CaretIndex = 7;
                box.InsertImage(BitmapSource.Create(2, 2, 96, 96, PixelFormats.Bgra32, null, new byte[16], 8));
                var original = box.ReadContent();
                var image = ((Grid)box.Document.Blocks.OfType<Paragraph>().Single().Inlines.OfType<InlineUIContainer>().Single().Child).Children.OfType<Image>().Single();
                image.ContextMenu.Resources["MenuSurface"] = new ContinuousSurface();
                ((MenuItem)image.ContextMenu.Items[^1]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                Assert.DoesNotContain(box.ReadContent(), p => p.ImageFile != null);
                Assert.True(box.Undo(), "Deletion must create an undo unit. " + string.Join("\n", actions));
                Assert.True(original.SequenceEqual(box.ReadContent()), string.Join("\n", actions) + "\n" + System.Windows.Markup.XamlWriter.Save(box.Document));
                var restoredImage = ((Grid)box.Document.Blocks.OfType<Paragraph>().Single().Inlines.OfType<InlineUIContainer>().Single().Child).Children.OfType<Image>().Single();
                Assert.NotNull(restoredImage.Source);
                Assert.True(restoredImage.IsEnabled);
                Assert.True(box.Redo());
                Assert.DoesNotContain(box.ReadContent(), p => p.ImageFile != null);
                Assert.True(box.Undo());
                box.SelectAll();
                box.SelectedText = "Replacement";
                Assert.DoesNotContain(box.ReadContent(), p => p.ImageFile != null);
                Assert.True(box.Undo());
                Assert.Equal(original, box.ReadContent());
                Assert.True(box.Redo());
                Assert.Equal("Replacement", box.Text);
            }
            catch (Exception ex) { failure = ex; }
            finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(20)));
        Assert.Null(failure);
    }

    [Fact]
    public void CaretPositionsCountImagesAndLineBreaks()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var box = new NoteDocumentBox();
                box.LoadContent([new NotePart("- a"), new NotePart(ImageFile: "missing.png"), new NotePart("- b")]);
                Assert.Equal("- a￼- b", box.Text);
                box.CaretIndex = box.Text.Length;
                Assert.Equal(box.Text.Length, box.CaretIndex);
                box.CaretIndex = 4;
                Assert.Equal(4, box.CaretIndex);
                box.Select(4, 3);
                Assert.Equal("- b", box.SelectedText);

                var paragraph = box.Document.Blocks.OfType<Paragraph>().Single();
                paragraph.Inlines.Clear();
                paragraph.Inlines.Add(new Run("one"));
                paragraph.Inlines.Add(new LineBreak());
                paragraph.Inlines.Add(new Run("two"));
                Assert.Equal("one\ntwo", box.Text);
                box.CaretIndex = box.Text.Length;
                Assert.Equal(box.Text.Length, box.CaretIndex);
                box.Select(4, 3);
                Assert.Equal("two", box.SelectedText);
            }
            catch (Exception ex) { failure = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(20)));
        Assert.Null(failure);
    }
}
