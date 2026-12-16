using System.Buffers.Binary;

namespace tPoseidon.Hosting;

public enum ClientTextState
{
    Unrecognised,
    Original,
    Patched,
}

public sealed record ClientTextEdit(int Offset, byte[] Original, byte[] Patched);

public sealed record ClientTextPlan(IReadOnlyList<ClientTextEdit> Edits);

public static class ClientTextPatch
{
    private const uint ImageBaseField = 52;
    private const int DllCharacteristicsField = 70;
    private const ushort DynamicBase = 0x0040;
    internal const uint CaveAddress = 0x45C930;
    private const int CaveLength = 0x80;
    private const uint ClientCodePage = 0x010FA310;
    private const uint IatMultiByteToWideChar = 0x00DAA230;
    private const uint IatWideCharToMultiByte = 0x00DAA23C;

    internal const string CaveOriginal =
        "558BEC83E4F881ECE00000005355565733C06A3C8BF9508D8C24BC00000051C644241C00668944241DE892E48A006A3C8D9424880000006A0052E881E48A0083" +
        "C4188D5424788D8424B4000000B90020000052C744247C3C00000089842488000000C784249000000001000000C78424940000000000000066898C24AC000000";

    internal static readonly (uint Address, string Original, string Patched)[] CodeEdits =
    [
        (0xC06957, "8B1D30A2DA00", "8B1D30C94500"),
        (0xBE39DD, "8B353CA2DA00", "8B3534C94500"),
        (0xC06D9A, "FF1538A3DA00", "FF1538C94500"),
        (0xC08255, "FF1538A3DA00", "FF1538C94500"),
        (0x77CBAF, "0000", "E404"),
        (
            0x815D8E,
            "B850A90F018D5002668B0883C0026685C975F58B353CA2DA006A006A006A002BC26A00D1F840506850A90F016A006A00FFD6",
            "8B2D10A30F01B850A90F010FB70883C00285C975F62D50A90F01D1F88B353CA2DA005151515150" + "6850A90F016A005590FFD6"),
        (0x815DC8, "EB068D9B00000000668B1183C1026685D275F5", "8B2D10A30F01668B1183C1026685D275F59090"),
        (0x815DF3, "6A00", "5590"),
    ];

    public static ClientTextState Inspect(ReadOnlySpan<byte> executable)
    {
        var edits = Edits(executable);
        if (edits is null)
        {
            return ClientTextState.Unrecognised;
        }

        var original = true;
        var patched = true;
        foreach (var edit in edits)
        {
            original &= IsOriginal(executable, edit);
            patched &= IsPatched(executable, edit);
        }

        return original ? ClientTextState.Original : patched ? ClientTextState.Patched : ClientTextState.Unrecognised;
    }

    public static ClientTextPlan? FindUnpatched(ReadOnlySpan<byte> executable) =>
        Inspect(executable) == ClientTextState.Original ? new ClientTextPlan(Edits(executable)!) : null;

    public static bool FindPatched(ReadOnlySpan<byte> executable) => Inspect(executable) == ClientTextState.Patched;

    public static void Write(Span<byte> executable, ClientTextPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        foreach (var edit in plan.Edits)
        {
            if (!IsOriginal(executable, edit))
            {
                throw new InvalidOperationException("The client program is not the one the text patch expects.");
            }
        }

        foreach (var edit in plan.Edits)
        {
            edit.Patched.CopyTo(executable.Slice(edit.Offset, edit.Patched.Length));
        }
    }

    public static IReadOnlyList<(int Start, int Length)> PatchedRanges(ReadOnlySpan<byte> executable) =>
        Edits(executable)?.Select(edit => (edit.Offset, edit.Patched.Length)).ToList() ?? [];

    private static bool IsOriginal(ReadOnlySpan<byte> executable, ClientTextEdit edit) =>
        executable.Slice(edit.Offset, edit.Original.Length).SequenceEqual(edit.Original);

    private static bool IsPatched(ReadOnlySpan<byte> executable, ClientTextEdit edit) =>
        executable.Slice(edit.Offset, edit.Patched.Length).SequenceEqual(edit.Patched);

    private static List<ClientTextEdit>? Edits(ReadOnlySpan<byte> executable)
    {
        var edits = new List<ClientTextEdit>();
        if (PeHeader(executable) is not { } pe)
        {
            return null;
        }

        var flags = pe + 24 + DllCharacteristicsField;
        if (flags + 2 > executable.Length)
        {
            return null;
        }

        var current = BinaryPrimitives.ReadUInt16LittleEndian(executable.Slice(flags, 2));
        var patchedFlags = (ushort)(current & ~DynamicBase);
        var originalFlags = (ushort)(current | DynamicBase);
        edits.Add(new ClientTextEdit(flags, Word(originalFlags), Word(patchedFlags)));

        var cave = Locate(executable, CaveAddress);
        if (cave is not { } caveOffset || caveOffset + CaveLength > executable.Length)
        {
            return null;
        }

        edits.Add(new ClientTextEdit(caveOffset, Convert.FromHexString(CaveOriginal), CavePatched()));
        foreach (var (address, original, patched) in CodeEdits)
        {
            var offset = Locate(executable, address);
            if (offset is not { } site)
            {
                return null;
            }

            var originalBytes = Convert.FromHexString(original);
            if (site + originalBytes.Length > executable.Length)
            {
                return null;
            }

            edits.Add(new ClientTextEdit(site, originalBytes, Convert.FromHexString(patched)));
        }

        return edits;
    }

    private static byte[] Word(ushort value)
    {
        var bytes = new byte[2];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes, value);
        return bytes;
    }

    private static byte[] CavePatched()
    {
        var cave = new List<byte>();
        foreach (var cell in new uint[] { CaveAddress + 0x10, CaveAddress + 0x30, CaveAddress + 0x50 })
        {
            cave.AddRange(Dword(cell));
        }

        cave.AddRange(Enumerable.Repeat(ClientCode.Padding, 4));
        cave.AddRange(Padded(Shim(IatMultiByteToWideChar), 32));
        cave.AddRange(Padded(Shim(IatWideCharToMultiByte), 32));
        cave.AddRange(Padded(DbcsShim(), 48));
        return [.. cave];
    }

    private static byte[] Shim(uint iat)
    {
        var code = new List<byte>(Convert.FromHexString("8B44240485C07509A1"));
        code.AddRange(Dword(ClientCodePage));
        code.AddRange(Convert.FromHexString("89442404FF25"));
        code.AddRange(Dword(iat));
        return [.. code];
    }

    private static byte[] DbcsShim()
    {
        var code = new List<byte>(Convert.FromHexString("FF742404FF35"));
        code.AddRange(Dword(ClientCodePage));
        code.AddRange(Convert.FromHexString("FF15"));
        code.AddRange(Dword(0x00DAA360));
        code.AddRange(Convert.FromHexString("C20400"));
        return [.. code];
    }

    private static IEnumerable<byte> Padded(byte[] code, int length) =>
        code.Concat(Enumerable.Repeat(ClientCode.Padding, length - code.Length));

    private static byte[] Dword(uint value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, value);
        return bytes;
    }

    private static int? PeHeader(ReadOnlySpan<byte> executable)
    {
        if (executable.Length < 0x40 || executable[0] != 'M' || executable[1] != 'Z')
        {
            return null;
        }

        var pe = BinaryPrimitives.ReadInt32LittleEndian(executable.Slice(0x3C, 4));
        if (pe < 0x40 || pe + 24 + 96 > executable.Length || executable[pe] != 'P' || executable[pe + 1] != 'E' || executable[pe + 2] != 0 || executable[pe + 3] != 0)
        {
            return null;
        }

        return pe;
    }

    private static int? Locate(ReadOnlySpan<byte> executable, uint address)
    {
        if (PeHeader(executable) is not { } pe)
        {
            return null;
        }

        var sections = BinaryPrimitives.ReadUInt16LittleEndian(executable.Slice(pe + 6, 2));
        var optionalSize = BinaryPrimitives.ReadUInt16LittleEndian(executable.Slice(pe + 20, 2));
        var baseAddress = BinaryPrimitives.ReadUInt32LittleEndian(executable.Slice(pe + (int)ImageBaseField, 4));
        for (var i = 0; i < sections; i++)
        {
            var header = pe + 24 + optionalSize + 40 * i;
            if (header + 40 > executable.Length)
            {
                return null;
            }

            var rawSize = BinaryPrimitives.ReadUInt32LittleEndian(executable.Slice(header + 16, 4));
            var rawStart = BinaryPrimitives.ReadUInt32LittleEndian(executable.Slice(header + 20, 4));
            var virtualStart = BinaryPrimitives.ReadUInt32LittleEndian(executable.Slice(header + 12, 4));
            var relative = (long)address - baseAddress - virtualStart;
            if (relative >= 0 && relative < rawSize)
            {
                var offset = relative + rawStart;
                return offset < executable.Length ? (int)offset : null;
            }
        }

        return null;
    }
}
