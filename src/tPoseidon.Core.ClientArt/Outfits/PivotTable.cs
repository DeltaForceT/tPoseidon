using System.Buffers.Binary;

namespace tPoseidon.Core.ClientArt.Outfits;

public sealed record PivotEntry(int X, int Y, int BodyAnimation, int BodyFrame, int RotationDegrees, int ScaleXPercent, int ScaleYPercent, int Depth, int EquipAnimation, int EquipFrame)
{
    public const int Size = 16;
    public const int BodyDepth = 100;
    private const int RotationUnitsPerDegree = 5;

    public bool BehindBody => Depth < BodyDepth;

    public int Rest { get; init; }

    internal void Write(Stream stream)
    {
        Span<byte> record = stackalloc byte[Size];
        BinaryPrimitives.WriteInt16LittleEndian(record, (short)X);
        BinaryPrimitives.WriteInt16LittleEndian(record[2..], (short)Y);
        record[4] = (byte)BodyAnimation;
        record[5] = (byte)BodyFrame;
        BinaryPrimitives.WriteInt16LittleEndian(record[6..], (short)RawRotation);
        record[8] = (byte)ScaleXPercent;
        record[9] = (byte)ScaleYPercent;
        record[10] = (byte)Depth;
        record[11] = (byte)EquipAnimation;
        BinaryPrimitives.WriteInt32LittleEndian(record[12..], Rest);
        stream.Write(record);
    }

    public int RawRotation { get; init; }

    internal static PivotEntry Read(ReadOnlySpan<byte> record) => new(
        BinaryPrimitives.ReadInt16LittleEndian(record),
        BinaryPrimitives.ReadInt16LittleEndian(record[2..]),
        record[4],
        record[5],
        BinaryPrimitives.ReadInt16LittleEndian(record[6..]) / RotationUnitsPerDegree,
        record[8],
        record[9],
        record[10],
        record[11],
        record[12])
    {
        Rest = BinaryPrimitives.ReadInt32LittleEndian(record[12..]),
        RawRotation = BinaryPrimitives.ReadInt16LittleEndian(record[6..]),
    };
}

public sealed class PivotTable
{
    private const int DrillSubType = 6;
    private const uint DrillKey = 8000;
    private const int LayersPerPiece = 2;
    private const int OldKeyVersion = 0xCA;
    private const int WideKeyVersion = 0x12F;
    private const int SkippedVersion = 0x65;
    private const int HeaderSize = 0x20;
    private const int NameSize = 0x20;
    private const uint EarAliasFirst = 0x1AFC;
    private const uint EarAliasLast = 0x1B03;
    private const uint TailAliasFirst = 0x1B2E;
    private const uint TailAliasLast = 0x1B35;
    private const uint AliasShift = 8;

    private readonly Dictionary<uint, PivotEntry[]> _records = [];
    private readonly HashSet<uint> _fitted = [];

    public int Count => _records.Count;

    public int Records { get; private set; }

    public IEnumerable<uint> Keys => _records.Keys;

    public bool Knows(uint key) => _records.ContainsKey(key);

    public IReadOnlyList<PivotEntry> Entries(uint key) => _records.GetValueOrDefault(key) ?? [];

    public bool IsFitted(uint key) => _fitted.Contains(key);

    internal void Place(uint key, IReadOnlyList<PivotEntry> entries)
    {
        if (entries.Count > 0 && _records.TryAdd(key, [.. entries])) _fitted.Add(key);
    }

    internal static int RecordsEnd(byte[] file)
    {
        var version = BinaryPrimitives.ReadInt32LittleEndian(file);
        var records = BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(HeaderSize + sizeof(int)));
        var at = HeaderSize + 2 * sizeof(int);
        for (var index = 0; index < records; index++)
        {
            Key(file, version, ref at);
            var count = Short(file, ref at);
            at += NameSize + count * PivotEntry.Size;
            Require(file, at, 0);
        }

        return at;
    }

    public bool Holds(uint key) => _records.TryGetValue(key, out var entries) && entries.Length > 0;

    public void Add(byte[] file)
    {
        ArgumentNullException.ThrowIfNull(file);
        if (file.Length < HeaderSize + 2 * sizeof(int)) throw new InvalidDataException("A placement file needs its header.");
        var version = BinaryPrimitives.ReadInt32LittleEndian(file);
        if (version == SkippedVersion) return;
        if (version is not (OldKeyVersion or WideKeyVersion)) throw new InvalidDataException($"Placement file version {version} is not known.");
        var aliases = BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(HeaderSize));
        var records = BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(HeaderSize + sizeof(int)));
        if (aliases < 0 || records < 0) throw new InvalidDataException("A placement file holds a negative count.");
        Records += aliases + records;
        var at = HeaderSize + 2 * sizeof(int);
        for (var index = 0; index < records; index++)
        {
            var key = Key(file, version, ref at);
            var count = Short(file, ref at);
            at += NameSize;
            Require(file, at, count * PivotEntry.Size);
            var entries = new PivotEntry[count];
            for (var entry = 0; entry < count; entry++, at += PivotEntry.Size) entries[entry] = PivotEntry.Read(file.AsSpan(at, PivotEntry.Size));
            _records.TryAdd(key, entries);
        }

        for (var index = 0; index < aliases; index++)
        {
            var key = Reserved(Key(file, version, ref at));
            at += sizeof(ushort) + NameSize;
            Require(file, at, sizeof(uint));
            var target = BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(at));
            at += sizeof(uint);
            if (_records.TryGetValue(target, out var shared)) _records[key] = shared;
            else _records.TryAdd(key, []);
        }
    }

    public IReadOnlyList<PivotEntry> Match(uint key, int subType, int bodyAnimation, int bodyFrame) =>
        _records.TryGetValue(subType == DrillSubType ? DrillKey : key, out var entries)
            ? entries.Where(entry => entry.BodyAnimation == bodyAnimation && entry.BodyFrame == bodyFrame).Take(LayersPerPiece).ToList()
            : [];

    private static uint Reserved(uint key) => key is >= EarAliasFirst and <= EarAliasLast or >= TailAliasFirst and <= TailAliasLast ? key - AliasShift : key;

    private static uint Key(byte[] file, int version, ref int at)
    {
        if (version == OldKeyVersion) return (uint)Short(file, ref at);
        Require(file, at, sizeof(uint));
        var key = BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(at));
        at += sizeof(uint);
        return key;
    }

    private static int Short(byte[] file, ref int at)
    {
        Require(file, at, sizeof(ushort));
        var value = BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(at));
        at += sizeof(ushort);
        return value;
    }

    private static void Require(byte[] file, int at, long length)
    {
        if (at < 0 || at + length > file.Length) throw new InvalidDataException("A placement record runs past the file.");
    }
}
