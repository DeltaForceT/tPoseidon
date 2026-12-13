using tPoseidon.Core.Common;

namespace tPoseidon.Core.Net.World;

public static class PresentBoxFrames
{
    public const Opcode OpenRequest = (Opcode)0x0503;
    public const Opcode Opened = (Opcode)0x0504;
    public const Opcode Refused = (Opcode)0x0505;
    public const int OpenRequestSize = sizeof(ulong);

    public const ushort WrongItem = 1;
    public const ushort TooHeavy = 2;
    public const ushort NoFreeSlot = 3;
    public const ushort Failed = 4;

    public static bool TryReadOpen(ReadOnlySpan<byte> payload, out ulong boxUid)
    {
        boxUid = 0;
        if (payload.Length < OpenRequestSize) return false;
        boxUid = new PacketReader(payload).ReadUInt64();
        return true;
    }

    public static byte[] Refusal(ushort code)
    {
        var w = new PacketWriter(sizeof(ushort));
        w.WriteUInt16(code);
        return w.ToArray();
    }

    public static byte[] Result(IReadOnlyList<BagOperation> operations) => QuestResultFrames.ItemOperations(operations);
}
