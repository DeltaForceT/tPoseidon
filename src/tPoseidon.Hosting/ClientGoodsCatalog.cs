using System.Globalization;
using System.Text;
using System.Xml.Linq;
using tPoseidon.Core.Data;
using tPoseidon.Core.LibConfig;

namespace tPoseidon.Hosting;

public sealed record GoodsCatalogOutcome(byte[] File, int Enabled, int Added, int Disabled)
{
    public int OnSale => Enabled + Added;
}

public sealed record ClientGoodsEntry(int GoodsCode, string Name, string Description, byte Category, int Tab, int Sub, short SetCount, bool StockOnSale, int Price, int Hours, IReadOnlyList<ShopGoodsItem> Items);

public static class ClientGoodsCatalog
{
    public const string RelativePath = "data/libcmgds.dat";
    public const byte CharacterCategory = 0;
    public const byte CampCategory = 1;
    public const int CharacterCategory0 = 11;
    public const int CharacterCategory1 = 101;
    public const int CampCategory0 = 21;
    public const int CampCategory1 = 201;
    public const int LineCapacity = 2047;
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
        var root = document.Root ?? throw new HostingException(Loc.T(HostStr.HostClientGoodsCatalogTheClientGoodsFileHas));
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
            var made = NewGoods(entry, option, today, ref nextListCode);
            if (layout?.Wearers.GetValueOrDefault(entry.GoodsCode) is { } wearer) wearer.Mark(made);
            section.Add(made);
            added++;
        }

        if (layout is { Goods.Count: > 0 }) Arrange(sections, goods, layout);
        foreach (var section in sections.Values) section.SetAttributeValue("count", section.Elements("GOODS").Count().ToString(CultureInfo.InvariantCulture));
        var xml = document.ToString(SaveOptions.DisableFormatting);
        var text = "<?xml version=\"1.0\" encoding=\"utf-8\"?>" + xml;
        var file = Encode(new UTF8Encoding(false).GetBytes(text));
        Validate(file);
        return new GoodsCatalogOutcome(file, enabled, added, disabled);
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

    public static IReadOnlyList<ClientGoodsEntry> Entries(byte[] baseFile)
    {
        ArgumentNullException.ThrowIfNull(baseFile);
        var entries = new List<ClientGoodsEntry>();
        var seen = new HashSet<int>();
        foreach (var element in XDocument.Parse(Decode(baseFile)).Descendants("GOODS"))
        {
            var code = Number(element, "goods_code");
            if (!seen.Add(code)) continue;
            var category = element.Parent?.Name.LocalName == CampSection ? CampCategory : CharacterCategory;
            var items = element.Elements("GOODS_LIST")
                .Select(item => new ShopGoodsItem((byte)Math.Clamp(Number(item, "item_class"), 0, byte.MaxValue), Number(item, "item_index"), (short)Math.Clamp(Number(item, "item_count"), 0, short.MaxValue)))
                .ToList();
            entries.Add(new ClientGoodsEntry(
                code,
                (string?)element.Attribute("goods_name") ?? string.Empty,
                (string?)element.Attribute("goods_desc") ?? string.Empty,
                category,
                Number(element, "goods_category0"),
                Number(element, "goods_category1"),
                (short)Math.Clamp(Number(element, "goods_set_count"), 0, short.MaxValue),
                Number(element, "goods_issell") != 0,
                Number(element, "goods_cash_price"),
                Number(element, "goods_limit_time"),
                items));
        }

        return entries;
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
                    throw new HostingException(Loc.F(HostStr.HostClientGoodsCatalogGoodsIsPlacedInTab, code, tab, sub, (category == CampCategory ? Loc.T(HostStr.HostShopGoodsAdminMyCamp) : Loc.T(HostStr.HostClientGoodsCatalogCharacterGoods))));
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
        var lines = new MemoryStream(plain.Length + plain.Length / LineCapacity + LibConfigDatEncryptor.BlockBytes);
        var offset = 0;
        while (plain.Length - offset >= LineCapacity)
        {
            lines.Write(plain, offset, LineCapacity);
            lines.WriteByte(0);
            offset += LineCapacity;
        }

        if (offset < plain.Length)
        {
            lines.Write(plain, offset, plain.Length - offset);
            lines.WriteByte((byte)'\n');
            while (lines.Length % LibConfigDatEncryptor.BlockBytes != 0) lines.WriteByte(0);
        }

        return LibConfigDatEncryptor.EncryptPadded(lines.ToArray(), ItemRechargeCatalog.Key)[1..];
    }

    public static IReadOnlyList<byte[]> ReadLines(byte[] file)
    {
        ArgumentNullException.ThrowIfNull(file);
        if (file.Length == 0 || file.Length % LibConfigDatEncryptor.BlockBytes != 0)
        {
            throw new InvalidDataException("The goods file is not a whole number of 8-byte blocks.");
        }

        var plain = LibConfigDatDecryptor.DecryptBlocks(file, ItemRechargeCatalog.Key);
        var lines = new List<byte[]>();
        var line = new List<byte>(LineCapacity + 1);
        for (var block = 0; block < plain.Length; block += LibConfigDatEncryptor.BlockBytes)
        {
            for (var index = 0; index < LibConfigDatEncryptor.BlockBytes && plain[block + index] != 0; index++) line.Add(plain[block + index]);
            if (line.Count > LineCapacity)
            {
                throw new InvalidDataException($"A goods file line passes {LineCapacity} bytes at offset {block}; the client line buffer holds {LineCapacity}.");
            }

            var last = plain[block + LibConfigDatEncryptor.BlockBytes - 1];
            if (last != 0 && last != (byte)'\n') continue;
            lines.Add(line.ToArray());
            line.Clear();
        }

        if (line.Count > 0) throw new InvalidDataException("The goods file ends inside a line the client never hands to its parser.");
        return lines;
    }

    public static void Validate(byte[] file)
    {
        var lines = ReadLines(file);
        var text = new MemoryStream();
        foreach (var line in lines) text.Write(line);
        var document = XDocument.Parse(Encoding.UTF8.GetString(text.ToArray()));
        var root = document.Root ?? throw new HostingException(Loc.T(HostStr.HostClientGoodsCatalogTheClientGoodsFileHas));
        foreach (var name in new[] { CharacterSection, CampSection })
        {
            if (root.Element(name) is null) throw new HostingException(Loc.F(HostStr.HostClientGoodsCatalogTheClientGoodsFileHas2, name));
        }
    }

    private static XElement Section(XElement root, string name) => root.Element(name) ?? throw new HostingException(Loc.F(HostStr.HostClientGoodsCatalogTheClientGoodsFileHas2, name));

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
