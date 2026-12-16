using System.Buffers.Binary;
using System.Globalization;
using System.Text.Json;

namespace tPoseidon.Core.Translator;

public sealed record CodeSite(uint Va, byte?[] Pattern, int Mul = 1, int Add = 0)
{
    public int Raw(int value) => Mul * value + Add;

    public int Logical(int raw) => (raw - Add) / Mul;

    public bool Consistent(int raw) => (raw - Add) % Mul == 0;

    public (int Low, int High) Range()
    {
        var cap = ValueBytes == 1 ? 127 : 65535;
        var first = Logical(1);
        var last = Logical(cap);
        return (Math.Min(first, last), Math.Max(first, last));
    }

    public int ValueAt => Array.FindIndex(Pattern, item => item is null);

    public int ValueBytes => Pattern.Count(item => item is null);
}

public sealed record CodeValue(string Id, int Original, int Min, int Max, IReadOnlyList<CodeSite> Sites)
{
    public int Clamp(int value) => Math.Clamp(value, Math.Max(Min, Sites.Max(site => site.Range().Low)), Math.Min(Max, Sites.Min(site => site.Range().High)));
}

public static class ClientCode
{
    public const string File = "Trickster.bin";

    private static readonly Lazy<IReadOnlyList<CodeValue>> ShippedValues = new(Parse);

    public static IReadOnlyList<CodeValue> Shipped() => ShippedValues.Value;

    public static CodeValue? Find(string id) => Shipped().FirstOrDefault(value => string.Equals(value.Id, id, StringComparison.Ordinal));

    public static IReadOnlyList<CodeValue> Parse(Stream stream)
    {
        using var document = JsonDocument.Parse(stream);
        return
        [
            .. document.RootElement.EnumerateArray().Select(item => new CodeValue(
                item.GetProperty("id").GetString()!,
                item.GetProperty("original").GetInt32(),
                item.GetProperty("min").GetInt32(),
                item.GetProperty("max").GetInt32(),
                [.. item.GetProperty("sites").EnumerateArray().Select(site => new CodeSite(
                    uint.Parse(site.GetProperty("va").GetString()![2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture),
                    ParsePattern(site.GetProperty("pattern").GetString()!),
                    site.TryGetProperty("mul", out var mul) ? mul.GetInt32() : 1,
                    site.TryGetProperty("add", out var add) ? add.GetInt32() : 0))])),
        ];
    }

    public static int FileOffset(byte[] executable, uint va)
    {
        return FileOffset(executable.AsSpan(), va);
    }

    private static int FileOffset(ReadOnlySpan<byte> executable, uint va)
    {
        if (executable.Length < 0x100 || executable[0] != (byte)'M' || executable[1] != (byte)'Z')
        {
            return -1;
        }

        var header = (int)BinaryPrimitives.ReadUInt32LittleEndian(executable[0x3C..]);
        if (header < 0 || header + 0x18 > executable.Length || BinaryPrimitives.ReadUInt32LittleEndian(executable[header..]) != 0x00004550)
        {
            return -1;
        }

        var sections = BinaryPrimitives.ReadUInt16LittleEndian(executable[(header + 6)..]);
        var optional = BinaryPrimitives.ReadUInt16LittleEndian(executable[(header + 20)..]);
        var optionalAt = header + 24;
        if (optionalAt + 32 > executable.Length || BinaryPrimitives.ReadUInt16LittleEndian(executable[optionalAt..]) != 0x10B)
        {
            return -1;
        }

        var imageBase = BinaryPrimitives.ReadUInt32LittleEndian(executable[(optionalAt + 28)..]);
        if (va < imageBase)
        {
            return -1;
        }

        var rva = va - imageBase;
        var table = optionalAt + optional;
        for (var index = 0; index < sections; index++)
        {
            var at = table + index * 40;
            if (at + 40 > executable.Length)
            {
                return -1;
            }

            var virtualSize = BinaryPrimitives.ReadUInt32LittleEndian(executable[(at + 8)..]);
            var virtualAddress = BinaryPrimitives.ReadUInt32LittleEndian(executable[(at + 12)..]);
            var rawSize = BinaryPrimitives.ReadUInt32LittleEndian(executable[(at + 16)..]);
            var rawAt = BinaryPrimitives.ReadUInt32LittleEndian(executable[(at + 20)..]);
            if (rva >= virtualAddress && rva < virtualAddress + Math.Min(virtualSize == 0 ? rawSize : virtualSize, rawSize))
            {
                return (int)(rawAt + (rva - virtualAddress));
            }
        }

        return -1;
    }

    public static bool Recognises(byte[] executable, IReadOnlyList<CodeValue>? values = null) =>
        (values ?? Shipped()).All(value => value.Sites.All(site => Locate(executable, site) >= 0));

    public static int Locate(byte[] executable, CodeSite site)
    {
        ArgumentNullException.ThrowIfNull(site);
        var offset = FileOffset(executable, site.Va);
        if (offset < 0 || offset + site.Pattern.Length > executable.Length)
        {
            return -1;
        }

        for (var index = 0; index < site.Pattern.Length; index++)
        {
            if (site.Pattern[index] is { } expected && executable[offset + index] != expected)
            {
                return -1;
            }
        }

        return offset;
    }

    public static int ReadRaw(byte[] executable, CodeSite site)
    {
        var offset = Locate(executable, site);
        if (offset < 0)
        {
            return -1;
        }

        var at = offset + site.ValueAt;
        return site.ValueBytes switch
        {
            1 => executable[at],
            2 => BinaryPrimitives.ReadUInt16LittleEndian(executable.AsSpan(at)),
            _ => (int)BinaryPrimitives.ReadUInt32LittleEndian(executable.AsSpan(at)),
        };
    }

    public static IReadOnlyDictionary<string, int> ReadAll(byte[] executable, IReadOnlyList<CodeValue>? values = null)
    {
        var result = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var value in values ?? Shipped())
        {
            var raws = value.Sites.Select(site => (Site: site, Raw: ReadRaw(executable, site))).ToList();
            if (raws.All(item => item.Raw >= 0 && item.Site.Consistent(item.Raw)) && raws.Select(item => item.Site.Logical(item.Raw)).Distinct().Count() == 1)
            {
                result[value.Id] = raws[0].Site.Logical(raws[0].Raw);
            }
        }

        return result;
    }

    public static int Sync(string executablePath, IReadOnlyDictionary<string, int> edits, string backupSuffix, IReadOnlyList<CodeValue>? values = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(executablePath);
        ArgumentNullException.ThrowIfNull(edits);
        if (!System.IO.File.Exists(executablePath))
        {
            if (edits.Count == 0)
            {
                return 0;
            }

            throw new TranslatorException(TranslatorMessages.CodeNotRecognised, executablePath);
        }

        var bytes = System.IO.File.ReadAllBytes(executablePath);
        var writes = new List<(int Offset, int Bytes, int Value)>();
        foreach (var value in values ?? Shipped())
        {
            var logical = edits.TryGetValue(value.Id, out var edit) ? value.Clamp(edit) : value.Original;
            var asked = edits.ContainsKey(value.Id);
            foreach (var site in value.Sites)
            {
                var offset = Locate(bytes, site);
                if (offset < 0)
                {
                    if (asked)
                    {
                        throw new TranslatorException(TranslatorMessages.CodeNotRecognised, Path.GetFileName(executablePath));
                    }

                    continue;
                }

                var wanted = site.Raw(logical);
                if (ReadRaw(bytes, site) != wanted)
                {
                    writes.Add((offset + site.ValueAt, site.ValueBytes, wanted));
                }
            }
        }

        if (writes.Count == 0)
        {
            return 0;
        }

        foreach (var (offset, count, value) in writes)
        {
            var field = BitConverter.GetBytes((uint)value);
            Array.Copy(field, 0, bytes, offset, count);
        }

        try
        {
            var backup = executablePath + backupSuffix;
            if (!System.IO.File.Exists(backup))
            {
                System.IO.File.Copy(executablePath, backup);
            }

            System.IO.File.WriteAllBytes(executablePath, bytes);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new TranslatorException(TranslatorMessages.WriteFailed, executablePath, ex.Message);
        }

        return writes.Count;
    }

    private static byte?[] ParsePattern(string text) =>
        [.. text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(token => token == "??" ? (byte?)null : byte.Parse(token, NumberStyles.HexNumber, CultureInfo.InvariantCulture))];

    private static IReadOnlyList<CodeValue> Parse()
    {
        using var stream = typeof(ClientCode).Assembly.GetManifestResourceStream("ClientCode.json")!;
        return Parse(stream);
    }
}
