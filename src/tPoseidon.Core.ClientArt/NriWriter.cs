using System.Buffers.Binary;
using System.Text;

namespace tPoseidon.Core.ClientArt;

public static class NriWriter
{
    private const int FileVersion = 303;
    private const int ImageVersion = 300;
    private const int HeaderSize = 40;
    private const int ImageHeaderSize = 44;
    private const int SubImageHeaderSize = 24;
    private const int NameSize = 32;
    private const int LayerSize = 28;
    private const int FrameTail = 352;
    private const int LayerScale = 100;
    private const int LayerAlpha = 16;
    private const ushort Transparent16 = 0x7C1F;
    private const ushort NextToTransparent16 = 0x7C1E;
    private const int OpaqueFrom = 128;

    public static byte[] Write(IReadOnlyList<ClientPicture> images, IReadOnlyList<NriAnimation> animations, int bits = 16)
    {
        ArgumentNullException.ThrowIfNull(images);
        ArgumentNullException.ThrowIfNull(animations);
        if (bits is not (16 or 24)) throw new ArgumentOutOfRangeException(nameof(bits));
        if (images.Count == 0) throw new ArgumentException("A picture file needs at least one picture.", nameof(images));
        if (animations.SelectMany(animation => animation.Frames).SelectMany(frame => frame.Layers).Any(layer => layer.Image < 0 || layer.Image >= images.Count)) throw new ArgumentException("A frame names a picture that is not in the file.", nameof(animations));

        using var pixels = new MemoryStream();
        var offsets = new List<int>(images.Count);
        foreach (var image in images)
        {
            offsets.Add((int)pixels.Length);
            Put(pixels, 1);
            Put(pixels, image.Width * image.Height * (bits / 8));
            Put(pixels, image.Width);
            Put(pixels, image.Height);
            pixels.Write(new byte[SubImageHeaderSize - 3 * sizeof(int)]);
            pixels.Write(bits == 16 ? Pixels16(image) : Pixels24(image));
        }

        using var motion = new MemoryStream();
        var records = animations.Select(Record).ToList();
        var next = 0;
        foreach (var record in records)
        {
            Put(motion, next);
            next += record.Length;
        }

        foreach (var record in records) motion.Write(record);

        var imagePart = ImageHeaderSize + images.Count * sizeof(int) + (int)pixels.Length;
        using var file = new MemoryStream();
        file.Write("NORI"u8);
        Put(file, FileVersion);
        for (var blank = 0; blank < 5; blank++) Put(file, 0);
        Put(file, animations.Count);
        Put(file, HeaderSize + (int)motion.Length);
        Put(file, HeaderSize + imagePart + (int)motion.Length);
        file.Write("GAWI"u8);
        Put(file, ImageVersion);
        Put(file, bits);
        for (var blank = 0; blank < 6; blank++) Put(file, 0);
        Put(file, images.Count);
        Put(file, imagePart);
        foreach (var offset in offsets) Put(file, offset);
        file.Write(pixels.ToArray());
        file.Write(motion.ToArray());
        return file.ToArray();
    }

    private static byte[] Record(NriAnimation animation)
    {
        using var record = new MemoryStream();
        var korean = CodePagesEncodingProvider.Instance.GetEncoding(NriFile.NameCodePage) ?? throw new InvalidOperationException("The Korean text encoding is not available.");
        var name = new byte[NameSize];
        var text = korean.GetBytes(animation.Name);
        text.AsSpan(0, Math.Min(text.Length, NameSize - 1)).CopyTo(name);
        record.Write(name);
        Put(record, animation.Frames.Count);
        var at = 0;
        foreach (var frame in animation.Frames)
        {
            Put(record, at);
            at += 2 * sizeof(int) + frame.Layers.Count * LayerSize + FrameTail;
        }

        foreach (var frame in animation.Frames)
        {
            Put(record, frame.DelayMs);
            Put(record, frame.Layers.Count);
            foreach (var layer in frame.Layers)
            {
                var faded = layer.Opacity < byte.MaxValue;
                Put(record, layer.Image);
                Put(record, layer.X);
                Put(record, layer.Y);
                Put(record, LayerScale);
                Put(record, layer.Flags);
                Put(record, faded ? 1 : 0);
                Put(record, faded ? (layer.Opacity + 1) * 32 / 256 : LayerAlpha);
            }

            record.Write(new byte[FrameTail]);
        }

        return record.ToArray();
    }

    private static byte[] Pixels16(ClientPicture image)
    {
        var data = new byte[image.Width * image.Height * 2];
        for (var i = 0; i < image.Width * image.Height; i++)
        {
            var value = Transparent16;
            if (image.Rgba[i * 4 + 3] >= OpaqueFrom)
            {
                value = (ushort)((image.Rgba[i * 4] >> 3 << 10) | (image.Rgba[i * 4 + 1] >> 3 << 5) | (image.Rgba[i * 4 + 2] >> 3));
                if (value == Transparent16) value = NextToTransparent16;
            }

            BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(i * 2), value);
        }

        return data;
    }

    private static byte[] Pixels24(ClientPicture image)
    {
        var data = new byte[image.Width * image.Height * 3];
        for (var i = 0; i < image.Width * image.Height; i++)
        {
            var (red, green, blue) = (image.Rgba[i * 4], image.Rgba[i * 4 + 1], image.Rgba[i * 4 + 2]);
            if (image.Rgba[i * 4 + 3] < OpaqueFrom) (red, green, blue) = (255, 0, 255);
            else if (red == 255 && green == 0 && blue == 255) blue = 254;
            data[i * 3] = blue;
            data[i * 3 + 1] = green;
            data[i * 3 + 2] = red;
        }

        return data;
    }

    private static void Put(MemoryStream stream, int value)
    {
        Span<byte> bytes = stackalloc byte[sizeof(int)];
        BinaryPrimitives.WriteInt32LittleEndian(bytes, value);
        stream.Write(bytes);
    }
}
