using tPoseidon.Core.Data;
using tPoseidon.Core.Net;

namespace tPoseidon.Core.InterServer;

public static class InspectMessages
{
    public const int RequestLength = 1 + 1 + 8 + 4 + 1 + 1 + 2 + 8;

    public static byte[] EncodeRequest(InspectRequest request)
    {
        var w = new PacketWriter(RequestLength);
        w.WriteByte((byte)request.Op);
        w.WriteByte((byte)request.Place);
        w.WriteUInt64(request.ItemUid);
        w.WriteInt32(request.ItemIndex);
        w.WriteByte(request.ItemClass);
        w.WriteByte(request.Stackable ? (byte)1 : (byte)0);
        w.WriteUInt16(request.Count);
        w.WriteInt64(request.Amount);
        return w.ToArray();
    }

    public static InspectRequest? DecodeRequest(ReadOnlySpan<byte> body)
    {
        if (body.Length < RequestLength) return null;
        var r = new PacketReader(body);
        var op = r.ReadByte();
        var place = r.ReadByte();
        if (!Enum.IsDefined((InspectOp)op) || !Enum.IsDefined((InspectPlace)place)) return null;
        return new InspectRequest((InspectOp)op, (InspectPlace)place, r.ReadUInt64(), r.ReadInt32(), r.ReadByte(), r.ReadByte() != 0, r.ReadUInt16(), r.ReadInt64());
    }

    public static byte[] EncodeDone(InspectResult result)
    {
        var w = new PacketWriter(10);
        w.WriteInt64(result.Value);
        w.WriteUInt16(result.Count);
        return w.ToArray();
    }

    public static byte[] EncodeRefused(InspectError error) => [(byte)error];

    public static InspectResult DecodeDone(ReadOnlySpan<byte> body)
    {
        if (body.Length < 10) return InspectResult.Refused(InspectError.StoreFailed);
        var r = new PacketReader(body);
        var value = r.ReadInt64();
        return InspectResult.Done(value, r.ReadUInt16());
    }

    public static InspectResult DecodeRefused(ReadOnlySpan<byte> body) =>
        InspectResult.Refused(body.Length > 0 && Enum.IsDefined((InspectError)body[0]) && body[0] != 0 ? (InspectError)body[0] : InspectError.StoreFailed);
}
