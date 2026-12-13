using tPoseidon.Core.Game.PvP;
using tPoseidon.Core.Net;
using tPoseidon.Core.Net.World;

namespace tPoseidon.Core.InterServer;

public readonly record struct PvpSystemTime(
    ushort Year,
    ushort Month,
    ushort DayOfWeek,
    ushort Day,
    ushort Hour,
    ushort Minute,
    ushort Second,
    ushort Milliseconds)
{
    public static PvpSystemTime FromLocal(DateTimeOffset moment)
    {
        var local = moment.ToLocalTime();
        return new PvpSystemTime(
            (ushort)local.Year, (ushort)local.Month, (ushort)local.DayOfWeek, (ushort)local.Day,
            (ushort)local.Hour, (ushort)local.Minute, (ushort)local.Second, (ushort)local.Millisecond);
    }

    public DateTimeOffset ToMinutePrecisionLocal()
    {
        var local = new DateTime(Year, Month, Day, Hour, Minute, 0, DateTimeKind.Local);
        return new DateTimeOffset(local);
    }
}

public readonly record struct PvpMatchRecord(PvpSystemTime Begin, PvpSystemTime End, uint MatchType, uint Timeout);

public readonly record struct PvpParticipantRecord(
    bool TimedOut,
    bool Won,
    ulong CharacterId,
    uint Zone,
    uint Winner,
    uint ElapsedMs,
    PvpRecord Record,
    int LadderGain,
    uint Exp,
    uint Result);

public readonly record struct PvpRewardHeader(
    ushort Zone,
    ulong MatchKey,
    ulong OwnerId,
    ushort SessionIndex,
    uint ItemId,
    ushort WinnerSeat);

public sealed record PvpRewardRequest(PvpRewardHeader Header, byte OperateReason, IReadOnlyList<BagOperation> Operations);

public sealed record PvpRewardAnswer(bool Granted, PvpRewardHeader Header, IReadOnlyList<BagOperation> Operations);

public static class PvpMessages
{
    public const int LadderRequestBytes = 2 + 8;
    public const int BattleRecordBytes = 5 * 4;
    public const int SystemTimeBytes = 8 * 2;
    public const int MatchRecordBytes = 2 * SystemTimeBytes + 2 * 4;
    public const int ParticipantRecordBytes = 54;
    public const int MatchUpdateBytes = MatchRecordBytes + 2 * ParticipantRecordBytes;
    public const int RewardHeaderBytes = 2 + 8 + 8 + 2 + 4 + 2;
    public const byte RewardOperateReason = 0x21;

    public static byte[] EncodeLadderRequest(ushort zone, ulong characterId)
    {
        var w = new PacketWriter(LadderRequestBytes);
        w.WriteUInt16(zone);
        w.WriteUInt64(characterId);
        return w.ToArray();
    }

    public static (ushort Zone, ulong CharacterId) DecodeLadderRequest(ReadOnlySpan<byte> body)
    {
        var r = new PacketReader(body);
        return (r.ReadUInt16(), r.ReadUInt64());
    }

    public static byte[] EncodeLadderAck(ushort zone, ulong characterId, PvpRecord? record)
    {
        var w = new PacketWriter(LadderRequestBytes + BattleRecordBytes);
        w.WriteUInt16(zone);
        w.WriteUInt64(characterId);
        if (record is { } held)
        {
            w.WriteUInt32((uint)held.Ladder);
            w.WriteUInt32((uint)held.Matches);
            w.WriteUInt32((uint)held.Wins);
            w.WriteUInt32((uint)held.Losses);
            w.WriteUInt32((uint)held.Disconnects);
        }
        return w.ToArray();
    }

    public static (ushort Zone, ulong CharacterId, PvpRecord? Record) DecodeLadderAck(ReadOnlySpan<byte> body)
    {
        var r = new PacketReader(body);
        var zone = r.ReadUInt16();
        var characterId = r.ReadUInt64();
        if (r.Remaining < BattleRecordBytes) return (zone, characterId, null);
        var record = new PvpRecord((int)r.ReadUInt32(), (int)r.ReadUInt32(), (int)r.ReadUInt32(), (int)r.ReadUInt32(), (int)r.ReadUInt32());
        return (zone, characterId, record);
    }

    public static byte[] EncodeMatchUpdate(PvpMatchRecord match, PvpParticipantRecord host, PvpParticipantRecord guest)
    {
        var w = new PacketWriter(MatchUpdateBytes);
        WriteSystemTime(w, match.Begin);
        WriteSystemTime(w, match.End);
        w.WriteUInt32(match.MatchType);
        w.WriteUInt32(match.Timeout);
        WriteParticipant(w, host);
        WriteParticipant(w, guest);
        return w.ToArray();
    }

    public static (PvpMatchRecord Match, PvpParticipantRecord Host, PvpParticipantRecord Guest) DecodeMatchUpdate(ReadOnlySpan<byte> body)
    {
        if (body.Length < MatchUpdateBytes) throw new InvalidDataException($"PvP match update holds {body.Length} bytes; the record needs {MatchUpdateBytes}.");
        var r = new PacketReader(body);
        var begin = ReadSystemTime(ref r);
        var end = ReadSystemTime(ref r);
        var match = new PvpMatchRecord(begin, end, r.ReadUInt32(), r.ReadUInt32());
        return (match, ReadParticipant(ref r), ReadParticipant(ref r));
    }

    public static byte[] EncodeMatchUpdateAck(ushort zone)
    {
        var w = new PacketWriter(2);
        w.WriteUInt16(zone);
        return w.ToArray();
    }

    public static ushort DecodeMatchUpdateAck(ReadOnlySpan<byte> body) => new PacketReader(body).ReadUInt16();

    public static byte[] EncodeRewardRequest(PvpRewardRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var w = new PacketWriter(RewardHeaderBytes + 1 + 2 + request.Operations.Count * 24);
        WriteRewardHeader(w, request.Header);
        w.WriteByte(request.OperateReason);
        WriteOperations(w, request.Operations);
        return w.ToArray();
    }

    public static PvpRewardRequest DecodeRewardRequest(ReadOnlySpan<byte> body)
    {
        var r = new PacketReader(body);
        var header = ReadRewardHeader(ref r);
        var reason = r.ReadByte();
        return new PvpRewardRequest(header, reason, QuestResultFrames.ReadOperations(ref r));
    }

    public static byte[] EncodeRewardAckOk(PvpRewardHeader header, IReadOnlyList<BagOperation> operations)
    {
        ArgumentNullException.ThrowIfNull(operations);
        var w = new PacketWriter(RewardHeaderBytes + 2 + operations.Count * 24);
        WriteRewardHeader(w, header);
        WriteOperations(w, operations);
        return w.ToArray();
    }

    public static byte[] EncodeRewardAckCancel(PvpRewardHeader header)
    {
        var w = new PacketWriter(RewardHeaderBytes);
        WriteRewardHeader(w, header);
        return w.ToArray();
    }

    public static PvpRewardAnswer DecodeRewardAck(bool granted, ReadOnlySpan<byte> body)
    {
        var r = new PacketReader(body);
        var header = ReadRewardHeader(ref r);
        return new PvpRewardAnswer(granted, header, granted ? QuestResultFrames.ReadOperations(ref r) : Array.Empty<BagOperation>());
    }

    private static void WriteOperations(PacketWriter w, IReadOnlyList<BagOperation> operations)
    {
        w.WriteUInt16((ushort)operations.Count);
        foreach (var operation in operations) w.WriteBytes(QuestResultFrames.ItemOperation(operation));
    }

    private static void WriteRewardHeader(PacketWriter w, PvpRewardHeader header)
    {
        w.WriteUInt16(header.Zone);
        w.WriteUInt64(header.MatchKey);
        w.WriteUInt64(header.OwnerId);
        w.WriteUInt16(header.SessionIndex);
        w.WriteUInt32(header.ItemId);
        w.WriteUInt16(header.WinnerSeat);
    }

    private static PvpRewardHeader ReadRewardHeader(ref PacketReader r) =>
        new(r.ReadUInt16(), r.ReadUInt64(), r.ReadUInt64(), r.ReadUInt16(), r.ReadUInt32(), r.ReadUInt16());

    private static void WriteSystemTime(PacketWriter w, PvpSystemTime time)
    {
        w.WriteUInt16(time.Year);
        w.WriteUInt16(time.Month);
        w.WriteUInt16(time.DayOfWeek);
        w.WriteUInt16(time.Day);
        w.WriteUInt16(time.Hour);
        w.WriteUInt16(time.Minute);
        w.WriteUInt16(time.Second);
        w.WriteUInt16(time.Milliseconds);
    }

    private static PvpSystemTime ReadSystemTime(ref PacketReader r) =>
        new(r.ReadUInt16(), r.ReadUInt16(), r.ReadUInt16(), r.ReadUInt16(), r.ReadUInt16(), r.ReadUInt16(), r.ReadUInt16(), r.ReadUInt16());

    private static void WriteParticipant(PacketWriter w, PvpParticipantRecord seat)
    {
        w.WriteByte(seat.TimedOut ? (byte)1 : (byte)0);
        w.WriteByte(seat.Won ? (byte)1 : (byte)0);
        w.WriteUInt64(seat.CharacterId);
        w.WriteUInt32(seat.Zone);
        w.WriteUInt32(seat.Winner);
        w.WriteUInt32(seat.ElapsedMs);
        w.WriteInt32(seat.Record.Ladder);
        w.WriteInt32(seat.Record.Matches);
        w.WriteInt32(seat.Record.Wins);
        w.WriteInt32(seat.Record.Losses);
        w.WriteInt32(seat.Record.Disconnects);
        w.WriteInt32(seat.LadderGain);
        w.WriteUInt32(seat.Exp);
        w.WriteUInt32(seat.Result);
    }

    private static PvpParticipantRecord ReadParticipant(ref PacketReader r)
    {
        var timedOut = r.ReadByte() != 0;
        var won = r.ReadByte() != 0;
        var characterId = r.ReadUInt64();
        var zone = r.ReadUInt32();
        var winner = r.ReadUInt32();
        var elapsed = r.ReadUInt32();
        var record = new PvpRecord(r.ReadInt32(), r.ReadInt32(), r.ReadInt32(), r.ReadInt32(), r.ReadInt32());
        return new PvpParticipantRecord(timedOut, won, characterId, zone, winner, elapsed, record, r.ReadInt32(), r.ReadUInt32(), r.ReadUInt32());
    }
}
