using tPoseidon.Core.Data;
using tPoseidon.Core.Net;

namespace tPoseidon.Core.InterServer;

public static class ProfileMessages
{
    public const int FixedLength = 1 + 8 + 4 + 1 + 4 + 4 + 2 + 2;
    public const int UidLimit = 400;

    public static byte[] EncodeRequest(ProfileRequest request)
    {
        var uids = request.Uids ?? Array.Empty<ulong>();
        var w = new PacketWriter(FixedLength + uids.Count * 8);
        w.WriteByte((byte)request.Op);
        w.WriteUInt64(request.Uid);
        w.WriteInt32(request.Id);
        w.WriteByte(request.ItemClass);
        w.WriteInt32(request.Value);
        w.WriteInt32(request.Extra);
        w.WriteUInt16(request.Count);
        w.WriteUInt16((ushort)Math.Min(uids.Count, UidLimit));
        for (var i = 0; i < uids.Count && i < UidLimit; i++) w.WriteUInt64(uids[i]);
        return w.ToArray();
    }

    public static ProfileRequest? DecodeRequest(ReadOnlySpan<byte> body)
    {
        if (body.Length < FixedLength) return null;
        var r = new PacketReader(body);
        var op = r.ReadByte();
        if (!Enum.IsDefined((ProfileOp)op)) return null;
        var uid = r.ReadUInt64();
        var id = r.ReadInt32();
        var itemClass = r.ReadByte();
        var value = r.ReadInt32();
        var extra = r.ReadInt32();
        var count = r.ReadUInt16();
        var listed = r.ReadUInt16();
        if (listed > UidLimit || body.Length < FixedLength + listed * 8) return null;
        var uids = new ulong[listed];
        for (var i = 0; i < listed; i++) uids[i] = r.ReadUInt64();
        return new ProfileRequest((ProfileOp)op, uid, id, itemClass, value, extra, count, uids);
    }

    public static byte[] EncodeDone(ProfileResult result)
    {
        var w = new PacketWriter(10);
        w.WriteInt64(result.Value);
        w.WriteUInt16(result.Count);
        return w.ToArray();
    }

    public static byte[] EncodeRefused(ProfileError error) => [(byte)error];

    public static ProfileResult DecodeDone(ReadOnlySpan<byte> body)
    {
        if (body.Length < 10) return ProfileResult.Refused(ProfileError.StoreFailed);
        var r = new PacketReader(body);
        var value = r.ReadInt64();
        return ProfileResult.Done(value, r.ReadUInt16());
    }

    public static ProfileResult DecodeRefused(ReadOnlySpan<byte> body) =>
        ProfileResult.Refused(body.Length > 0 && Enum.IsDefined((ProfileError)body[0]) && body[0] != 0 ? (ProfileError)body[0] : ProfileError.StoreFailed);
}
