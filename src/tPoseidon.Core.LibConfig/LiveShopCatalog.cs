using System.Collections;

namespace tPoseidon.Core.LibConfig;

public sealed class SwappableDictionary<TKey, TValue> : IReadOnlyDictionary<TKey, TValue> where TKey : notnull
{
    private IReadOnlyDictionary<TKey, TValue> _current;

    public SwappableDictionary(IReadOnlyDictionary<TKey, TValue> initial)
    {
        _current = initial ?? throw new ArgumentNullException(nameof(initial));
    }

    public void Replace(IReadOnlyDictionary<TKey, TValue> next) => Volatile.Write(ref _current, next ?? throw new ArgumentNullException(nameof(next)));

    public TValue this[TKey key] => Volatile.Read(ref _current)[key];
    public IEnumerable<TKey> Keys => Volatile.Read(ref _current).Keys;
    public IEnumerable<TValue> Values => Volatile.Read(ref _current).Values;
    public int Count => Volatile.Read(ref _current).Count;
    public bool ContainsKey(TKey key) => Volatile.Read(ref _current).ContainsKey(key);
    public bool TryGetValue(TKey key, out TValue value) => Volatile.Read(ref _current).TryGetValue(key, out value!);
    public IEnumerator<KeyValuePair<TKey, TValue>> GetEnumerator() => Volatile.Read(ref _current).GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}

public sealed class SwappableShopZoneLookup : IShopZoneLookup
{
    private IShopZoneLookup _current;

    public SwappableShopZoneLookup(IShopZoneLookup initial)
    {
        _current = initial ?? throw new ArgumentNullException(nameof(initial));
    }

    public void Replace(IShopZoneLookup next) => Volatile.Write(ref _current, next ?? throw new ArgumentNullException(nameof(next)));

    public IReadOnlyList<ShopZoneEntry> GetByMap(string mapName) => Volatile.Read(ref _current).GetByMap(mapName);
    public IReadOnlyCollection<ShopZoneEntry> All => Volatile.Read(ref _current).All;
    public int Count => Volatile.Read(ref _current).Count;
}

public sealed class SwappableSkillShopZoneLookup : ISkillShopZoneLookup
{
    private ISkillShopZoneLookup _current;

    public SwappableSkillShopZoneLookup(ISkillShopZoneLookup initial)
    {
        _current = initial ?? throw new ArgumentNullException(nameof(initial));
    }

    public void Replace(ISkillShopZoneLookup next) => Volatile.Write(ref _current, next ?? throw new ArgumentNullException(nameof(next)));

    public IReadOnlyList<SkillShopZoneEntry> GetByMap(string mapName) => Volatile.Read(ref _current).GetByMap(mapName);
    public IReadOnlyCollection<SkillShopZoneEntry> All => Volatile.Read(ref _current).All;
    public int Count => Volatile.Read(ref _current).Count;
}

public sealed class LiveShopCatalog
{
    private readonly IReadOnlyList<ShopZoneEntry> _baseShops;
    private readonly IReadOnlyList<SkillShopZoneEntry> _baseSkillShops;
    private readonly IReadOnlyDictionary<int, float> _baseRates;
    private readonly Func<IReadOnlySet<string>, IReadOnlyList<ShopGoodsEntry>> _loadGoods;
    private readonly Dictionary<string, IReadOnlyList<ShopGoodsEntry>> _loadedTables;
    private readonly object _gate = new();

    public LiveShopCatalog(
        IReadOnlyList<ShopZoneEntry> baseShops,
        IReadOnlyList<SkillShopZoneEntry> baseSkillShops,
        IReadOnlyDictionary<string, IReadOnlyList<ShopGoodsEntry>> baseGoods,
        IReadOnlyDictionary<int, float> baseRates,
        Func<IReadOnlySet<string>, IReadOnlyList<ShopGoodsEntry>> loadGoods)
    {
        _baseShops = baseShops ?? throw new ArgumentNullException(nameof(baseShops));
        _baseSkillShops = baseSkillShops ?? throw new ArgumentNullException(nameof(baseSkillShops));
        _baseRates = baseRates ?? throw new ArgumentNullException(nameof(baseRates));
        _loadGoods = loadGoods ?? throw new ArgumentNullException(nameof(loadGoods));
        _loadedTables = new Dictionary<string, IReadOnlyList<ShopGoodsEntry>>(baseGoods ?? throw new ArgumentNullException(nameof(baseGoods)), StringComparer.Ordinal);
        Shops = new SwappableShopZoneLookup(new InMemoryShopZoneLookup(_baseShops));
        SkillShops = new SwappableSkillShopZoneLookup(new InMemorySkillShopZoneLookup(_baseSkillShops));
        Goods = new SwappableDictionary<string, IReadOnlyList<ShopGoodsEntry>>(new Dictionary<string, IReadOnlyList<ShopGoodsEntry>>(_loadedTables, StringComparer.Ordinal));
        PriceRates = new SwappableDictionary<int, float>(new Dictionary<int, float>(_baseRates));
    }

    public SwappableShopZoneLookup Shops { get; }
    public SwappableSkillShopZoneLookup SkillShops { get; }
    public SwappableDictionary<string, IReadOnlyList<ShopGoodsEntry>> Goods { get; }
    public SwappableDictionary<int, float> PriceRates { get; }

    public void Apply(ShopOverrides overrides)
    {
        ArgumentNullException.ThrowIfNull(overrides);
        lock (_gate)
        {
            var shops = ShopOverrideMerge.Shops(_baseShops, overrides);
            var skillShops = ShopOverrideMerge.SkillShops(_baseSkillShops, overrides);
            var wanted = ShopOverrideMerge.GoodsTablesOf(shops, skillShops);
            var missing = wanted.Where(table => !_loadedTables.ContainsKey(table)).ToHashSet(StringComparer.Ordinal);
            if (missing.Count > 0)
            {
                var loaded = _loadGoods(missing).GroupBy(row => row.Table, StringComparer.Ordinal).ToDictionary(group => group.Key, group => (IReadOnlyList<ShopGoodsEntry>)group.ToList(), StringComparer.Ordinal);
                foreach (var table in missing) _loadedTables[table] = loaded.TryGetValue(table, out var rows) ? rows : Array.Empty<ShopGoodsEntry>();
            }
            var baseTables = _loadedTables.Where(pair => wanted.Contains(pair.Key) || overrides.Goods.Any(change => change.Table == pair.Key))
                .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
            Shops.Replace(new InMemoryShopZoneLookup(shops));
            SkillShops.Replace(new InMemorySkillShopZoneLookup(skillShops));
            Goods.Replace(ShopOverrideMerge.Goods(baseTables, overrides));
            PriceRates.Replace(ShopOverrideMerge.PriceRates(_baseRates, overrides));
        }
    }
}
