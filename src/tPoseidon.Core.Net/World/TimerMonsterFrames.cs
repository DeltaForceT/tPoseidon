using System.Globalization;
using System.Text;

namespace tPoseidon.Core.Net.World;

public readonly record struct TimerMonsterNoticeFrame(uint Zone, byte Kind);

public readonly record struct TimerMonsterModify(bool Incoming, ushort TimerId, string Field, int Value);

public static class TimerMonsterFrames
{
    public const ushort Removed = 0x0502;
    public const ushort Notice = 0x15DB;
    public const ushort Modify = 0x15DA;
    public const uint ClientAllRegion = 0x324;
    public const string Command = "timermonmodi";
    public const string IncomingToken = "in";
    public const char TokenSeparator = '/';
    public const string Usage = "[(in|out)/timerID/(y|m|d|h|min|daily|dow)/change time]";

    public static byte[] RemovedFor(IReadOnlyList<ushort> entityIds)
    {
        ArgumentNullException.ThrowIfNull(entityIds);
        var w = new PacketWriter(2 + entityIds.Count * 4);
        w.WriteUInt16((ushort)entityIds.Count);
        foreach (var id in entityIds) w.WriteUInt32(id);
        return w.ToArray();
    }

    public static IReadOnlyList<uint> ReadRemoved(ReadOnlySpan<byte> body)
    {
        var r = new PacketReader(body);
        var count = r.ReadUInt16();
        var ids = new List<uint>(count);
        for (var i = 0; i < count; i++) ids.Add(r.ReadUInt32());
        return ids;
    }

    public static byte[] NoticeFor(uint zone, byte kind)
    {
        var w = new PacketWriter(5);
        w.WriteUInt32(zone);
        w.WriteByte(kind);
        return w.ToArray();
    }

    public static TimerMonsterNoticeFrame ReadNotice(ReadOnlySpan<byte> body)
    {
        var r = new PacketReader(body);
        return new TimerMonsterNoticeFrame(r.ReadUInt32(), r.ReadByte());
    }

    public static byte[] ModifyFor(bool incoming, ushort timerId, string field, string value, Encoding text)
    {
        ArgumentNullException.ThrowIfNull(field);
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(text);
        var w = new PacketWriter(8 + field.Length + value.Length);
        w.WriteByte(incoming ? (byte)1 : (byte)0);
        w.WriteUInt16(timerId);
        w.WriteNulTerminated(field, text);
        w.WriteNulTerminated(value, text);
        return w.ToArray();
    }

    public static TimerMonsterModify ReadModify(ReadOnlySpan<byte> body, Encoding text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var r = new PacketReader(body);
        var incoming = r.ReadByte() != 0;
        var timerId = r.ReadUInt16();
        var field = r.ReadNulTerminated(text);
        return new TimerMonsterModify(incoming, timerId, field, ParseInteger(r.ReadNulTerminated(text)));
    }

    public static bool TryOperatorCommand(string line, Encoding text, out byte[] body)
    {
        ArgumentNullException.ThrowIfNull(line);
        ArgumentNullException.ThrowIfNull(text);
        body = [];
        var trimmed = line.Trim();
        var split = trimmed.IndexOfAny([' ', '\t']);
        var word = split < 0 ? trimmed : trimmed[..split];
        if (!string.Equals(word, Command, StringComparison.Ordinal)) return false;
        var arguments = split < 0 ? string.Empty : trimmed[(split + 1)..].TrimStart();
        var tokens = arguments.Split(TokenSeparator);
        string Token(int index) => index < tokens.Length ? tokens[index] : string.Empty;
        body = ModifyFor(Token(0) == IncomingToken, (ushort)ParseInteger(Token(1)), Token(2), Token(3), text);
        return true;
    }

    public static int ParseInteger(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var text = value.TrimStart();
        var end = 0;
        if (end < text.Length && text[end] is '+' or '-') end++;
        while (end < text.Length && char.IsAsciiDigit(text[end])) end++;
        return int.TryParse(text.AsSpan(0, end), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number) ? number : 0;
    }
}
