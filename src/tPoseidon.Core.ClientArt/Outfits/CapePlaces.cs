using System.Buffers.Binary;

namespace tPoseidon.Core.ClientArt.Outfits;

public sealed record PlacedBody(NriFile Sprite, PivotTable Places);

public static class CapePlaces
{
    public const int MostRecords = 3900;
    private const uint HatKey = 4000;
    private const int HeaderSize = 0x20;
    private const int NameSize = 0x20;
    private const int WideKeyVersion = 0x12F;

    public static int? BodyWithCapes(int characterType) => OutfitRules.TierOf(characterType) == 1 ? OutfitRules.TypeOf(OutfitRules.SpeciesOf(characterType), 2) : null;

    public static IReadOnlyList<PivotEntry> Fit(uint key, PlacedBody from, PlacedBody to)
    {
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(to);
        var capes = from.Places.Entries(key).ToLookup(entry => (entry.BodyAnimation, entry.BodyFrame));
        if (capes.Count == 0) return [];
        var names = Named(from.Sprite);
        var here = Hats(to.Places);
        var there = Hats(from.Places);
        var fitted = new List<PivotEntry>();
        for (var animation = 0; animation < to.Sprite.Animations.Count; animation++)
        {
            if (!names.TryGetValue(to.Sprite.Animations[animation].Name, out var source)) continue;
            var shown = from.Sprite.Animations[source].Frames.Count;
            for (var frame = 0; frame < to.Sprite.Animations[animation].Frames.Count && shown > 0; frame++)
            {
                var twin = (source, Math.Min(frame, shown - 1));
                var (x, y) = here.TryGetValue((animation, frame), out var own) && there.TryGetValue(twin, out var other) ? (own.X - other.X, own.Y - other.Y) : (0, 0);
                fitted.AddRange(capes[twin].Select(cape => cape with { X = cape.X + x, Y = cape.Y + y, BodyAnimation = animation, BodyFrame = frame }));
            }
        }

        return fitted;
    }

    public static byte[] Append(byte[] file, IReadOnlyCollection<uint> keys, PlacedBody from, PlacedBody to)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(keys);
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(to);
        if (file.Length < HeaderSize + 8 || BinaryPrimitives.ReadInt32LittleEndian(file) != WideKeyVersion) throw new InvalidDataException("This placement file cannot take new entries.");
        var end = PivotTable.RecordsEnd(file);
        var records = new MemoryStream();
        var aliases = new MemoryStream();
        var (added, named) = (0, 0);
        var written = new List<(IReadOnlyList<PivotEntry> Entries, uint Key)>();
        foreach (var key in keys.Distinct().Order())
        {
            if (to.Places.Knows(key) || Fit(key, from, to) is not { Count: > 0 and <= ushort.MaxValue } entries) continue;
            if (written.Find(item => item.Entries.SequenceEqual(entries)) is { Entries: not null } same)
            {
                Head(aliases, key, 0);
                Number(aliases, same.Key);
                named++;
                continue;
            }

            Head(records, key, (ushort)entries.Count);
            foreach (var entry in entries) entry.Write(records);
            written.Add((entries, key));
            added++;
        }

        if (to.Places.Records + added + named > MostRecords) throw new InvalidDataException("The placement file is full.");
        var result = new MemoryStream();
        result.Write(file, 0, HeaderSize);
        Number(result, BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(HeaderSize)) + (uint)named);
        Number(result, BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(HeaderSize + 4)) + (uint)added);
        result.Write(file, HeaderSize + 8, end - HeaderSize - 8);
        records.WriteTo(result);
        result.Write(file, end, file.Length - end);
        aliases.WriteTo(result);
        return result.ToArray();
    }

    private static Dictionary<string, int> Named(NriFile sprite)
    {
        var names = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var index = 0; index < sprite.Animations.Count; index++) names.TryAdd(sprite.Animations[index].Name, index);
        return names;
    }

    private static Dictionary<(int, int), PivotEntry> Hats(PivotTable places)
    {
        var hats = new Dictionary<(int, int), PivotEntry>();
        foreach (var entry in places.Entries(HatKey)) hats.TryAdd((entry.BodyAnimation, entry.BodyFrame), entry);
        return hats;
    }

    private static void Head(MemoryStream stream, uint key, ushort count)
    {
        Number(stream, key);
        Span<byte> number = stackalloc byte[2];
        BinaryPrimitives.WriteUInt16LittleEndian(number, count);
        stream.Write(number);
        stream.Write(new byte[NameSize]);
    }

    private static void Number(MemoryStream stream, uint value)
    {
        Span<byte> number = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(number, value);
        stream.Write(number);
    }
}
