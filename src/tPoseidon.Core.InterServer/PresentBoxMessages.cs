using tPoseidon.Core.Net;
using tPoseidon.Core.Net.World;

namespace tPoseidon.Core.InterServer;

public static class PresentBoxMessages
{
    public const ushort PendingMessage = 0x7674;
    public const byte PendingToken = 0;
    public const byte RequestFlag = 0x35;

    public static byte[] EncodeRequest(ulong owner, PresentBoxOrder order)
    {
        ArgumentNullException.ThrowIfNull(order);
        var w = new PacketWriter(32 + order.Grants.Count * 22);
        w.WriteUInt16(order.Zone);
        w.WriteUInt16(order.Entity);
        w.WriteUInt64(owner);
        WritePending(w);
        w.WriteByte(RequestFlag);
        w.WriteUInt16((ushort)(order.Grants.Count + 1));
        foreach (var grant in order.Grants)
        {
            WriteEntry(w, grant.JoinUid != 0 ? QuestResultFrames.StackChanged : QuestResultFrames.Created, grant.ItemClass, grant.ItemId, grant.JoinUid, grant.Count, grant.PeriodMinutes);
        }
        WriteEntry(w, QuestResultFrames.Removed, order.BoxClass, order.BoxItemId, order.BoxUid, 1, 0);
        return w.ToArray();
    }

    public static (ulong Owner, PresentBoxOrder Order) DecodeRequest(ReadOnlySpan<byte> body)
    {
        var r = new PacketReader(body);
        var zone = r.ReadUInt16();
        var entity = r.ReadUInt16();
        var owner = r.ReadUInt64();
        ReadPending(ref r);
        if (r.ReadByte() != RequestFlag) throw new InvalidDataException("present box request flag");
        var count = r.ReadUInt16();
        var grants = new List<PresentBoxGrant>(count);
        ulong boxUid = 0;
        uint boxItem = 0;
        byte boxClass = 0;
        var boxSeen = false;
        for (var i = 0; i < count; i++)
        {
            var kind = r.ReadByte();
            var itemClass = r.ReadByte();
            var itemId = r.ReadUInt32();
            var uid = r.ReadUInt64();
            var amount = r.ReadUInt16();
            var period = r.ReadInt32();
            if (kind == QuestResultFrames.Removed)
            {
                if (boxSeen) throw new InvalidDataException("present box request holds two boxes");
                (boxSeen, boxUid, boxItem, boxClass) = (true, uid, itemId, itemClass);
            }
            else if (kind is QuestResultFrames.Created or QuestResultFrames.StackChanged)
            {
                grants.Add(new PresentBoxGrant(itemId, itemClass, amount, period, kind == QuestResultFrames.StackChanged ? uid : 0));
            }
            else
            {
                throw new InvalidDataException($"present box request entry kind {kind}");
            }
        }
        if (!boxSeen) throw new InvalidDataException("present box request holds no box");
        return (owner, new PresentBoxOrder(zone, entity, boxUid, boxItem, boxClass, grants));
    }

    public static byte[] EncodeAccepted(PresentBoxResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        var w = new PacketWriter(16 + result.Operations.Count * 32);
        w.WriteUInt16(result.Zone);
        w.WriteUInt16(result.Entity);
        WritePending(w);
        w.WriteBytes(QuestResultFrames.ItemOperations(result.Operations));
        return w.ToArray();
    }

    public static PresentBoxResult DecodeAccepted(ReadOnlySpan<byte> body)
    {
        var r = new PacketReader(body);
        var zone = r.ReadUInt16();
        var entity = r.ReadUInt16();
        ReadPending(ref r);
        return new PresentBoxResult(zone, entity, QuestResultFrames.ReadOperations(ref r));
    }

    public static byte[] EncodeDeclined(ushort zone, ushort entity)
    {
        var w = new PacketWriter(4);
        w.WriteUInt16(zone);
        w.WriteUInt16(entity);
        return w.ToArray();
    }

    private static void WritePending(PacketWriter w)
    {
        w.WriteUInt16(sizeof(ushort) + sizeof(byte));
        w.WriteUInt16(PendingMessage);
        w.WriteByte(PendingToken);
    }

    private static void ReadPending(ref PacketReader r)
    {
        var length = r.ReadUInt16();
        if (length != sizeof(ushort) + sizeof(byte) || r.ReadUInt16() != PendingMessage) throw new InvalidDataException("present box pending message");
        r.ReadByte();
    }

    private static void WriteEntry(PacketWriter w, byte kind, byte itemClass, uint itemId, ulong uid, ushort count, int periodMinutes)
    {
        w.WriteByte(kind);
        w.WriteByte(itemClass);
        w.WriteUInt32(itemId);
        w.WriteUInt64(uid);
        w.WriteUInt16(count);
        w.WriteInt32(periodMinutes);
    }
}
