using tPoseidon.Core.Common;

namespace tPoseidon.Core.Net.Packets;

[WireOpcode((ushort)Opcode.S2C_OP_0002_TBD)]
public sealed class ChannelEnterRefusedPacket
{
    public const int PayloadSize = sizeof(ushort) + sizeof(ulong) + sizeof(uint);

    public ushort ClientId { get; init; }

    public ulong CharacterId { get; init; }

    public uint Code { get; init; }

    public byte[] EncodePayload()
    {
        var w = new PacketWriter(PayloadSize);
        w.WriteUInt16(ClientId);
        w.WriteUInt64(CharacterId);
        w.WriteUInt32(Code);
        return w.ToArray();
    }

    public static ChannelEnterRefusedPacket DecodePayload(ReadOnlySpan<byte> payload)
    {
        if (payload.Length != PayloadSize)
        {
            throw new InvalidPacketException($"ChannelEnterRefused payload must be exactly {PayloadSize} bytes, got {payload.Length}.");
        }
        var r = new PacketReader(payload);
        return new ChannelEnterRefusedPacket { ClientId = r.ReadUInt16(), CharacterId = r.ReadUInt64(), Code = r.ReadUInt32() };
    }
}
