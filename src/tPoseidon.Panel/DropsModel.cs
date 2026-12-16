using tPoseidon.Core.Content;
using System.Globalization;
using tPoseidon.Core.ClientArt;
using tPoseidon.Core.Common;
using tPoseidon.Core.Game.Drilling;
using tPoseidon.Core.Game.Monsters;
using tPoseidon.Core.Game.Quests;
using tPoseidon.Core.LibConfig;
using tPoseidon.Hosting;
using tPoseidon.Hosting.Content;
using tPoseidon.Hosting.GameMaster;

namespace tPoseidon.Panel;

public sealed record DropsData(GameCatalog Catalog, Func<int, IReadOnlyDictionary<int, double>?> DigChances, Func<int, IReadOnlyDictionary<int, double>> MonsterChances, ClientArtLibrary? Art)
{
    public Func<int, int, int, IReadOnlyDictionary<int, double>>? OriginalOf { get; init; }
}

public sealed record DropRow(int Item, string Name, GmArt? Art, double? Original, ZoneDropRule? Rule)
{
    public bool IsOff => Rule is { ReplacesOriginal: true, Chance: 0 };
}

public sealed record DropWish(int Item, int Count, double Chance, bool EveryMap, DateTime? From, DateTime? Until);

public interface IDropsBackend
{
    bool ServersRunning { get; }

    string CatalogStamp => string.Empty;

    Task<DropsData> LoadAsync();

    ZoneDrops LoadRules();

    void SaveRules(ZoneDrops rules);
}

public sealed class DropsBackend(PanelHost host) : IDropsBackend
{
    private const int TriedKills = 40000;

    public bool ServersRunning => host.AnyServerRunning();

    public string CatalogStamp => host.Settings is { } settings ? CatalogHub.Stamp(ServerClientData.LibConfigOrClient(settings), host.Paths.ServerData) : string.Empty;

    private string RulesPath => Path.Combine(host.Paths.ServerData, ZoneDrops.FileName);

    public Task<DropsData> LoadAsync() => Task.Run(() =>
    {
        if (host.Settings is not { } settings) throw new HostingException(Loc.T(Str.DropsNoGameData));
        var libconfig = ServerClientData.LibConfigOrClient(settings);
        if (!File.Exists(libconfig)) throw new HostingException(Loc.T(Str.DropsNoGameData));
        var names = GameCatalog.Load(libconfig, host.Paths, settings);
        var catalog = HostingContent.Catalog(libconfig, host.Paths, settings);
        return Describe(names, catalog.WorldSystems.DrillTables, catalog.Monsters.MonsterParamEx2, catalog.Monsters.MonsterDropRows, catalog.Monsters.MonsterDropTables, ClientArt.For(settings.ClientFolder));
    });

    public static DropsData Describe(GameCatalog names, DrillTables digging, IEnumerable<MonsterParamEntry> monsters, IReadOnlyList<MonItemDropInfoEntry> rows, IReadOnlyList<MonItemTableDropEntry> tables, ClientArtLibrary? art)
    {
        ArgumentNullException.ThrowIfNull(digging);
        var season = SeasonalNpcRules.SeasonOf(DateTime.Now);
        var roller = new MonsterDropRoller(SeasonalDropRules.ApplyToRows(rows, season), SeasonalDropRules.ApplyToTables(tables, season));
        var byId = monsters.GroupBy(monster => monster.Id).ToDictionary(group => group.Key, group => group.First());
        var known = new Dictionary<int, IReadOnlyDictionary<int, double>>();
        var byIndex = new Dictionary<(int, int, int), IReadOnlyDictionary<int, double>>();
        return new DropsData(names, Dig, Kill, art) { OriginalOf = Index };

        IReadOnlyDictionary<int, double> Index(int monster, int dropIndex, int dropCount)
        {
            if (byIndex.TryGetValue((monster, dropIndex, dropCount), out var chances)) return chances;
            chances = roller.Chances(dropIndex, dropCount, TriedKills, new Random(monster));
            byIndex[(monster, dropIndex, dropCount)] = chances;
            return chances;
        }

        IReadOnlyDictionary<int, double>? Dig(int map)
        {
            if (!digging.Zones.TryGetValue(map, out var zone) || !zone.HasItems) return null;
            return digging.ZoneItems.TryGetValue(map, out var row) ? new DrillLoot(row, digging.ItemTables, digging.EventRateAdd).Chances() : new Dictionary<int, double>();
        }

        IReadOnlyDictionary<int, double> Kill(int monster)
        {
            if (known.TryGetValue(monster, out var chances)) return chances;
            chances = byId.TryGetValue(monster, out var entry) ? roller.Chances(entry.ItemDropIdx, entry.ItemDropCnt, TriedKills, new Random(monster)) : new Dictionary<int, double>();
            known[monster] = chances;
            return chances;
        }
    }

    public ZoneDrops LoadRules() => ZoneDrops.Load(RulesPath);

    public void SaveRules(ZoneDrops rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        rules.Save(RulesPath);
    }
}

public sealed class DropsModel(IDropsBackend backend)
{
    public const int EveryMonster = 0;
    public const int MostResults = 80;

    private const string Between = " · ";

    private readonly IDropsBackend _backend = backend ?? throw new ArgumentNullException(nameof(backend));
    private readonly CatalogFollower _follower = new();
    private List<ZoneDropRule> _rules = [];
    private bool _pinnedMonster;
    private int _dropIndex;
    private int _dropCount;
    private string _pinnedName = string.Empty;
    private int? _wantedMap;

    public event Action? Changed;

    public DropsData? Data { get; private set; }

    public string Problem { get; private set; } = string.Empty;

    public string Status { get; private set; } = string.Empty;

    public bool StatusIsProblem { get; private set; }

    public CatalogMap? Map { get; private set; }

    public ZoneDropSource Source { get; private set; }

    public int Monster { get; private set; }

    public DropRow? Editing { get; private set; }

    public IReadOnlyList<ZoneDropRule> Rules => _rules;

    public bool CanDig => Map is { } map && Data?.DigChances(map.Id) is not null;

    public bool IsPinnedMonster => _pinnedMonster;

    public string WhoName
    {
        get
        {
            if (Source == ZoneDropSource.Drilling) return Loc.T(Str.DropsDigging);
            if (Monster == EveryMonster) return Loc.T(Str.DropsEveryMonster);
            if (_pinnedMonster && _pinnedName.Length > 0) return _pinnedName;
            return Data?.Catalog.Monsters.FirstOrDefault(monster => monster.Type == Monster)?.Name ?? Monster.ToString(CultureInfo.InvariantCulture);
        }
    }

    public string WhereName => Map?.Name ?? (_pinnedMonster ? Loc.T(Str.DropsEveryMap) : string.Empty);

    public bool NeedsMonster => !_pinnedMonster && Source == ZoneDropSource.Monsters && Monster == EveryMonster && _wantedMap is null;

    public void Show(DropsData data) => Data = data;

    public async Task LoadAsync()
    {
        try
        {
            var stamp = _backend.CatalogStamp;
            if (Data is null || !_follower.IsCurrent(stamp))
            {
                Problem = string.Empty;
                Data = await _backend.LoadAsync().ConfigureAwait(true);
                _follower.Accept(stamp);
            }

            _rules = _backend.LoadRules().Rules.ToList();
            if (_pinnedMonster) Changed?.Invoke();
            else ChooseMap(_wantedMap ?? Map?.Id ?? Data.Catalog.Maps.FirstOrDefault(map => map.Monsters.Count > 0 && Data.DigChances(map.Id) is not null)?.Id ?? 0);
        }
        catch (Exception ex) when (FashionBackend.IsFailure(ex) || ex is HostingException)
        {
            Problem = ex.Message;
            Changed?.Invoke();
        }
    }

    public IReadOnlyList<CatalogMap> Maps(string text) => Data?.Catalog.FindMaps(text).Where(map => map.Monsters.Count > 0 || Data.DigChances(map.Id) is not null).OrderBy(map => map.Name, StringComparer.CurrentCultureIgnoreCase).ToList() ?? [];

    public IReadOnlyList<CatalogMonster> Monsters() => Data is { } data && Map is { } map ? data.Catalog.Monsters.Where(monster => map.Monsters.Contains(monster.Type)).OrderBy(monster => monster.Level).ToList() : [];

    public IReadOnlyList<ItemName> FindItems(string text) => Data?.Catalog.FindItems(text, null).Take(MostResults).ToList() ?? [];

    public string ItemName(int item) => Data?.Catalog.Items.Of(item) is { Length: > 0 } name ? name : "#" + item.ToString(CultureInfo.InvariantCulture);

    public GmArt? ItemArt(int item) => Data?.Catalog.Items.Find(item) is { } found ? GmPickers.Icon(found.Definition) : null;

    public void ShowMonster(int monster, int dropIndex, int dropCount, string name)
    {
        if (_pinnedMonster && Monster == monster && _dropIndex == dropIndex && _dropCount == dropCount && _pinnedName == name) return;
        var same = _pinnedMonster && Monster == monster;
        _pinnedMonster = true;
        _wantedMap = null;
        Source = ZoneDropSource.Monsters;
        Monster = monster;
        _dropIndex = dropIndex;
        _dropCount = dropCount;
        _pinnedName = name ?? string.Empty;
        if (!same)
        {
            Map = null;
            Editing = null;
            Status = string.Empty;
        }

        Changed?.Invoke();
    }

    public void ShowZone(int map)
    {
        _pinnedMonster = false;
        _wantedMap = map;
        if (Data is not null) ChooseMap(map);
    }

    public IReadOnlyList<CatalogMap> MapsOfMonster() => Data is { } data && _pinnedMonster ? data.Catalog.Maps.Where(map => map.Monsters.Contains((uint)Monster)).OrderBy(map => map.Name, StringComparer.CurrentCultureIgnoreCase).ToList() : [];

    public void ChooseMap(int id)
    {
        Map = Data?.Catalog.Maps.FirstOrDefault(map => map.Id == id);
        if (_pinnedMonster)
        {
            Editing = null;
            Changed?.Invoke();
            return;
        }

        Monster = EveryMonster;
        if (Source == ZoneDropSource.Drilling && !CanDig) Source = ZoneDropSource.Monsters;
        else if (Source == ZoneDropSource.Monsters && Map is { Monsters.Count: 0 } && CanDig) Source = ZoneDropSource.Drilling;
        Editing = null;
        Changed?.Invoke();
    }

    public void ChooseSource(ZoneDropSource source)
    {
        if (Source == source) return;
        Source = source;
        Editing = null;
        Changed?.Invoke();
    }

    public void ChooseMonster(int monster)
    {
        if (Monster == monster) return;
        Monster = monster;
        Editing = null;
        Changed?.Invoke();
    }

    public IReadOnlyList<DropRow> Rows()
    {
        if (Data is not { } data || (Map is null && !_pinnedMonster)) return [];
        var originals = _pinnedMonster ? data.OriginalOf?.Invoke(Monster, _dropIndex, _dropCount) ?? data.MonsterChances(Monster)
            : Source == ZoneDropSource.Drilling ? data.DigChances(Map!.Id) ?? new Dictionary<int, double>() : Monster == EveryMonster ? new Dictionary<int, double>() : data.MonsterChances(Monster);
        var covering = _rules.Where(Reaches).ToList();
        var rows = new List<DropRow>();
        foreach (var (item, chance) in originals.OrderByDescending(entry => entry.Value).ThenBy(entry => entry.Key))
        {
            var rule = covering.Find(candidate => candidate.ReplacesOriginal && candidate.Item == item);
            if (rule is not null) covering.Remove(rule);
            rows.Add(Row(item, chance, rule));
        }

        rows.InsertRange(0, covering.Select(rule => Row(rule.Item, null, rule)));
        return rows;
    }

    public void Edit(DropRow? row)
    {
        Editing = row;
        if (row is not null) Status = string.Empty;
        Changed?.Invoke();
    }

    public bool Apply(DropWish wish)
    {
        ArgumentNullException.ThrowIfNull(wish);
        if (Map is null && !_pinnedMonster) return false;
        IReadOnlyList<int> maps = _pinnedMonster && Editing?.Rule is { } existing ? existing.Maps : wish.EveryMap || Map is null ? [] : [Map.Id];
        var rule = new ZoneDropRule
        {
            Source = Source,
            Monster = Source == ZoneDropSource.Monsters ? Monster : EveryMonster,
            Maps = maps,
            Item = Editing?.Item ?? wish.Item,
            Count = Source == ZoneDropSource.Drilling ? 1 : wish.Count,
            Chance = wish.Chance,
            From = wish.From,
            Until = wish.Until,
            ReplacesOriginal = Editing is { Original: not null } or { Rule.ReplacesOriginal: true },
        };
        if (Editing?.Rule is { } old) rule = rule with { Monster = old.Monster };
        if (!rule.IsValid || Data?.Catalog.Items.Find(rule.Item) is null) return Say(Loc.T(Str.DropsNotValid), problem: true);
        var rules = _rules.ToList();
        var at = Editing?.Rule is { } edited ? rules.IndexOf(edited) : rules.FindIndex(other => other.Item == rule.Item && other.ReplacesOriginal == rule.ReplacesOriginal && other.SameScope(rule));
        if (at >= 0) rules[at] = rule;
        else rules.Add(rule);
        return Save(rules, Loc.F(Str.DropsSavedItem, ItemName(rule.Item)));
    }

    public bool TurnOff(DropRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        Editing = row;
        return Apply(new DropWish(row.Item, 1, 0, false, null, null));
    }

    public bool TakeOut(ZoneDropRule rule) => Save(_rules.Where(other => !ReferenceEquals(other, rule)).ToList(), Loc.F(rule.ReplacesOriginal ? Str.DropsBackItem : Str.DropsOutItem, ItemName(rule.Item)));

    public string Describe(ZoneDropRule rule) => ItemName(rule?.Item ?? 0) + Between + DescribePlace(rule!);

    public string DescribePlace(ZoneDropRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);
        var where = rule.Maps.Count == 0 ? Loc.T(Str.DropsEveryMap) : string.Join(", ", rule.Maps.Select(id => Data?.Catalog.MapName(id) ?? id.ToString(CultureInfo.InvariantCulture)));
        var who = rule.Source == ZoneDropSource.Drilling ? Loc.T(Str.DropsDigging) : rule.Monster == EveryMonster ? Loc.T(Str.DropsEveryMonster) : Data?.Catalog.Monsters.FirstOrDefault(monster => monster.Type == rule.Monster)?.Name ?? rule.Monster.ToString(CultureInfo.InvariantCulture);
        return who + Between + where + Between + (rule is { ReplacesOriginal: true, Chance: 0 } ? Loc.T(Str.DropsOff) : ChanceText(rule.Chance / 100)) + Dates(rule);
    }

    public static string Dates(ZoneDropRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);
        return (rule.From, rule.Until) switch
        {
            ({ } from, { } until) => " · " + Loc.F(Str.DropsFromUntil, Text(from), Text(until)),
            ({ } from, null) => " · " + Loc.F(Str.DropsFromDate, Text(from)),
            (null, { } until) => " · " + Loc.F(Str.DropsUntilDate, Text(until)),
            _ => string.Empty,
        };
    }

    public static string Text(DateTime date) => date.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);

    public static string ChanceText(double chance)
    {
        var percent = chance * 100;
        if (percent < 0.01) return "< " + 0.01.ToString(CultureInfo.CurrentCulture) + " %";
        return percent.ToString(percent >= 10 ? "0.#" : "0.##", CultureInfo.CurrentCulture) + " %";
    }

    public bool Say(string text, bool problem)
    {
        Status = text;
        StatusIsProblem = problem;
        Changed?.Invoke();
        return !problem;
    }

    public string ScopeText(ZoneDropRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);
        return rule.Maps.Count == 0 ? Loc.T(Str.DropsEveryMap) : string.Join(", ", rule.Maps.Select(id => Data?.Catalog.MapName(id) ?? id.ToString(CultureInfo.InvariantCulture)));
    }

    private bool Reaches(ZoneDropRule rule) =>
        _pinnedMonster ? rule.Source == ZoneDropSource.Monsters && rule.Monster == Monster :
        Map is { } map && rule.Source == Source && (rule.Maps.Count == 0 || rule.Maps.Contains(map.Id)) && (Source == ZoneDropSource.Drilling || rule.Monster == Monster || rule.Monster == EveryMonster);

    private DropRow Row(int item, double? original, ZoneDropRule? rule) => new(item, ItemName(item), ItemArt(item), original, rule);

    private bool Save(List<ZoneDropRule> rules, string done)
    {
        try
        {
            _backend.SaveRules(new ZoneDrops(rules));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Say(Loc.F(Str.DropsNotSaved, ex.Message), problem: true);
        }

        _rules = rules;
        Editing = null;
        return Say(done + " " + Loc.T(_backend.ServersRunning ? Str.DropsLive : Str.DropsAtStart), problem: false);
    }
}
