using System.Buffers.Binary;
using tPoseidon.Core.Game.Items;

namespace tPoseidon.Core.Net.World;

public static class ItemRepairFrames
{
    public static bool TryReadRequest(ReadOnlySpan<byte> payload, out ulong itemWireUid)
    {
        itemWireUid = 0;
        if (payload.Length < ItemRepairRules.MinimumRequestBytes) return false;
        itemWireUid = BinaryPrimitives.ReadUInt64LittleEndian(payload);
        return true;
    }

    public static byte[] Repaired(ulong itemUid, BagOperation material)
    {
        var w = new PacketWriter(32);
        w.WriteUInt64(BagItemIds.OnWire(itemUid));
        w.WriteBytes(QuestResultFrames.ItemOperation(material));
        return w.ToArray();
    }

    public static byte[] Cancelled() => [];
}
