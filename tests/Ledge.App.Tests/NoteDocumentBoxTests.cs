namespace Ledge.App.Tests;

using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Ledge.App.Controls;
using Ledge.App.Services;
using Xunit;

public class NoteDocumentBoxTests
{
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
}
