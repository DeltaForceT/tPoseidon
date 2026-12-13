using tPoseidon.Core.Data;
using tPoseidon.Core.Game.Shop;
using tPoseidon.Core.LibConfig;
using tPoseidon.Hosting.GameMaster;
using tPoseidon.Hosting.Shops;

namespace tPoseidon.Panel;

public sealed record ShopPreviewRow(int ItemId, string Name, int? Price, bool Sold, GmArt? Art);

public sealed record ItemPick(int Id, string Name, GmArt? Art, byte ItemClass);

public sealed class ShopArt
{
    private readonly GameCatalog _catalog;

    public ShopArt(GameCatalog catalog)
    {
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
    }

    public GmArt? Item(int itemId) => _catalog.Items.Find(itemId) is { } item ? GmPickers.Icon(item.Definition) : null;

    public GmArt? Goods(ShopGoods goods)
    {
        ArgumentNullException.ThrowIfNull(goods);
        return Goods(goods.Items, goods.Category);
    }

    public GmArt? Goods(IReadOnlyList<ShopGoodsItem> items, byte category)
    {
        ArgumentNullException.ThrowIfNull(items);
        foreach (var item in items)
        {
            var camp = category == 1 ? _catalog.CampItems.FirstOrDefault(entry => entry.Id == item.ItemIndex) : null;
            if ((camp is null ? Item(item.ItemIndex) : GmPickers.CampIcon(camp)) is { } art)
            {
                return art;
            }
        }

        return null;
    }

    public IReadOnlyList<ItemPick> FindItems(string text, bool camp, int limit)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (camp)
        {
            return _catalog.FindCampItems(text).Take(limit).Select(item => new ItemPick(item.Id, item.Name, GmPickers.CampIcon(item), MyCampPurchaseRows.CampItemClass)).ToList();
        }

        return _catalog.FindItems(text, null)
            .Take(limit)
            .Select(item => new ItemPick(item.Id, item.Name, GmPickers.Icon(item.Definition), item.Definition.Class == ItemParamEntry.StackableClass ? ChargedItemRules.CommonClass : ChargedItemRules.RareClass))
            .ToList();
    }

    public int ItemValue(int itemId) => _catalog.Items.Find(itemId)?.Definition.Value ?? 0;

    public GmArt? Npc(int npcType) => GmPickers.Sprite(_catalog.CharacterFile(npcType));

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
