using System.Buffers.Binary;

namespace tPoseidon.Core.Net.World;

public static class ItemUseFrames
{
    public const int UseRequestSize = 8;
    public const int UseOnTargetRequestSize = 10;

    public static bool TryReadUseOnTarget(ReadOnlySpan<byte> payload, out ulong wireItemUid, out ushort targetEntityId)
    {
        wireItemUid = 0;
        targetEntityId = 0;
        if (payload.Length < UseOnTargetRequestSize) return false;
        wireItemUid = BinaryPrimitives.ReadUInt64LittleEndian(payload);
        targetEntityId = BinaryPrimitives.ReadUInt16LittleEndian(payload[UseRequestSize..]);
        return true;
    }

    public static bool TryReadUse(ReadOnlySpan<byte> payload, out ulong wireItemUid)
    {
        wireItemUid = 0;
        if (payload.Length < UseRequestSize) return false;
        wireItemUid = BinaryPrimitives.ReadUInt64LittleEndian(payload);
        return true;
    }

    public static byte[] Reply(ushort effect, ushort playerEntityId)
    {
        var w = new PacketWriter(4);
        w.WriteUInt16(effect);
        w.WriteUInt16(playerEntityId);
        return w.ToArray();
    }

    public static byte[] MonsterCardUsed(uint itemId)
    {
        var w = new PacketWriter(sizeof(uint));
        w.WriteUInt32(itemId);
        return w.ToArray();
    }

    public static byte[] EffectOnly(ushort effect)
    {
        var w = new PacketWriter(2);
        w.WriteUInt16(effect);
        return w.ToArray();
    }

    public static byte[] PresentOpened(uint boxItemId, IReadOnlyList<BagOperation> operations)
    {
        ArgumentNullException.ThrowIfNull(operations);
        var w = new PacketWriter(6 + operations.Count * 32);
        w.WriteUInt32(boxItemId);
        w.WriteUInt16((ushort)operations.Count);
        foreach (var operation in operations) w.WriteBytes(QuestResultFrames.ItemOperation(operation));
        return w.ToArray();
    }

    public static byte[] PresentRefused(ushort code)
    {
        var w = new PacketWriter(2);
        w.WriteUInt16(code);
        return w.ToArray();
    }

    public const ushort PresentRefusedWeight = 1;
    public const ushort PresentRefusedSlots = 2;

    public static byte[] Used(ulong wireItemUid, byte[] reply)
    {
        ArgumentNullException.ThrowIfNull(reply);
        var w = new PacketWriter(8 + reply.Length);
        w.WriteUInt64(wireItemUid);
        w.WriteBytes(reply);
        return w.ToArray();
    }

    public static byte[] Seen(ushort playerEntityId, uint itemId, byte[] reply)
    {
        ArgumentNullException.ThrowIfNull(reply);
        var w = new PacketWriter(6 + reply.Length);
        w.WriteUInt16(playerEntityId);
        w.WriteUInt32(itemId);
        w.WriteBytes(reply);
        return w.ToArray();
    }

    public static byte[] Notice(string notice, System.Text.Encoding text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var w = new PacketWriter(32);
        w.WriteNulTerminated(notice, text);
        return w.ToArray();
    }

    public static byte[] WaitStarted(ushort playerEntityId, ushort itemId)
    {
        var w = new PacketWriter(4);
        w.WriteUInt16(playerEntityId);
        w.WriteUInt16(itemId);
        return w.ToArray();
    }

    public static byte[] WaitCancelled(ushort playerEntityId)
    {
        var w = new PacketWriter(2);
        w.WriteUInt16(playerEntityId);
        return w.ToArray();
    }

    public static byte[] Consumed(ulong wireItemUid)
    {
        var w = new PacketWriter(8);
        w.WriteUInt64(wireItemUid);
        return w.ToArray();
    }
}
