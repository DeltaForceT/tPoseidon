using tPoseidon.Core.Common;
using tPoseidon.Core.Net;

namespace tPoseidon.Core.InterServer;

public sealed class ServerLoginRequest
{
    public required string ServerName { get; init; }
    public required ServerRole Role { get; init; }
    public required ushort ServerIndex { get; init; }
    public string Password { get; init; } = string.Empty;

    public byte[] EncodeBody()
    {
        var name = System.Text.Encoding.ASCII.GetBytes(ServerName);
        var password = System.Text.Encoding.ASCII.GetBytes(Password ?? string.Empty);
        var writer = new PacketWriter(32 + name.Length + password.Length);
        writer.WriteUInt16(ServerIndex);
        writer.WriteByte((byte)Role);
        writer.WriteByte((byte)name.Length);
        writer.WriteBytes(name);
        writer.WriteByte((byte)password.Length);
        writer.WriteBytes(password);
        return writer.ToArray();
    }

    public static ServerLoginRequest DecodeBody(ReadOnlySpan<byte> body)
    {
        var reader = new PacketReader(body);
        var index = reader.ReadUInt16();
        var role = (ServerRole)reader.ReadByte();
        var nameLen = reader.ReadByte();
        var name = System.Text.Encoding.ASCII.GetString(reader.ReadBytes(nameLen));
        var password = string.Empty;
        if (reader.Remaining > 0)
        {
            var pwLen = reader.ReadByte();
            password = System.Text.Encoding.ASCII.GetString(reader.ReadBytes(pwLen));
        }
        return new ServerLoginRequest
        {
            ServerName = name,
            Role = role,
            ServerIndex = index,
            Password = password,
        };
    }
}

public sealed class ServerLoginAckOk
{
    public const int EventRowSize = 19;
    public const int SystemTimeSize = 16;

    public byte WorldIndex { get; init; }
    public required uint ServerTick { get; init; }
    public ushort[] ZoneIds { get; init; } = Array.Empty<ushort>();
    public bool ExpEventEnabled { get; init; }
    public float AddExp { get; init; }
    public float AddTmxp { get; init; }
    public byte EventFlag { get; init; }
    public byte SyncHour { get; init; }
    public byte SyncMinute { get; init; }
    public DateTime LocalTime { get; init; }
    public ushort RateA { get; init; }
    public ushort RateB { get; init; }
    public IReadOnlyList<byte[]> EventRows { get; init; } = Array.Empty<byte[]>();

    public byte[] EncodeBody()
    {
        var writer = new PacketWriter(64 + (ZoneIds.Length * 2) + (EventRows.Count * EventRowSize));
        writer.WriteByte(WorldIndex);
        writer.WriteUInt32(ServerTick);
        if (ZoneIds.Length > ushort.MaxValue)
        {
            throw new InvalidPacketException(
                $"ServerLoginAckOk has {ZoneIds.Length} zones; exceeds u16 count max.");
        }
        writer.WriteUInt16((ushort)ZoneIds.Length);
        foreach (var z in ZoneIds)
        {
            writer.WriteUInt16(z);
        }
        writer.WriteByte((byte)(ExpEventEnabled ? 1 : 0));
        writer.WriteUInt32(BitConverter.SingleToUInt32Bits(AddExp));
        writer.WriteUInt32(BitConverter.SingleToUInt32Bits(AddTmxp));
        writer.WriteByte(EventFlag);
        writer.WriteByte(SyncHour);
        writer.WriteByte(SyncMinute);
        WriteSystemTime(writer, LocalTime);
        writer.WriteUInt16(RateA);
        writer.WriteUInt16(RateB);
        writer.WriteUInt16(checked((ushort)EventRows.Count));
        foreach (var row in EventRows)
        {
            if (row.Length != EventRowSize)
            {
                throw new InvalidPacketException($"event row is {row.Length} bytes; the Master row is {EventRowSize}.");
            }
            writer.WriteBytes(row);
        }
        return writer.ToArray();
    }

    public static ServerLoginAckOk DecodeBody(ReadOnlySpan<byte> body)
    {
        var reader = new PacketReader(body);
        var world = reader.ReadByte();
        var tick = reader.ReadUInt32();
        var count = reader.ReadUInt16();
        var zones = new ushort[count];
        for (var i = 0; i < count; i++)
        {
            zones[i] = reader.ReadUInt16();
        }
        var enabled = reader.ReadByte() != 0;
        var addExp = BitConverter.UInt32BitsToSingle(reader.ReadUInt32());
        var addTmxp = BitConverter.UInt32BitsToSingle(reader.ReadUInt32());
        var flag = reader.ReadByte();
        var hour = reader.ReadByte();
        var minute = reader.ReadByte();
        var local = ReadSystemTime(ref reader);
        var rateA = reader.ReadUInt16();
        var rateB = reader.ReadUInt16();
        var rowCount = reader.ReadUInt16();
        var rows = new List<byte[]>(rowCount);
        for (var i = 0; i < rowCount; i++)
        {
            rows.Add(reader.ReadBytes(EventRowSize));
        }
        return new ServerLoginAckOk
        {
            WorldIndex = world,
            ServerTick = tick,
            ZoneIds = zones,
            ExpEventEnabled = enabled,
            AddExp = addExp,
            AddTmxp = addTmxp,
            EventFlag = flag,
            SyncHour = hour,
            SyncMinute = minute,
            LocalTime = local,
            RateA = rateA,
            RateB = rateB,
            EventRows = rows,
        };
    }

    private static void WriteSystemTime(PacketWriter writer, DateTime time)
    {
        writer.WriteUInt16((ushort)time.Year);
        writer.WriteUInt16((ushort)time.Month);
        writer.WriteUInt16((ushort)time.DayOfWeek);
        writer.WriteUInt16((ushort)time.Day);
        writer.WriteUInt16((ushort)time.Hour);
        writer.WriteUInt16((ushort)time.Minute);
        writer.WriteUInt16((ushort)time.Second);
        writer.WriteUInt16((ushort)time.Millisecond);
    }

    private static DateTime ReadSystemTime(ref PacketReader reader)
    {
        var year = reader.ReadUInt16();
        var month = reader.ReadUInt16();
        reader.ReadUInt16();
        var day = reader.ReadUInt16();
        var hour = reader.ReadUInt16();
        var minute = reader.ReadUInt16();
        var second = reader.ReadUInt16();
        var millisecond = reader.ReadUInt16();
        return new DateTime(year, month, day, hour, minute, second, millisecond, DateTimeKind.Local);
    }
}
