namespace tPoseidon.Core.Net.World;

public static class BossAreaFrames
{
    public const ushort ProhibitOpcode = 0x039D;
    public const ushort NoticeOpcode = 0x039E;

    public static byte[] Prohibit(uint id)
    {
        var w = new PacketWriter(4);
        w.WriteUInt32(id);
        return w.ToArray();
    }

    public static byte[] Notice(uint id, bool flag)
    {
        var w = new PacketWriter(5);
        w.WriteUInt32(id);
        w.WriteByte(flag ? (byte)1 : (byte)0);
        return w.ToArray();
    }
}
