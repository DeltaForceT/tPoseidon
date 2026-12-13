using tPoseidon.Core.Net;

namespace tPoseidon.Core.InterServer;

public sealed record CoupleSkillInsert(ulong CoupleCode, bool Female, ushort SkillId);

public static class CoupleSkillMessages
{
    public const int BodySize = 8 + 1 + 2;

    public static byte[] Encode(CoupleSkillInsert insert)
    {
        ArgumentNullException.ThrowIfNull(insert);
        var writer = new PacketWriter(BodySize);
        writer.WriteUInt64(insert.CoupleCode);
        writer.WriteByte(insert.Female ? (byte)1 : (byte)0);
        writer.WriteUInt16(insert.SkillId);
        return writer.ToArray();
    }

    public static CoupleSkillInsert Decode(ReadOnlySpan<byte> body)
    {
        var reader = new PacketReader(body);
        return new CoupleSkillInsert(reader.ReadUInt64(), reader.ReadByte() != 0, reader.ReadUInt16());
    }
}
