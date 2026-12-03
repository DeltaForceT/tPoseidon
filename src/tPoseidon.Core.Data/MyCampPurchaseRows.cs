namespace tPoseidon.Core.Data;

public sealed record MyCampPurchaseRow(int ItemIndex, short UseHours, byte Flag, int SellCode, byte SellType);

public static class MyCampPurchaseRows
{
    public const byte CampItemClass = 0;

    public static IReadOnlyList<MyCampPurchaseRow> For(ShopGoodsItem item, ShopGoodsOption option, int sellCode, CashSellType sellType)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(option);
        if (item.ItemClass != CampItemClass) return [];
        var rows = new List<MyCampPurchaseRow>(Math.Max((int)item.ItemCount, 0));
        for (var copy = 0; copy < item.ItemCount; copy++)
        {
            rows.Add(new MyCampPurchaseRow(item.ItemIndex, option.UseHours, option.LimitFlag, sellCode, (byte)sellType));
        }

        return rows;
    }
}
