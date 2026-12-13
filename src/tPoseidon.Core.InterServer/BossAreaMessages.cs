using tPoseidon.Core.Game.Monsters;
using tPoseidon.Core.Net;

namespace tPoseidon.Core.InterServer;

public sealed record BossAreaInfoRelay(ushort Zone, uint Id, ushort MoveToZone, ushort MoveToDest);

public sealed record BossAreaNoticeRelay(ushort Zone, uint Id, bool Flag);

public static class BossAreaMessages
{
    public const int InfoRelaySize = 10;
    public const int NoticeRelaySize = 7;

    public static byte[] EncodeInfo(BossAreaInfoNotice info)
    {
        ArgumentNullException.ThrowIfNull(info);
        var w = new PacketWriter(12 + info.Zones.Count * 2);
        w.WriteUInt32(info.Id);
        w.WriteUInt16(info.MoveToZoneId);
        w.WriteUInt16(info.MoveToDestId);
        w.WriteUInt16((ushort)info.Zones.Count);
        foreach (var zone in info.Zones) w.WriteUInt16(zone);
        return w.ToArray();
    }

    public static BossAreaInfoNotice? DecodeInfo(ReadOnlySpan<byte> body)
    {
        if (body.Length < 10) return null;
        var r = new PacketReader(body);
        var id = r.ReadUInt32();
        var moveZone = r.ReadUInt16();
        var moveDest = r.ReadUInt16();
        var zones = ReadZones(ref r);
        return zones is null ? null : new BossAreaInfoNotice(id, moveZone, moveDest, zones);
    }

    public static byte[] EncodeNotice(BossAreaZoneNotice notice)
    {
        ArgumentNullException.ThrowIfNull(notice);
        var w = new PacketWriter(9 + notice.Zones.Count * 2);
        w.WriteUInt32(notice.Id);
        w.WriteByte(notice.Flag ? (byte)1 : (byte)0);
        w.WriteUInt16((ushort)notice.Zones.Count);
        foreach (var zone in notice.Zones) w.WriteUInt16(zone);
        return w.ToArray();
    }

    public static BossAreaZoneNotice? DecodeNotice(ReadOnlySpan<byte> body)
    {
        if (body.Length < 7) return null;
        var r = new PacketReader(body);
        var id = r.ReadUInt32();
        var flag = r.ReadByte() != 0;
        var zones = ReadZones(ref r);
        return zones is null ? null : new BossAreaZoneNotice(id, flag, zones);
    }

    public static byte[] EncodeInfoRelay(BossAreaInfoRelay relay)
    {
        ArgumentNullException.ThrowIfNull(relay);
        var w = new PacketWriter(InfoRelaySize);
        w.WriteUInt16(relay.Zone);
        w.WriteUInt32(relay.Id);
        w.WriteUInt16(relay.MoveToZone);
        w.WriteUInt16(relay.MoveToDest);
        return w.ToArray();
    }

    public static BossAreaInfoRelay? DecodeInfoRelay(ReadOnlySpan<byte> body)
    {
        if (body.Length != InfoRelaySize) return null;
        var r = new PacketReader(body);
        return new BossAreaInfoRelay(r.ReadUInt16(), r.ReadUInt32(), r.ReadUInt16(), r.ReadUInt16());
    }

    public static byte[] EncodeNoticeRelay(BossAreaNoticeRelay relay)
    {
        ArgumentNullException.ThrowIfNull(relay);
        var w = new PacketWriter(NoticeRelaySize);
        w.WriteUInt16(relay.Zone);
        w.WriteUInt32(relay.Id);
        w.WriteByte(relay.Flag ? (byte)1 : (byte)0);
        return w.ToArray();
    }

    public static BossAreaNoticeRelay? DecodeNoticeRelay(ReadOnlySpan<byte> body)
    {
        if (body.Length != NoticeRelaySize) return null;
        var r = new PacketReader(body);
        return new BossAreaNoticeRelay(r.ReadUInt16(), r.ReadUInt32(), r.ReadByte() != 0);
    }

    public static IReadOnlyList<BossAreaInfoRelay> InfoRelays(BossAreaInfoNotice info) =>
        info.Zones.Select(zone => new BossAreaInfoRelay(zone, info.Id, info.MoveToZoneId, info.MoveToDestId)).ToArray();

    public static IReadOnlyList<BossAreaNoticeRelay> NoticeRelays(BossAreaZoneNotice notice) =>
        notice.Zones.Select(zone => new BossAreaNoticeRelay(zone, notice.Id, notice.Flag)).ToArray();

    private static ushort[]? ReadZones(ref PacketReader r)
    {
        var count = r.ReadUInt16();
        if (r.Remaining != count * 2) return null;
        var zones = new ushort[count];
        for (var i = 0; i < zones.Length; i++) zones[i] = r.ReadUInt16();
        return zones;
    }
}
