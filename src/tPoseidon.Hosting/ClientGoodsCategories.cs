using System.Globalization;
using System.Xml.Linq;
using tPoseidon.Core.Common;

namespace tPoseidon.Hosting;

public sealed record GoodsSubTab(int Code, string Name);

public sealed record GoodsTab(int Code, string Name, IReadOnlyList<GoodsSubTab> SubTabs);

public sealed record GoodsGroup(byte Category, string Name, IReadOnlyList<GoodsTab> Tabs);

public sealed class ClientGoodsCategories
{
    public const string RelativePath = "data/libcmgds_cat.dat";

    private ClientGoodsCategories(IReadOnlyList<GoodsGroup> groups, bool fromClient)
    {
        Groups = groups;
        FromClient = fromClient;
    }

    public IReadOnlyList<GoodsGroup> Groups { get; }

    public bool FromClient { get; }

    public static ClientGoodsCategories Fallback { get; } = new(
        [
            new GoodsGroup(ClientGoodsCatalog.CharacterCategory, "Character goods", [new GoodsTab(ClientGoodsCatalog.CharacterCategory0, "Tab " + ClientGoodsCatalog.CharacterCategory0.ToString(CultureInfo.InvariantCulture), [new GoodsSubTab(ClientGoodsCatalog.CharacterCategory1, "Sub-tab " + ClientGoodsCatalog.CharacterCategory1.ToString(CultureInfo.InvariantCulture))])]),
            new GoodsGroup(ClientGoodsCatalog.CampCategory, "My Camp goods", [new GoodsTab(ClientGoodsCatalog.CampCategory0, "Tab " + ClientGoodsCatalog.CampCategory0.ToString(CultureInfo.InvariantCulture), [new GoodsSubTab(ClientGoodsCatalog.CampCategory1, "Sub-tab " + ClientGoodsCatalog.CampCategory1.ToString(CultureInfo.InvariantCulture))])]),
        ],
        false);

    public GoodsGroup Group(byte category) => Groups.FirstOrDefault(group => group.Category == category) ?? Groups[0];

    public GoodsTab? TabOf(int tabCode) => Groups.SelectMany(group => group.Tabs).FirstOrDefault(tab => tab.Code == tabCode);

    public string NameOf(int tabCode, int subCode)
    {
        var tab = TabOf(tabCode);
        var sub = tab?.SubTabs.FirstOrDefault(candidate => candidate.Code == subCode);
        return tab is null ? $"{tabCode} / {subCode}" : sub is null ? tab.Name : tab.Name + " / " + sub.Name;
    }

    public static ClientGoodsCategories Load(string? clientFolder)
    {
        if (string.IsNullOrWhiteSpace(clientFolder))
        {
            return Fallback;
        }

        var path = ClientFiles.Locate(ClientFiles.Combine(clientFolder, RelativePath));
        if (path is null)
        {
            return Fallback;
        }

        try
        {
            return Parse(ClientGoodsCatalog.Decode(File.ReadAllBytes(path)));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Xml.XmlException)
        {
            throw new HostingException($"The client category file {path} could not be read: {ex.Message}", "Check that the client folder holds an unmodified data/libcmgds_cat.dat.", ex);
        }
    }

    public static ClientGoodsCategories Parse(string xml)
    {
        ArgumentNullException.ThrowIfNull(xml);
        var root = XDocument.Parse(xml).Root ?? throw new HostingException("The client category file has no root element.");
        var groups = new List<GoodsGroup>();
        foreach (var group in root.Elements("Category"))
        {
            var code = Number(group, "CategoryCode");
            var tabs = group.Elements("CategoryA")
                .Select(tab => new GoodsTab(
                    Number(tab, "CategoryCode"),
                    (string?)tab.Attribute("CategoryName") ?? string.Empty,
                    tab.Elements("CategoryB").Select(sub => new GoodsSubTab(Number(sub, "CategoryCode"), (string?)sub.Attribute("CategoryName") ?? string.Empty)).ToList()))
                .ToList();
            groups.Add(new GoodsGroup(code == 2 ? ClientGoodsCatalog.CampCategory : ClientGoodsCatalog.CharacterCategory, (string?)group.Attribute("CategoryName") ?? string.Empty, tabs));
        }

        if (groups.Count == 0)
        {
            throw new HostingException("The client category file lists no categories.");
        }

        return new ClientGoodsCategories(groups, true);
    }

    private static int Number(XElement element, string attribute) =>
        int.TryParse((string?)element.Attribute(attribute), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : 0;
}
