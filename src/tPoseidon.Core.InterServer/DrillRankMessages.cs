using tPoseidon.Core.Net;

namespace tPoseidon.Core.InterServer;

public static class DrillRankMessages
{
    public const int BodySize = 8 + 4 + 4;

    public static byte[] Encode(ulong characterId, uint depthSum, uint finds)
    {
        var writer = new PacketWriter(BodySize);
        writer.WriteUInt64(characterId);
        writer.WriteUInt32(depthSum);
        writer.WriteUInt32(finds);
        return writer.ToArray();
    }

    public static (ulong CharacterId, uint DepthSum, uint Finds) Decode(ReadOnlySpan<byte> body)
    {
        var reader = new PacketReader(body);
        return (reader.ReadUInt64(), reader.ReadUInt32(), reader.ReadUInt32());
    }
}
