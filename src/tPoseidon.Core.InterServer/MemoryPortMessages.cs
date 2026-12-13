using System.Text;
using tPoseidon.Core.Common;
using tPoseidon.Core.Data;
using tPoseidon.Core.Net;
using tPoseidon.Core.Net.World;

namespace tPoseidon.Core.InterServer;

public sealed record MemoryPortSlotRequest(byte PortType, ushort Slot);

public sealed record MemoryPortUseRequest(byte PortType, ushort Slot, MasterItemInfo Item);

public sealed record MemoryPortUseAnswer(MemoryPort Slot, MasterItemInfo Item);

public static class MemoryPortMessages
{
    private static Encoding Text => ClientText.Encoding;

    public static byte[] EncodeType(byte portType) => [portType];

    public static byte DecodeType(ReadOnlySpan<byte> body) => new PacketReader(body).ReadByte();

    public static byte[] EncodeSlotRequest(MemoryPortSlotRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var w = new PacketWriter(3);
        w.WriteByte(request.PortType);
        w.WriteUInt16(request.Slot);
        return w.ToArray();
    }

    public static MemoryPortSlotRequest DecodeSlotRequest(ReadOnlySpan<byte> body)
    {
        var r = new PacketReader(body);
        return new MemoryPortSlotRequest(r.ReadByte(), r.ReadUInt16());
    }

    public static byte[] EncodeUse(MemoryPortUseRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var w = new PacketWriter(32);
        w.WriteByte(request.PortType);
        w.WriteUInt16(request.Slot);
        request.Item.WriteTo(w);
        return w.ToArray();
    }

    public static MemoryPortUseRequest DecodeUse(ReadOnlySpan<byte> body)
    {
        var r = new PacketReader(body);
        var portType = r.ReadByte();
        var slot = r.ReadUInt16();
        return new MemoryPortUseRequest(portType, slot, MasterItemInfo.ReadFrom(ref r));
    }

    public static byte[] EncodeUseAnswer(MemoryPort slot, MasterItemInfo item)
    {
        ArgumentNullException.ThrowIfNull(slot);
        ArgumentNullException.ThrowIfNull(item);
        var w = new PacketWriter(64);
        w.WriteBytes(MemoryPortFrames.Record(slot, Text));
        item.WriteTo(w);
        return w.ToArray();
    }

    public static MemoryPortUseAnswer DecodeUseAnswer(ulong characterId, byte portType, ReadOnlySpan<byte> body)
    {
        var r = new PacketReader(body);
        var slot = ReadRecord(ref r, characterId, portType);
        return new MemoryPortUseAnswer(slot, MasterItemInfo.ReadFrom(ref r));
    }

    public static byte[] EncodeSlot(MemoryPort slot)
    {
        ArgumentNullException.ThrowIfNull(slot);
        var w = new PacketWriter(1 + MemoryPortFrames.RecordSize);
        w.WriteByte(slot.PortType);
        w.WriteBytes(MemoryPortFrames.Record(slot, Text));
        return w.ToArray();
    }

    public static MemoryPort DecodeSlot(ulong characterId, ReadOnlySpan<byte> body)
    {
        var r = new PacketReader(body);
        var portType = r.ReadByte();
        return ReadRecord(ref r, characterId, portType);
    }

    public static byte[] EncodeSlots(IReadOnlyList<MemoryPort> slots)
    {
        ArgumentNullException.ThrowIfNull(slots);
        var w = new PacketWriter(1 + slots.Count * MemoryPortFrames.RecordSize);
        w.WriteByte((byte)slots.Count);
        foreach (var slot in slots) w.WriteBytes(MemoryPortFrames.Record(slot, Text));
        return w.ToArray();
    }

    public static IReadOnlyList<MemoryPort> DecodeSlots(ulong characterId, byte portType, ReadOnlySpan<byte> body)
    {
        var r = new PacketReader(body);
        var count = r.ReadByte();
        var slots = new MemoryPort[count];
        for (var i = 0; i < count; i++) slots[i] = ReadRecord(ref r, characterId, portType);
        return slots;
    }

    public static byte[] EncodeCode(uint code)
    {
        var w = new PacketWriter(sizeof(uint));
        w.WriteUInt32(code);
        return w.ToArray();
    }

    public static uint DecodeCode(ReadOnlySpan<byte> body) => body.Length < sizeof(uint) ? 0 : new PacketReader(body).ReadUInt32();

    private static MemoryPort ReadRecord(ref PacketReader r, ulong characterId, byte portType)
    {
        var slot = r.ReadUInt16();
        var zone = r.ReadUInt32();
        var x = r.ReadUInt16();
        var y = r.ReadUInt16();
        var text = r.ReadBytes(MemoryPortFrames.DescriptionBytes);
        var end = Array.IndexOf(text, (byte)0);
        return new MemoryPort
        {
            CharacterId = characterId,
            PortType = portType,
            SlotNum = checked((byte)slot),
            Zone = unchecked((short)zone),
            PositionX = x,
            PositionY = y,
            Description = Text.GetString(text, 0, end < 0 ? text.Length : end),
        };
    }
}
