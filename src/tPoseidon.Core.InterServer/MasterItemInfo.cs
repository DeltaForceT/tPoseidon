using tPoseidon.Core.Net;

namespace tPoseidon.Core.InterServer;

public enum MasterItemOp : byte
{
    Update = 1,
    Insert = 2,
    Delete = 3,
    InsertWithExtra = 4,
}

public sealed record MasterItemInfo(
    MasterItemOp Op,
    byte ItemClass,
    uint ItemIndex,
    ulong ItemUid,
    ushort ItemAttr,
    byte RefineType = 0,
    byte RefineLevel = 0,
    byte RefineState = 0,
    byte ItemSlot = 0,
    IReadOnlyList<uint>? Extra = null)
{
    public const byte ConsumableClass = 1;
    public const byte LastClassWithRefine = 3;
    public const int MaxExtra = 0x13;

    public bool HasRefine => ItemClass != ConsumableClass;

    public bool HasExtra => Op == MasterItemOp.InsertWithExtra && ItemClass != ConsumableClass;

    public static bool IsKnownClass(byte itemClass) => itemClass is >= ConsumableClass and <= LastClassWithRefine;

    public void WriteTo(PacketWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        if (!IsKnownClass(ItemClass))
        {
            throw new ArgumentException($"item class {ItemClass} has no record layout", nameof(writer));
        }
        writer.WriteByte((byte)Op);
        writer.WriteByte(ItemClass);
        writer.WriteUInt32(ItemIndex);
        writer.WriteUInt64(ItemUid);
        writer.WriteUInt16(ItemAttr);
        if (HasRefine)
        {
            writer.WriteByte(RefineType);
            writer.WriteByte(RefineLevel);
            writer.WriteByte(RefineState);
            writer.WriteByte(ItemSlot);
        }
        if (!HasExtra) return;
        var extra = Extra ?? [];
        if (extra.Count > MaxExtra)
        {
            throw new ArgumentException($"an item record holds at most {MaxExtra} extra words", nameof(writer));
        }
        writer.WriteByte((byte)extra.Count);
        foreach (var word in extra) writer.WriteUInt32(word);
    }

    public static MasterItemInfo ReadFrom(ref PacketReader reader)
    {
        var op = (MasterItemOp)reader.ReadByte();
        var itemClass = reader.ReadByte();
        if (!IsKnownClass(itemClass))
        {
            throw new InvalidDataException($"item class {itemClass} has no record layout");
        }
        var index = reader.ReadUInt32();
        var uid = reader.ReadUInt64();
        var attr = reader.ReadUInt16();
        byte refineType = 0, refineLevel = 0, refineState = 0, slot = 0;
        if (itemClass != ConsumableClass)
        {
            refineType = reader.ReadByte();
            refineLevel = reader.ReadByte();
            refineState = reader.ReadByte();
            slot = reader.ReadByte();
        }
        var info = new MasterItemInfo(op, itemClass, index, uid, attr, refineType, refineLevel, refineState, slot);
        if (!info.HasExtra) return info;
        var count = reader.ReadByte();
        if (count > MaxExtra) count = 0;
        var extra = new uint[count];
        for (var i = 0; i < extra.Length; i++) extra[i] = reader.ReadUInt32();
        return info with { Extra = extra };
    }
}
