using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using tPoseidon.Core.ClientArt;

namespace tPoseidon.Panel;

public static class FashionPictures
{
    public const int MaxSide = 4096;

    public static void Write(ClientPicture picture, Stream stream)
    {
        ArgumentNullException.ThrowIfNull(picture);
        ArgumentNullException.ThrowIfNull(stream);
        GmBitmaps.Of(picture).Save(stream);
    }

    public static ClientPicture Read(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        memory.Position = 0;
        using var bitmap = WriteableBitmap.Decode(memory);
        var (width, height) = (bitmap.PixelSize.Width, bitmap.PixelSize.Height);
        if (width > MaxSide || height > MaxSide) throw new InvalidDataException(Loc.F(Str.FashionPictureTooLarge, MaxSide));
        using var frame = bitmap.Lock();
        var red = frame.Format == PixelFormat.Rgba8888 ? 0 : 2;
        var premultiplied = bitmap.AlphaFormat == AlphaFormat.Premul;
        var pixels = new byte[width * height * 4];
        var row = new byte[width * 4];
        for (var y = 0; y < height; y++)
        {
            Marshal.Copy(frame.Address + y * frame.RowBytes, row, 0, row.Length);
            for (var x = 0; x < width; x++)
            {
                var alpha = row[x * 4 + 3];
                var at = (y * width + x) * 4;
                pixels[at] = Plain(row[x * 4 + red], alpha);
                pixels[at + 1] = Plain(row[x * 4 + 1], alpha);
                pixels[at + 2] = Plain(row[x * 4 + 2 - red], alpha);
                pixels[at + 3] = alpha;
            }
        }

        return new ClientPicture(width, height, pixels);

        byte Plain(byte value, byte alpha) => !premultiplied || alpha is 0 or 255 ? value : (byte)Math.Min(255, value * 255 / alpha);
    }
}
