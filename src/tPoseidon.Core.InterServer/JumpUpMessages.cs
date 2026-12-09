using tPoseidon.Core.Data;
using tPoseidon.Core.Net;

namespace tPoseidon.Core.InterServer;

public sealed record JumpUpRecordRequest(int LevelBefore, int TmLevelBefore);

public static class JumpUpMessages
{
    public static byte[] EncodeStatus(JumpUpStatus status)
    {
        ArgumentNullException.ThrowIfNull(status);
        var w = new PacketWriter(5);
        w.WriteByte(status.AlreadyJumped ? (byte)1 : (byte)0);
        w.WriteInt32(status.HighestLevel);
        return w.ToArray();
    }

    public static JumpUpStatus DecodeStatus(ReadOnlySpan<byte> body)
    {
        var r = new PacketReader(body);
        return new JumpUpStatus(r.ReadByte() != 0, r.ReadInt32());
    }

    public static byte[] EncodeRecord(JumpUpRecordRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var w = new PacketWriter(8);
        w.WriteInt32(request.LevelBefore);
        w.WriteInt32(request.TmLevelBefore);
        return w.ToArray();
    }

    public static JumpUpRecordRequest DecodeRecord(ReadOnlySpan<byte> body)
    {
        var r = new PacketReader(body);
        return new JumpUpRecordRequest(r.ReadInt32(), r.ReadInt32());
    }
}
