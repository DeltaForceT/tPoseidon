using tPoseidon.Core.Common;

namespace tPoseidon.Core.Net.Packets;

[WireOpcode((ushort)Opcode.ENTITY_ID_ECHO)]
public sealed class EntityIdEchoPacket
{
    public const int PayloadSize = 4;

    public ushort EntityId { get; init; }
    public ushort KillsToday { get; init; }

    public byte[] EncodePayload()
    {
        var w = new PacketWriter(PayloadSize);
        w.WriteUInt16(EntityId);
        w.WriteUInt16(KillsToday);
        return w.ToArray();
    }

    public static EntityIdEchoPacket DecodePayload(ReadOnlySpan<byte> payload)
    {
        if (payload.Length != PayloadSize)
        {
            throw new InvalidPacketException(
                $"EntityIdEcho payload must be exactly {PayloadSize} bytes, got {payload.Length}.");
        }
        var r = new PacketReader(payload);
        return new EntityIdEchoPacket { EntityId = r.ReadUInt16(), KillsToday = r.ReadUInt16() };
    }
}
