namespace Ledge.App.Services;

using System.IO;
using System.Windows.Media.Imaging;

public sealed class NoteImages(string dataDirectory)
{
    private readonly string _directory = Path.Combine(dataDirectory, "images");

    public string Resolve(string name)
    {
        if (name.Length != 36 || !name.EndsWith(".png", StringComparison.Ordinal) || !Guid.TryParseExact(name[..32], "N", out _))
            throw new InvalidDataException("Invalid note image reference.");
        return Path.Combine(_directory, name);
    }

    public string Save(BitmapSource source)
    {
        if ((long)source.PixelWidth * source.PixelHeight > 40_000_000)
            throw new InvalidDataException("Please choose an image smaller than 40 megapixels.");
        Directory.CreateDirectory(_directory);
        var name = Guid.NewGuid().ToString("N") + ".png";
        var path = Resolve(name);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(source));
        try
        {
            using (var stream = File.Create(path + ".tmp")) encoder.Save(stream);
            if (new FileInfo(path + ".tmp").Length > 25 * 1024 * 1024) throw new InvalidDataException("Please choose an image smaller than 25 MB.");
            File.Move(path + ".tmp", path);
        }
        finally { if (File.Exists(path + ".tmp")) File.Delete(path + ".tmp"); }
        return name;
    }

    public BitmapSource Load(string name, bool fullSize = false)
    {
        var path = Resolve(name);
        var previewWidth = 1200;
        using (var stream = File.OpenRead(path))
        {
            if (stream.Length > 25 * 1024 * 1024) throw new InvalidDataException("Image is larger than 25 MB.");
            var header = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
            if (header is not PngBitmapDecoder || (long)header.Frames[0].PixelWidth * header.Frames[0].PixelHeight > 40_000_000)
                throw new InvalidDataException("Invalid note image.");
            previewWidth = Math.Min(previewWidth, header.Frames[0].PixelWidth);
        }
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        if (!fullSize) image.DecodePixelWidth = previewWidth;
        image.UriSource = new Uri(path);
        image.EndInit();
        image.Freeze();
        return image;
    }

    public static BitmapSource Decode(Stream stream)
    {
        if (stream.Length > 25 * 1024 * 1024) throw new InvalidDataException("Please choose an image smaller than 25 MB.");
        var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
        if (decoder is not (PngBitmapDecoder or JpegBitmapDecoder)) throw new InvalidDataException("Choose a PNG or JPEG image.");
        var frame = decoder.Frames[0];
        if ((long)frame.PixelWidth * frame.PixelHeight > 40_000_000) throw new InvalidDataException("Please choose an image smaller than 40 megapixels.");
        stream.Position = 0;
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.StreamSource = stream;
        image.EndInit();
        image.Freeze();
        return image;
    }
}
