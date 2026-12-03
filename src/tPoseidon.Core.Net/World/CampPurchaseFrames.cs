using tPoseidon.Core.Data;

namespace tPoseidon.Core.Net.World;

public static class CampPurchaseFrames
{
    public const ushort BoughtListCancelled = 0x0183;
    public const ushort BoughtListCampCancelled = 0x0186;
    public const ushort LatestBoughtRequest = 0x0220;
    public const ushort LatestBought = 0x0221;
    public const ushort LatestBoughtEmpty = 0x0222;
    public const ushort PrepareRequest = 0x0223;
    public const ushort PrepareOk = 0x0224;
    public const ushort PrepareFailed = 0x0225;

    public static byte[] LatestBoughtList(IReadOnlyList<MyCampItem> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        var count = Math.Min(items.Count, ushort.MaxValue);
        var w = new PacketWriter(2 + count * 10);
        w.WriteUInt16((ushort)count);
        for (var i = 0; i < count; i++)
        {
            w.WriteUInt64(items[i].ItemUid);
            w.WriteUInt16((ushort)items[i].ItemIndex);
        }

        return w.ToArray();
    }
}
