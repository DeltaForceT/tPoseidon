using System.Globalization;
using System.Numerics;
using tPoseidon.Core.Data;

namespace tPoseidon.Hosting;

public sealed record ShopGoodsRequest(int GoodsCode, string Name, string Items, int Price, int Hours, byte Category, string Description, bool OnSale = true);

public static class ShopGoodsAdmin
{
    public const byte DefaultItemClass = ChargedItemRules.RareClass;

    public static IReadOnlyList<ShopGoodsItem> ParseItems(string text) => ParseItems(text, DefaultItemClass);

    public static IReadOnlyList<ShopGoodsItem> ParseItems(string text, byte defaultClass)
    {
        ArgumentNullException.ThrowIfNull(text);
        var items = new List<ShopGoodsItem>();
        foreach (var part in text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var itemClass = defaultClass;
            var body = part;
            var at = body.IndexOf('@');
            if (at >= 0)
            {
                itemClass = ParseNumber<byte>(body[(at + 1)..], HostStr.HostShopGoodsAdminNotAnItemClass);
                body = body[..at];
            }

            short count = 1;
            var times = body.IndexOf('x');
            if (times >= 0)
            {
                count = ParseNumber<short>(body[(times + 1)..], HostStr.HostShopGoodsAdminNotAnItemCount);
                body = body[..times];
            }

            if (itemClass is not (MyCampPurchaseRows.CampItemClass or ChargedItemRules.CommonClass or ChargedItemRules.RareClass) || count < 1)
            {
                throw new HostingException(Loc.F(HostStr.HostShopGoodsAdminIsNotAValidItem, part));
            }

            items.Add(new ShopGoodsItem(itemClass, ParseNumber<int>(body, HostStr.HostShopGoodsAdminNotAnItemId), count));
        }

        return items.Count == 0 ? throw new HostingException(Loc.T(HostStr.HostShopGoodsAdminGiveAtLeastOneItem)) : items;
    }

    public static ShopGoods Add(ICashShopStore store, ShopGoodsRequest request)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(request);
        if (request.GoodsCode <= 0) throw new HostingException(Loc.T(HostStr.HostShopGoodsAdminTheGoodsCodeMustBe));
        if (string.IsNullOrWhiteSpace(request.Name)) throw new HostingException(Loc.T(HostStr.HostShopGoodsAdminGiveTheGoodsAName));
        if (request.Price < 0) throw new HostingException(Loc.T(HostStr.HostShopGoodsAdminThePriceCannotBeNegative));
        if (request.Hours is < 0 or > short.MaxValue) throw new HostingException(Loc.T(HostStr.HostShopGoodsAdminTheDurationMustBePermanent));
        if (request.Category > 1) throw new HostingException(Loc.T(HostStr.HostShopGoodsAdminTheCategoryIsCharacterItems));
        var option = new ShopGoodsOption((short)request.Hours, request.Price, request.Hours > 0 ? ChargedItemRules.TimedFlag : (byte)0, (short)request.Hours, true);
        var goods = new ShopGoods(request.GoodsCode, request.Name.Trim(), request.Description.Trim(), request.Category, 1, request.OnSale, ParseItems(request.Items, request.Category == 1 ? MyCampPurchaseRows.CampItemClass : DefaultItemClass), [option]);
        store.SaveGoods(goods);
        return goods;
    }

    public static IReadOnlyList<string> Describe(IReadOnlyList<ShopGoods> goods)
    {
        ArgumentNullException.ThrowIfNull(goods);
        if (goods.Count == 0) return [Loc.T(HostStr.HostShopGoodsAdminTheShopHasNoGoods)];
        return goods.Select(entry =>
        {
            var option = entry.Options.Count > 0 ? entry.Options[0] : null;
            var price = option is null ? Loc.T(HostStr.HostShopGoodsAdminNoPrice) : Loc.F(HostStr.HostShopGoodsAdminCash, option.Price);
            var period = option is { UseHours: > 0 } ? Loc.F(HostStr.HostShopGoodsAdminHours, option.UseHours) : Loc.T(HostStr.HostShopGoodsAdminPermanent);
            var items = string.Join(", ", entry.Items.Select(item => string.Create(CultureInfo.InvariantCulture, $"{item.ItemIndex}x{item.ItemCount}@{item.ItemClass}")));
            var kind = entry.Category == 1 ? Loc.T(HostStr.HostShopGoodsAdminMyCamp) : Loc.T(HostStr.HostClientGoodsCatalogCharacterGoods);
            var state = entry.OnSale ? string.Empty : Loc.T(HostStr.HostShopGoodsAdminOffSale);
            return Loc.F(HostStr.HostShopGoodsAdminItems, entry.GoodsCode, entry.Name, kind, price, period, items, state);
        }).ToList();
    }

    private static T ParseNumber<T>(string text, HostStr notNumber) where T : struct, INumber<T> =>
        T.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var value)
            ? value
            : throw new HostingException(Loc.F(notNumber, text));
}
