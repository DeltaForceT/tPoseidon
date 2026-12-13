using tPoseidon.Core.Net.World;

namespace tPoseidon.Core.Net.Dialogs;

public static class TutorialFrames
{
    public const ushort CourseText = 0x020F;
    public const ushort TeleportBegin = 0x0210;
    public const ushort CourseProgress = 0x0212;
    public const ushort CourseLocator = 0x0213;
    public const ushort CourseLocatorClear = 0x0214;
    public const ushort TeleportDone = 0x0219;
    public const ushort CourseNotice = 0x021A;
    public const ushort NoLocatorType = 0xFF;

    public static byte[] Text(string text) => QuestFrames.Text(text);

    public static byte[] Progress(int counter)
    {
        var w = new PacketWriter(1);
        w.WriteByte((byte)counter);
        return w.ToArray();
    }

    public static byte[] Locator(ushort entityId, uint npcType)
    {
        var w = new PacketWriter(6);
        w.WriteUInt16(entityId);
        w.WriteUInt32(npcType);
        return w.ToArray();
    }

    public static byte[] LocatorNone() => Locator(0, NoLocatorType);

    public static byte[] LocatorClear(ushort entityId)
    {
        var w = new PacketWriter(2);
        w.WriteUInt16(entityId);
        return w.ToArray();
    }

    public static byte[] Notice(uint kind)
    {
        var w = new PacketWriter(4);
        w.WriteUInt32(kind);
        return w.ToArray();
    }
}
