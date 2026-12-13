using tPoseidon.Core.DataCatalog;
using tPoseidon.Core.LibConfig;
using tPoseidon.Hosting.GameMaster;

namespace tPoseidon.Hosting.Shops;

public sealed record ShopMap(ushort Id, string Name, string ShopTable, string SkillShopTable, float BaseRate);

public sealed class ShopsSource
{
    private readonly Func<IReadOnlySet<string>, IReadOnlyList<ShopGoodsEntry>> _loadGoods;
    private readonly Func<ushort, int, IReadOnlyList<ushort>> _points;
    private readonly Func<ushort, ushort, int, bool> _hasPoint;

    public ShopsSource(
        IReadOnlyList<ShopMap> maps,
        IReadOnlyList<ShopZoneEntry> shops,
        IReadOnlyList<SkillShopZoneEntry> skillShops,
        Func<IReadOnlySet<string>, IReadOnlyList<ShopGoodsEntry>> loadGoods,
        Func<ushort, int, IReadOnlyList<ushort>> points,
        Func<ushort, ushort, int, bool> hasPoint,
        GameCatalog catalog)
    {
        Maps = maps ?? throw new ArgumentNullException(nameof(maps));
        Shops = shops ?? throw new ArgumentNullException(nameof(shops));
        SkillShops = skillShops ?? throw new ArgumentNullException(nameof(skillShops));
        _loadGoods = loadGoods ?? throw new ArgumentNullException(nameof(loadGoods));
        _points = points ?? throw new ArgumentNullException(nameof(points));
        _hasPoint = hasPoint ?? throw new ArgumentNullException(nameof(hasPoint));
        Catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
    }

    public IReadOnlyList<ShopMap> Maps { get; }

    public IReadOnlyList<ShopZoneEntry> Shops { get; }

    public IReadOnlyList<SkillShopZoneEntry> SkillShops { get; }

    public GameCatalog Catalog { get; }

    public Func<ushort, ushort, int, (int X, int Y)?> PointAt { get; init; } = (_, _, _) => null;

    public IReadOnlyList<ShopGoodsEntry> LoadGoods(IReadOnlySet<string> tables) => _loadGoods(tables);

    public IReadOnlyList<ushort> PointIds(ushort mapId, int pointType) => _points(mapId, pointType);

    public bool HasPoint(ushort mapId, ushort posId, int pointType) => _hasPoint(mapId, posId, pointType);

    public static ShopsSource Load(string libconfigPath, string mapDirectory, InstallPaths? paths = null, HostSettings? settings = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(libconfigPath);
        ArgumentException.ThrowIfNullOrEmpty(mapDirectory);
        var catalog = tPoseidon.Hosting.Content.HostingContent.Catalog(libconfigPath, paths, settings);
        var rates = catalog.Maps.ToShopPriceRates().GroupBy(rate => rate.MapId).ToDictionary(group => group.Key, group => group.First().ShopPriceRate);
        var maps = catalog.Maps.ToMapInfo()
            .GroupBy(map => map.Id)
            .Select(group => group.First())
            .Where(map => map.ShopTable.Length > 0 || map.SkillShopTable.Length > 0)
            .Select(map => new ShopMap(map.Id, map.Name.Trim(), map.ShopTable, map.SkillShopTable, rates.GetValueOrDefault(map.Id)))
            .OrderBy(map => map.Id)
            .ToList();
        var allMaps = catalog.Maps.ToMapInfo().ToList();
        var shopPoints = Md3PointCatalog.Load(allMaps.Where(map => map.ShopTable.Length > 0), mapDirectory, MapPointTypes.Shop);
        var skillPoints = Md3PointCatalog.Load(allMaps.Where(map => map.SkillShopTable.Length > 0), mapDirectory, MapPointTypes.SkillShop);
        return new ShopsSource(
            maps,
            catalog.Shops.ShopZoneTables,
            catalog.Shops.SkillShopZoneTables,
            tables => catalog.Shops.ShopGoods(tables),
            (mapId, type) => (type == MapPointTypes.SkillShop ? skillPoints : shopPoints).IdsOnMap(mapId),
            (mapId, posId, type) => (type == MapPointTypes.SkillShop ? skillPoints : shopPoints).TryGet(mapId, posId, out _),
            GameCatalog.Load(libconfigPath, paths, settings))
        {
            PointAt = (mapId, posId, type) => (type == MapPointTypes.SkillShop ? skillPoints : shopPoints).TryGet(mapId, posId, out var point) ? ((int)point.X, (int)point.Y) : null,
        };
    }
}
