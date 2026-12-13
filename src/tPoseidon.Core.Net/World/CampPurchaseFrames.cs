using tPoseidon.Core.Data;

namespace tPoseidon.Core.Net.World;

public static class CampPurchaseFrames
{
    public const ushort BoughtListCancelled = 0x0183;
    public const ushort BoughtListCampCancelled = 0x0186;
    public const ushort RetrieveResetItemRequest = 0x01B6;
    public const ushort NewListRequest = 0x018A;
    public const ushort NewList = 0x018B;
    public const ushort NewListFailed = 0x018C;
    public const int NewListMaxRows = 0x378;
    public const ushort LatestBoughtRequest = 0x0220;
    public const ushort LatestBought = 0x0221;
    public const ushort LatestBoughtEmpty = 0x0222;
    public const ushort PrepareRequest = 0x0223;
    public const ushort PrepareOk = 0x0224;
    public const ushort PrepareFailed = 0x0225;

    public static uint PackedDate(DateTimeOffset when)
    {
        var local = when.ToLocalTime();
        return (uint)(local.Year % 100) * 0x1000000u + (uint)local.Month * 0x10000u + (uint)local.Day * 0x100u + (uint)local.Hour;
    }

    public static byte[] NewItemList(IReadOnlyList<MyCampItem> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        var count = Math.Min(items.Count, NewListMaxRows);
        var w = new PacketWriter(2 + count * 18);
        w.WriteUInt16((ushort)count);
        for (var i = 0; i < count; i++)
        {
            w.WriteUInt64(items[i].ItemUid);
            w.WriteUInt16((ushort)items[i].ItemIndex);
            var packed = PackedDate(items[i].ItemBuyDate);
            w.WriteUInt32(packed);
            w.WriteUInt32(packed);
        }

        return w.ToArray();
    }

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
