using System.Globalization;
using System.Text;
using System.Xml.Linq;
using tPoseidon.Core.Data;
using tPoseidon.Core.LibConfig;

namespace tPoseidon.Hosting;

public sealed record GoodsCatalogOutcome(byte[] File, int Enabled, int Added, int Disabled);

public static class ClientGoodsCatalog
{
    public const string RelativePath = "data/libcmgds.dat";
    public const byte CharacterCategory = 0;
    public const byte CampCategory = 1;
    public const int CharacterCategory0 = 11;
    public const int CharacterCategory1 = 101;
    public const int CampCategory0 = 21;
    public const int CampCategory1 = 201;
    private const string CharacterSection = "CHARACTER";
    private const string CampSection = "MYCAMP";

    public static string Decode(byte[] file)
    {
        ArgumentNullException.ThrowIfNull(file);
        var text = Encoding.UTF8.GetString(LibConfigDatDecryptor.DecryptBody(file, ItemRechargeCatalog.Key));
        var end = text.LastIndexOf('>');
        return end < 0 ? string.Empty : text[..(end + 1)];
    }

    public static GoodsCatalogOutcome Generate(byte[] baseFile, IReadOnlyList<ShopGoods> goods, DateTime today, MyShopLayout? layout = null)
    {
        ArgumentNullException.ThrowIfNull(baseFile);
        ArgumentNullException.ThrowIfNull(goods);
        var document = XDocument.Parse(Decode(baseFile));
        var root = document.Root ?? throw new HostingException("The client goods file has no root element.");
        var sections = new Dictionary<byte, XElement>
        {
            [CharacterCategory] = Section(root, CharacterSection),
            [CampCategory] = Section(root, CampSection),
        };
        var existing = root.Descendants("GOODS").GroupBy(element => Number(element, "goods_code")).ToDictionary(group => group.Key, group => group.First());
        var nextListCode = root.Descendants("GOODS_LIST").Select(element => Number(element, "goods_list_code")).DefaultIfEmpty(0).Max() + 1;
        var enabled = 0;
        var added = 0;
        var disabled = 0;
        foreach (var entry in goods)
        {
            var option = entry.Options.FirstOrDefault(candidate => candidate.DefaultDisplay) ?? (entry.Options.Count > 0 ? entry.Options[0] : null);
            if (existing.TryGetValue(entry.GoodsCode, out var element))
            {
                if (entry.OnSale)
                {
                    element.SetAttributeValue("goods_issell", "1");
                    if (option is not null) SetPrice(element, option);
                    enabled++;
                }
                else
                {
                    element.SetAttributeValue("goods_issell", "0");
                    disabled++;
                }

                continue;
            }

            if (!entry.OnSale) continue;
            var section = sections[entry.Category == CampCategory ? CampCategory : CharacterCategory];
            section.Add(NewGoods(entry, option, today, ref nextListCode));
            added++;
        }

        if (layout is { IsEmpty: false }) Arrange(sections, goods, layout);
        foreach (var section in sections.Values) section.SetAttributeValue("count", section.Elements("GOODS").Count().ToString(CultureInfo.InvariantCulture));
        var xml = document.ToString(SaveOptions.DisableFormatting);
        var text = "<?xml version=\"1.0\" encoding=\"utf-8\"?>" + xml;
        return new GoodsCatalogOutcome(Encode(new UTF8Encoding(false).GetBytes(text)), enabled, added, disabled);
    }

    public static IReadOnlyDictionary<int, (int Category0, int Category1)> Placements(byte[] baseFile)
    {
        ArgumentNullException.ThrowIfNull(baseFile);
        var placements = new Dictionary<int, (int, int)>();
        foreach (var element in XDocument.Parse(Decode(baseFile)).Descendants("GOODS"))
        {
            placements.TryAdd(Number(element, "goods_code"), (Number(element, "goods_category0"), Number(element, "goods_category1")));
        }

        return placements;
    }

    private static void Arrange(Dictionary<byte, XElement> sections, IReadOnlyList<ShopGoods> goods, MyShopLayout layout)
    {
        var categoryOf = goods.GroupBy(entry => entry.GoodsCode).ToDictionary(group => group.Key, group => group.First().Category == CampCategory ? CampCategory : CharacterCategory);
        foreach (var (category, section) in sections)
        {
            var all = section.Elements("GOODS").ToList();
            var slots = new List<int>();
            for (var index = 0; index < all.Count; index++)
            {
                var code = Number(all[index], "goods_code");
                if (categoryOf.TryGetValue(code, out var own) && own == category) slots.Add(index);
            }

            if (slots.Count == 0) continue;
            var managed = slots.Select(index => all[index]).ToList();
            foreach (var element in managed)
            {
                var code = Number(element, "goods_code");
                if (layout.PlacementOf(code) is not { Category0: { } tab, Category1: { } sub }) continue;
                if (!MyShopLayout.TabFits(category, tab, sub))
                {
                    throw new HostingException($"Goods {code} is placed in tab {tab} / {sub}, which is not a tab of the {(category == CampCategory ? "My Camp" : "character")} goods.");
                }

                element.SetAttributeValue("goods_category0", tab.ToString(CultureInfo.InvariantCulture));
                element.SetAttributeValue("goods_category1", sub.ToString(CultureInfo.InvariantCulture));
            }

            var ranked = managed
                .Select((element, position) => (Element: element, Position: position, Rank: layout.Rank(Number(element, "goods_code"))))
                .OrderBy(entry => entry.Rank < 0 ? int.MaxValue : entry.Rank)
                .ThenBy(entry => entry.Position)
                .Select(entry => entry.Element)
                .ToList();
            var result = new List<XElement>(all);
            for (var slot = 0; slot < slots.Count; slot++) result[slots[slot]] = ranked[slot];
            foreach (var element in all) element.Remove();
            section.Add(result);
        }
    }

    public static byte[] Encode(byte[] plain)
    {
        ArgumentNullException.ThrowIfNull(plain);
        var padded = new byte[(plain.Length + LibConfigDatEncryptor.BlockBytes - 1) / LibConfigDatEncryptor.BlockBytes * LibConfigDatEncryptor.BlockBytes];
        plain.CopyTo(padded, 0);
        return LibConfigDatEncryptor.EncryptPadded(padded, ItemRechargeCatalog.Key)[1..];
    }

    private static XElement Section(XElement root, string name) => root.Element(name) ?? throw new HostingException($"The client goods file has no {name} section.");

    private static void SetPrice(XElement element, ShopGoodsOption option)
    {
        var price = option.Price.ToString(CultureInfo.InvariantCulture);
        element.SetAttributeValue("goods_cash_price", price);
        element.SetAttributeValue("goods_discount_price", price);
    }

    private static XElement NewGoods(ShopGoods goods, ShopGoodsOption? option, DateTime today, ref int nextListCode)
    {
        var camp = goods.Category == CampCategory;
        var hours = option?.UseHours ?? 0;
        var price = (option?.Price ?? 0).ToString(CultureInfo.InvariantCulture);
        var element = new XElement("GOODS",
            new XAttribute("goods_code", goods.GoodsCode.ToString(CultureInfo.InvariantCulture)),
            new XAttribute("goods_name", goods.Name),
            new XAttribute("goods_desc", goods.Description),
            new XAttribute("goods_set_count", goods.SetCount.ToString(CultureInfo.InvariantCulture)),
            new XAttribute("goods_limit_use", hours > 0 ? "1" : "0"),
            new XAttribute("goods_limit_time", hours.ToString(CultureInfo.InvariantCulture)),
            new XAttribute("goods_cash_price", price),
            new XAttribute("goods_shop_new", "1"),
            new XAttribute("goods_shop_popular", "0"),
            new XAttribute("goods_category", camp ? "2" : "1"),
            new XAttribute("goods_category0", (camp ? CampCategory0 : CharacterCategory0).ToString(CultureInfo.InvariantCulture)),
            new XAttribute("goods_category1", (camp ? CampCategory1 : CharacterCategory1).ToString(CultureInfo.InvariantCulture)),
            new XAttribute("goods_category2", "0"),
            new XAttribute("goods_limit_desc", "No Character Restriction"),
            new XAttribute("goods_char_level", "0"),
            new XAttribute("goods_char_sex", "0"),
            new XAttribute("goods_char_type", "0"),
            new XAttribute("goods_issell", "1"),
            new XAttribute("goods_created", today.ToString("yyyyMMdd", CultureInfo.InvariantCulture)),
            new XAttribute("goods_filtercode1", "0"),
            new XAttribute("goods_filtercode2", "0"),
            new XAttribute("goods_filtercode3", "0"),
            new XAttribute("goods_filtercode4", "0"),
            new XAttribute("goods_filterlevel", "0"),
            new XAttribute("goods_discount_price", price),
            new XAttribute("discount_start_date", "1900-01-01 00:00:00"),
            new XAttribute("discount_end_date", "1900-01-01 00:00:00"),
            new XAttribute("discount_display_date", string.Empty));
        foreach (var item in goods.Items)
        {
            var code = nextListCode++.ToString(CultureInfo.InvariantCulture);
            element.Add(new XElement("GOODS_LIST",
                new XAttribute("item_index", item.ItemIndex.ToString(CultureInfo.InvariantCulture)),
                new XAttribute("goods_name", goods.Name),
                new XAttribute("item_count", item.ItemCount.ToString(CultureInfo.InvariantCulture)),
                new XAttribute("item_class", item.ItemClass.ToString(CultureInfo.InvariantCulture)),
                new XAttribute("preview_w", string.Empty),
                new XAttribute("preview_y", string.Empty),
                new XAttribute("preview_z", string.Empty),
                new XAttribute("preview_d", string.Empty),
                new XAttribute("goods_list_code", code),
                new XAttribute("parents_list_code", code)));
        }

        return element;
    }

    private static int Number(XElement element, string attribute) =>
        int.TryParse((string?)element.Attribute(attribute), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : 0;
}
