namespace Ledge.App.Tests;

using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Ledge.App.Services;
using Xunit;

public class NoteImagesTests
{
    [Fact]
    public void ImportsPngAndJpegAndRejectsInvalidReferences()
    {
        var directory = Path.Combine(Path.GetTempPath(), "Ledge-images-" + Guid.NewGuid());
        try
        {
            var storage = new NoteImages(directory);
            var source = BitmapSource.Create(2, 2, 96, 96, PixelFormats.Bgra32, null, new byte[16], 8);
            foreach (var encoder in new BitmapEncoder[] { new PngBitmapEncoder(), new JpegBitmapEncoder() })
            {
                encoder.Frames.Add(BitmapFrame.Create(source));
                using var stream = new MemoryStream();
                encoder.Save(stream);
                stream.Position = 0;
                var name = storage.Save(NoteImages.Decode(stream));
                Assert.Equal(2, storage.Load(name).PixelWidth);
                Assert.Equal(2, storage.Load(name, fullSize: true).PixelHeight);
            }
            Assert.Throws<InvalidDataException>(() => storage.Resolve("../outside.png"));
            Assert.Throws<InvalidDataException>(() => NoteImages.Decode(new MemoryStream(new byte[26 * 1024 * 1024])));
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }
}
