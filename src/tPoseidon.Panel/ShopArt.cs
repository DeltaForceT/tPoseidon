using tPoseidon.Core.Data;
using tPoseidon.Core.Game.Shop;
using tPoseidon.Core.LibConfig;
using tPoseidon.Hosting.GameMaster;
using tPoseidon.Hosting.Shops;

namespace tPoseidon.Panel;

public sealed record ShopPreviewRow(int ItemId, string Name, int? Price, bool Sold, GmArt? Art);

public sealed class ShopArt
{
    private readonly GameCatalog _catalog;
    private Dictionary<int, CatalogNpc>? _npcs;

    public ShopArt(GameCatalog catalog)
    {
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
    }

    public GmArt? Item(int itemId) => _catalog.Items.Find(itemId) is { } item ? GmPickers.Icon(item.Definition) : null;

    public GmArt? Goods(ShopGoods goods)
    {
        ArgumentNullException.ThrowIfNull(goods);
        foreach (var item in goods.Items)
        {
            var camp = goods.Category == 1 ? _catalog.CampItems.FirstOrDefault(entry => entry.Id == item.ItemIndex) : null;
            if ((camp is null ? Item(item.ItemIndex) : GmPickers.CampIcon(camp)) is { } art)
            {
                return art;
            }
        }

        return null;
    }

    public int ItemValue(int itemId) => _catalog.Items.Find(itemId)?.Definition.Value ?? 0;

    public GmArt? Npc(int npcType)
    {
        _npcs ??= _catalog.Npcs.GroupBy(npc => (int)npc.Type).ToDictionary(group => group.Key, group => group.First());
        return _npcs.TryGetValue(npcType, out var npc) ? GmPickers.Sprite(npc.Picture) : null;
    }

    public IReadOnlyList<ShopPreviewRow> Preview(IEnumerable<GoodsView> goods, float mapPriceRate, float sellerPurchaseRate, bool priced)
    {
        ArgumentNullException.ThrowIfNull(goods);
        return goods
            .Select(view => new ShopPreviewRow(
                view.ItemId,
                view.ItemName,
                priced ? Price(view, mapPriceRate, sellerPurchaseRate) : null,
                !view.OutOfStock,
                Item(view.ItemId)))
            .ToList();
    }

    public int Price(GoodsView view, float mapPriceRate, float sellerPurchaseRate)
    {
        ArgumentNullException.ThrowIfNull(view);
        var entry = new ShopGoodsEntry { Table = view.Table, ItemId = view.ItemId, PurchaseRate = view.PurchaseRate, SellingRate = view.SellingRate, OutOfStock = view.OutOfStock };
        return ShopPrices.BuyUnitPrice(mapPriceRate, ItemValue(view.ItemId), entry, sellerPurchaseRate);
    }
}
