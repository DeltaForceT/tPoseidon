using tPoseidon.Core.Data;
using tPoseidon.Core.Net;

namespace tPoseidon.Core.InterServer;

public static class TradeMessages
{
    public static byte[] EncodeApply(TradeApply request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var w = new PacketWriter(64);
        w.WriteUInt64(request.SecondCharacterId);
        w.WriteByte(request.LogType);
        w.WriteUInt32(request.FirstMoney.Before);
        w.WriteUInt32(request.FirstMoney.After);
        w.WriteUInt32(request.SecondMoney.Before);
        w.WriteUInt32(request.SecondMoney.After);
        WriteList(w, request.FirstOps);
        WriteList(w, request.SecondOps);
        return w.ToArray();
    }

    public static TradeApply DecodeApply(ulong firstCharacterId, ReadOnlySpan<byte> body)
    {
        var r = new PacketReader(body);
        var second = r.ReadUInt64();
        var logType = r.ReadByte();
        var firstMoney = new TradeMoney(r.ReadUInt32(), r.ReadUInt32());
        var secondMoney = new TradeMoney(r.ReadUInt32(), r.ReadUInt32());
        var firstOps = ReadList(ref r);
        var secondOps = ReadList(ref r);
        return new TradeApply(logType, firstCharacterId, second, firstMoney, secondMoney, firstOps, secondOps);
    }

    public static byte[] EncodeApplied(TradeApplied applied)
    {
        ArgumentNullException.ThrowIfNull(applied);
        var w = new PacketWriter(64);
        WriteList(w, applied.FirstOps);
        WriteList(w, applied.SecondOps);
        return w.ToArray();
    }

    public static TradeApplied DecodeApplied(ReadOnlySpan<byte> body)
    {
        var r = new PacketReader(body);
        var first = ReadList(ref r);
        var second = ReadList(ref r);
        return new TradeApplied(TradeRules.Ok, first, second);
    }

    private static void WriteList(PacketWriter w, IReadOnlyList<TradeOp> ops)
    {
        w.WriteUInt16((ushort)ops.Count);
        foreach (var op in ops) ToInfo(op).WriteTo(w);
    }

    private static List<TradeOp> ReadList(ref PacketReader r)
    {
        var count = r.ReadUInt16();
        var ops = new List<TradeOp>(count);
        for (var i = 0; i < count; i++) ops.Add(FromInfo(MasterItemInfo.ReadFrom(ref r)));
        return ops;
    }

    private static MasterItemInfo ToInfo(TradeOp op)
    {
        var common = op.ItemClass == TradeRules.CommonClass;
        var kind = op.Kind switch
        {
            TradeOpKind.Update => MasterItemOp.Update,
            TradeOpKind.Delete => MasterItemOp.Delete,
            _ => common ? MasterItemOp.Insert : MasterItemOp.InsertWithExtra,
        };
        return new MasterItemInfo(kind, op.ItemClass, checked((uint)op.ItemIndex), op.ItemUid, op.Count, op.RefineType, op.RefineLevel, op.RefineState, op.ItemSlot, kind == MasterItemOp.InsertWithExtra ? [] : null);
    }

    private static TradeOp FromInfo(MasterItemInfo info)
    {
        var kind = info.Op switch
        {
            MasterItemOp.Update => TradeOpKind.Update,
            MasterItemOp.Delete => TradeOpKind.Delete,
            MasterItemOp.Insert or MasterItemOp.InsertWithExtra => TradeOpKind.Insert,
            _ => throw new InvalidDataException($"trade list entry has the unknown operation {(byte)info.Op}"),
        };
        return new TradeOp(kind, info.ItemClass, checked((int)info.ItemIndex), info.ItemUid, info.ItemAttr, info.RefineType, info.RefineLevel, info.RefineState, info.ItemSlot);
    }
}
