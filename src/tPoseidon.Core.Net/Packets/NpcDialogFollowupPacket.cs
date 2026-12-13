using tPoseidon.Core.Common;

namespace tPoseidon.Core.Net.Packets;

[WireOpcode((ushort)Opcode.S2C_NPC_DIALOG_FOLLOWUP)]
public sealed class NpcDialogFollowupPacket
{
    public const int TrailerPadBytes = 1 + sizeof(ushort);

    public ushort EntityId { get; init; }
    public ushort PageId { get; init; }
    public string Text { get; init; } = string.Empty;
    public ushort MessageCode { get; init; }
    public ushort BoundQuestId { get; init; }

    public byte[] EncodePayload()
    {
        ArgumentNullException.ThrowIfNull(Text);
        var w = new PacketWriter(4 + ClientText.Encoding.GetByteCount(Text) + TrailerPadBytes + sizeof(ushort));
        w.WriteUInt16(EntityId);
        w.WriteUInt16(PageId);
        w.WriteNulTerminated(Text, ClientText.Encoding);
        w.WriteUInt16(MessageCode);
        w.WriteUInt16(BoundQuestId);
        return w.ToArray();
    }

    public static NpcDialogFollowupPacket DecodePayload(ReadOnlySpan<byte> payload)
    {
        if (payload.Length < 4 + TrailerPadBytes + sizeof(ushort))
        {
            throw new InvalidPacketException(
                $"NpcDialogFollowup payload must be at least {4 + TrailerPadBytes + sizeof(ushort)} bytes, got {payload.Length}.");
        }
        var r = new PacketReader(payload);
        var entityId = r.ReadUInt16();
        var pageId = r.ReadUInt16();
        var text = r.ReadNulTerminated(ClientText.Encoding);
        var messageCode = r.ReadUInt16();
        var boundQuestId = r.ReadUInt16();
        return new NpcDialogFollowupPacket
        {
            EntityId = entityId,
            PageId = pageId,
            Text = text,
            MessageCode = messageCode,
            BoundQuestId = boundQuestId,
        };
    }
}
