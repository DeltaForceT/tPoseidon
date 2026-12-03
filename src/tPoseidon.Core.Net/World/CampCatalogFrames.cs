using System.Buffers.Binary;
using tPoseidon.Core.Common;

namespace tPoseidon.Core.Net.World;

public static class CampCatalogFrames
{
    public const ushort SmallListRequest = 0x01A2;
    public const ushort SmallList = 0x01A3;
    public const ushort SmallListFailed = 0x01A4;
    public const ushort MaxSmallCategory = 0x19;

    public static (Opcode Opcode, byte[] Payload) AnswerSmallList(ReadOnlySpan<byte> request)
    {
        var category = request.Length >= 2 ? BinaryPrimitives.ReadUInt16LittleEndian(request) : (ushort)0;
        var page = request.Length >= 4 ? BinaryPrimitives.ReadUInt16LittleEndian(request[2..]) : (ushort)0;
        if (category > MaxSmallCategory) return ((Opcode)SmallListFailed, []);
        var w = new PacketWriter(6);
        w.WriteUInt16(category);
        w.WriteUInt16(page);
        w.WriteUInt16(0);
        return ((Opcode)SmallList, w.ToArray());
    }
}
