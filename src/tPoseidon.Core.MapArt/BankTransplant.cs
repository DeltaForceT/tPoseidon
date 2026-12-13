using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace tPoseidon.Core.MapArt;

public sealed record BankTransplantRecipe(int MapId, string Base, string Donor, string Animation)
{
    public const string Format = "tposeidon-bac-transplant";
    public const string Version = "1";

    public string ToJson()
    {
        var root = new JsonObject
        {
            ["format"] = Format,
            ["recipeVersion"] = Version,
            ["mapId"] = MapId,
            ["base"] = Base,
            ["donor"] = Donor,
            ["animation"] = Animation,
        };
        return root.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
    }

    public static BankTransplantRecipe? Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || root.GetProperty("format").GetString() != Format || root.GetProperty("recipeVersion").GetString() != Version) return null;
            return new BankTransplantRecipe(root.GetProperty("mapId").GetInt32(), root.GetProperty("base").GetString() ?? string.Empty, root.GetProperty("donor").GetString() ?? string.Empty, root.GetProperty("animation").GetString() ?? string.Empty);
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return null;
        }
    }

    public byte[] Apply(byte[] basePacked, byte[] donorPacked) => BankTransplant.AddAnimation(basePacked, donorPacked, Animation);
}

public static class BankTransplant
{
    private const int NoriSignature = 0x49524F4E;
    private const int GawiSignature = 0x49574147;
    private const int NoriHeaderSize = 40;
    private const int GawiHeaderSize = 44;
    private const int AnimationCountOffset = 0x1C;
    private const int AnimationSectionOffset = 0x20;
    private const int FileSizeOffset = 0x24;
    private const int BitsOffset = NoriHeaderSize + 8;
    private const int CompressedOffset = NoriHeaderSize + 12;
    private const int FlagsOffset = NoriHeaderSize + 16;
    private const int ImageCountOffset = NoriHeaderSize + 36;
    private const int ImageSectionOffset = NoriHeaderSize + 40;
    private const int NameBytes = 32;
    private const int PartBytes = 28;
    private const int MaxLayers = 256;

    public static byte[] AddAnimation(byte[] targetPacked, byte[] donorPacked, string animationName)
    {
        ArgumentNullException.ThrowIfNull(targetPacked);
        ArgumentNullException.ThrowIfNull(donorPacked);
        ArgumentException.ThrowIfNullOrEmpty(animationName);
        var wasPacked = targetPacked.Length >= PackedFile.HeaderBytes && BinaryPrimitives.ReadUInt32LittleEndian(targetPacked) == PackedFile.SpriteBankMagic;
        var result = AddAnimationUnpacked(PackedFile.Unpack(targetPacked, PackedFile.SpriteBankMagic), PackedFile.Unpack(donorPacked, PackedFile.SpriteBankMagic), animationName);
        return wasPacked ? Pack(result) : result;
    }

    public static byte[] Pack(byte[] unpacked)
    {
        ArgumentNullException.ThrowIfNull(unpacked);
        using var compressed = new MemoryStream();
        using (var zlib = new System.IO.Compression.ZLibStream(compressed, System.IO.Compression.CompressionLevel.Fastest, true))
        {
            zlib.Write(unpacked, 0, unpacked.Length);
        }

        var body = compressed.ToArray();
        var file = new byte[PackedFile.HeaderBytes + body.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(file, PackedFile.SpriteBankMagic);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(4), (uint)unpacked.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(8), (uint)body.Length);
        body.CopyTo(file, PackedFile.HeaderBytes);
        return file;
    }

    public static bool HasAnimation(byte[] bank, string animationName)
    {
        ArgumentNullException.ThrowIfNull(bank);
        return Read(PackedFile.Unpack(bank, PackedFile.SpriteBankMagic)).Animations.Any(item => item.Name == animationName);
    }

    public static byte[] AddAnimationUnpacked(byte[] target, byte[] donor, string animationName)
    {
        var to = Read(target);
        var from = Read(donor);
        if (to.Bits != from.Bits || to.Compressed != from.Compressed || to.Flags != 0 || from.Flags != 0)
        {
            throw new InvalidDataException("The two sprite banks do not store their pictures the same way.");
        }

        if (to.Animations.Any(item => item.Name == animationName)) throw new InvalidDataException("The target bank already holds an animation with that name.");
        var source = from.Animations.FirstOrDefault(item => item.Name == animationName) ?? throw new InvalidDataException("The donor bank has no animation with that name.");
        var used = new SortedSet<int>();
        foreach (var part in Parts(source.Bytes)) used.Add(BinaryPrimitives.ReadInt32LittleEndian(source.Bytes.AsSpan(part, 4)));
        var map = new Dictionary<int, int>();
        var newBlocks = new List<byte[]>();
        foreach (var index in used)
        {
            if (index < 0 || index >= from.Blocks.Count) continue;
            map[index] = to.Blocks.Count + newBlocks.Count;
            newBlocks.Add(from.Blocks[index]);
        }

        var blob = (byte[])source.Bytes.Clone();
        foreach (var part in Parts(blob))
        {
            var index = BinaryPrimitives.ReadInt32LittleEndian(blob.AsSpan(part, 4));
            if (map.TryGetValue(index, out var moved)) BinaryPrimitives.WriteInt32LittleEndian(blob.AsSpan(part, 4), moved);
        }

        return Write(to, newBlocks, blob);
    }

    private static byte[] Write(RawBank to, List<byte[]> newBlocks, byte[] blob)
    {
        var imageCount = to.Blocks.Count + newBlocks.Count;
        var tableBytes = imageCount * 4;
        var blockBytes = to.Blocks.Sum(item => item.Length) + newBlocks.Sum(item => item.Length);
        var animationCount = to.Animations.Count + 1;
        var animationData = to.AnimationData.Length + blob.Length;
        var total = NoriHeaderSize + GawiHeaderSize + tableBytes + blockBytes + animationCount * 4 + animationData;
        var output = new byte[total];
        Array.Copy(to.Header, output, NoriHeaderSize + GawiHeaderSize);
        var at = NoriHeaderSize + GawiHeaderSize;
        var offset = 0;
        foreach (var block in to.Blocks.Concat(newBlocks))
        {
            BinaryPrimitives.WriteInt32LittleEndian(output.AsSpan(at, 4), offset);
            at += 4;
            offset += block.Length;
        }

        foreach (var block in to.Blocks.Concat(newBlocks))
        {
            block.CopyTo(output, at);
            at += block.Length;
        }

        var animationTable = at;
        foreach (var start in to.AnimationStarts.Append(to.AnimationData.Length))
        {
            BinaryPrimitives.WriteInt32LittleEndian(output.AsSpan(at, 4), start);
            at += 4;
        }

        to.AnimationData.CopyTo(output, at);
        at += to.AnimationData.Length;
        blob.CopyTo(output, at);
        BinaryPrimitives.WriteInt32LittleEndian(output.AsSpan(AnimationCountOffset, 4), animationCount);
        BinaryPrimitives.WriteInt32LittleEndian(output.AsSpan(ImageCountOffset, 4), imageCount);
        BinaryPrimitives.WriteInt32LittleEndian(output.AsSpan(ImageSectionOffset, 4), animationTable - NoriHeaderSize);
        BinaryPrimitives.WriteInt32LittleEndian(output.AsSpan(AnimationSectionOffset, 4), total - animationTable + NoriHeaderSize);
        BinaryPrimitives.WriteInt32LittleEndian(output.AsSpan(FileSizeOffset, 4), total);
        return output;
    }

    private static IEnumerable<int> Parts(byte[] animation)
    {
        var frames = BinaryPrimitives.ReadInt32LittleEndian(animation.AsSpan(NameBytes, 4));
        var frameTable = NameBytes + 4;
        if (frames < 0 || frames > 100_000) yield break;
        for (var i = 0; i < frames; i++)
        {
            var frame = frameTable + frames * 4 + BinaryPrimitives.ReadInt32LittleEndian(animation.AsSpan(frameTable + i * 4, 4));
            var layers = BinaryPrimitives.ReadInt32LittleEndian(animation.AsSpan(frame + 4, 4));
            for (var layer = 0; layer < layers && layer < MaxLayers; layer++) yield return frame + 8 + layer * PartBytes;
        }
    }

    private static RawBank Read(byte[] data)
    {
        if (data.Length < NoriHeaderSize + GawiHeaderSize || Int(data, 0) != NoriSignature || Int(data, NoriHeaderSize) != GawiSignature) throw new InvalidDataException("Not a NORI sprite file.");
        var bits = Int(data, BitsOffset);
        var compressed = Int(data, CompressedOffset);
        var flags = Int(data, FlagsOffset);
        var imageCount = Int(data, ImageCountOffset);
        var animationCount = Int(data, AnimationCountOffset);
        if (flags != 0 || imageCount < 0 || animationCount < 0 || imageCount > data.Length / 4 || animationCount > data.Length / 4) throw new InvalidDataException("The sprite bank layout is not supported.");
        var cursor = NoriHeaderSize + GawiHeaderSize + imageCount * 4;
        var blocks = new List<byte[]>(imageCount);
        for (var i = 0; i < imageCount; i++)
        {
            var start = cursor;
            var subImages = Int(data, cursor);
            cursor += 4;
            for (var s = 0; s < subImages; s++) cursor += 24 + Int(data, cursor);
            if (cursor > data.Length) throw new InvalidDataException("The sprite bank ends inside an image.");
            blocks.Add(data.AsSpan(start, cursor - start).ToArray());
        }

        var table = cursor;
        var dataStart = table + animationCount * 4;
        if (dataStart > data.Length) throw new InvalidDataException("The sprite bank ends inside its animation table.");
        var starts = Enumerable.Range(0, animationCount).Select(i => Int(data, table + i * 4)).ToList();
        var animationData = data.AsSpan(dataStart).ToArray();
        var korean = CodePagesEncodingProvider.Instance.GetEncoding(949)!;
        var animations = new List<RawAnimation>(animationCount);
        for (var i = 0; i < animationCount; i++)
        {
            var end = i + 1 < animationCount ? starts[i + 1] : animationData.Length;
            if (starts[i] < 0 || end < starts[i] + NameBytes + 4 || end > animationData.Length) throw new InvalidDataException("An animation record lies outside the bank.");
            var raw = animationData.AsSpan(starts[i], NameBytes);
            var zero = raw.IndexOf((byte)0);
            animations.Add(new RawAnimation(korean.GetString(zero < 0 ? raw : raw[..zero]), animationData.AsSpan(starts[i], end - starts[i]).ToArray()));
        }

        return new RawBank(data.AsSpan(0, NoriHeaderSize + GawiHeaderSize).ToArray(), bits, compressed, flags, blocks, starts, animationData, animations);
    }

    private static int Int(byte[] data, int at) => BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(at, 4));

    private sealed record RawAnimation(string Name, byte[] Bytes);

    private sealed record RawBank(byte[] Header, int Bits, int Compressed, int Flags, List<byte[]> Blocks, List<int> AnimationStarts, byte[] AnimationData, List<RawAnimation> Animations);
}
