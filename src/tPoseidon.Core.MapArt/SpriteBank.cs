using System.Buffers.Binary;
using System.Text;
using tPoseidon.Core.ClientArt;

namespace tPoseidon.Core.MapArt;

public readonly record struct SpritePart(int Image, int X, int Y, int Flags, int Blend, int Alpha);

public sealed record SpriteFrame(ClientPicture Picture, int OriginX, int OriginY);

public readonly record struct SpriteBounds(int Left, int Top, int Right, int Bottom)
{
    public int Width => Right - Left;

    public int Height => Bottom - Top;
}

public sealed class SpriteAnimation
{
    public required string Name { get; init; }
    public required int FrameCount { get; init; }
    public required IReadOnlyList<SpritePart> FirstFrame { get; init; }
}

public sealed class SpriteBank
{
    private const int NoriSignature = 0x49524F4E;
    private const int GawiSignature = 0x49574147;
    private const int PaletteSignature = 0x5F4C4150;
    private const int NoriHeaderSize = 40;
    private const int GawiHeaderSize = 44;
    private const int PartBytes = 28;

    private readonly NriFile _images;
    private readonly Dictionary<string, SpriteAnimation> _byName;
    private readonly ClientPicture?[] _decoded;
    private readonly object _gate = new();

    private SpriteBank(NriFile images, int imageCount, List<SpriteAnimation> animations)
    {
        _images = images;
        _decoded = new ClientPicture?[imageCount];
        Animations = animations;
        _byName = new Dictionary<string, SpriteAnimation>(StringComparer.Ordinal);
        foreach (var animation in animations) _byName.TryAdd(animation.Name, animation);
    }

    public IReadOnlyList<SpriteAnimation> Animations { get; }
    public int ImageCount => _decoded.Length;

    public static SpriteBank Parse(byte[] file, bool packed)
    {
        ArgumentNullException.ThrowIfNull(file);
        var data = packed ? PackedFile.Unpack(file, PackedFile.SpriteBankMagic) : file;
        if (data.Length < NoriHeaderSize + GawiHeaderSize || Int(data, 0) != NoriSignature || Int(data, NoriHeaderSize) != GawiSignature)
        {
            throw new InvalidDataException("Not a NORI sprite file.");
        }
        var animationCount = Int(data, 0x1C);
        var flags = Int(data, NoriHeaderSize + 16);
        var imageCount = Int(data, NoriHeaderSize + 36);
        var table = NoriHeaderSize + GawiHeaderSize;
        if ((flags & 1) != 0)
        {
            if (Int(data, table) != PaletteSignature) throw new InvalidDataException("NORI palette header missing.");
            table += 32 + 768 + Int(data, table + 0x18) * 8;
        }
        var cursor = table + imageCount * 4;
        for (var i = 0; i < imageCount; i++)
        {
            var subImages = Int(data, cursor);
            cursor += 4;
            for (var s = 0; s < subImages; s++) cursor += 24 + Int(data, cursor);
        }
        var animationTable = cursor;
        var animationBase = animationTable + animationCount * 4;
        var korean = CodePagesEncodingProvider.Instance.GetEncoding(949)!;
        var animations = new List<SpriteAnimation>(animationCount);
        for (var i = 0; i < animationCount; i++)
        {
            var start = animationBase + Int(data, animationTable + i * 4);
            var raw = data.AsSpan(start, 32);
            var end = raw.IndexOf((byte)0);
            var name = korean.GetString(end < 0 ? raw : raw[..end]);
            var frames = Int(data, start + 32);
            var parts = new List<SpritePart>();
            if (frames > 0)
            {
                var frameTable = start + 36;
                var frame = frameTable + frames * 4 + Int(data, frameTable);
                var layers = Int(data, frame + 4);
                for (var l = 0; l < layers && l < 256; l++)
                {
                    var p = frame + 8 + l * PartBytes;
                    parts.Add(new SpritePart(Int(data, p), Int(data, p + 4), Int(data, p + 8), Int(data, p + 16), Int(data, p + 20), Int(data, p + 24)));
                }
            }
            animations.Add(new SpriteAnimation { Name = name, FrameCount = frames, FirstFrame = parts });
        }
        return new SpriteBank(NriFile.Parse(data), imageCount, animations);
    }

    public SpriteFrame? Compose(SpriteAnimation animation)
    {
        ArgumentNullException.ThrowIfNull(animation);
        var parts = new List<(ClientPicture Picture, SpritePart Part)>();
        foreach (var part in animation.FirstFrame)
        {
            if (Image(part.Image) is { } picture) parts.Add((picture, part));
        }
        if (parts.Count == 0) return null;
        var left = parts.Min(p => p.Part.X);
        var top = parts.Min(p => p.Part.Y);
        var width = parts.Max(p => p.Part.X + p.Picture.Width) - left;
        var height = parts.Max(p => p.Part.Y + p.Picture.Height) - top;
        if (width is < 1 or > 2048 || height is < 1 or > 2048) return null;
        var canvas = new byte[width * height * 4];
        foreach (var (picture, part) in parts)
        {
            MapComposer.Blit(canvas, width, height, picture, part.X - left, part.Y - top, (part.Flags & 1) != 0, (part.Flags & 2) != 0);
        }
        return new SpriteFrame(new ClientPicture(width, height, canvas), -left, -top);
    }

    public SpriteAnimation? FindStanding()
    {
        const string standing = "\uC11C\uC788\uAE30";
        var front = Animations.FirstOrDefault(a => a.Name == standing + "_\uC544\uB798");
        return front ?? Animations.FirstOrDefault(a => a.Name.StartsWith(standing, StringComparison.Ordinal)) ?? (Animations.Count > 0 ? Animations[0] : null);
    }

    public SpriteBounds? Bounds(SpriteAnimation animation)
    {
        ArgumentNullException.ThrowIfNull(animation);
        var left = int.MaxValue;
        var top = int.MaxValue;
        var right = int.MinValue;
        var bottom = int.MinValue;
        foreach (var part in animation.FirstFrame)
        {
            if (Image(part.Image) is not { } picture) continue;
            left = Math.Min(left, part.X);
            top = Math.Min(top, part.Y);
            right = Math.Max(right, part.X + picture.Width);
            bottom = Math.Max(bottom, part.Y + picture.Height);
        }
        return left == int.MaxValue ? null : new SpriteBounds(left, top, right, bottom);
    }

    public SpriteAnimation? Find(string name) => _byName.TryGetValue(name, out var animation) ? animation : null;

    public ClientPicture? Image(int index)
    {
        if ((uint)index >= (uint)_decoded.Length) return null;
        lock (_gate)
        {
            if (_decoded[index] is { } known) return known;
            try
            {
                return _decoded[index] = _images.ReadImage(index);
            }
            catch (InvalidDataException)
            {
                return null;
            }
        }
    }

    private static int Int(byte[] data, int at) => BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(at, 4));
}
