
namespace tPoseidon.Core.Net.World;

public static class KnightShareFrames
{
    public const int Size = 32;

    public static byte[] Struck(ushort knightEntityId, ushort memberEntityId, long damage, int type, int kind, int element)
    {
        var w = new PacketWriter(Size);
        w.WriteUInt16(knightEntityId);
        w.WriteUInt16(memberEntityId);
        w.WriteInt32Field(damage);
        w.WriteInt32(type);
        w.WriteInt32(kind);
        w.WriteInt32(element);
        w.WriteInt32(0);
        w.WriteInt32(0);
        w.WriteInt32(0);
        return w.ToArray();
    }
}
