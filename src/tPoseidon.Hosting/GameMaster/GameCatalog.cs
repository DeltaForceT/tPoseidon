using tPoseidon.Core.Data;
using tPoseidon.Core.Game.Guardian;
using tPoseidon.Core.Game.PlayerShop;
using tPoseidon.Core.Game.Skills;
using tPoseidon.Core.LibConfig;
using tPoseidon.Core.Net.Social;
using tPoseidon.Core.Net.World;

namespace tPoseidon.Hosting.GameMaster;

public sealed record CatalogMonster(uint Type, string Name, int Level, bool Boss, string Picture = "");

public sealed record CatalogSkill(int Id, string Name, int MaxLevel, string IconFile, int IconBundle);

public sealed record CatalogNpc(uint Type, string Name, string Picture = "");

public sealed record CatalogMap(ushort Id, string Name, IReadOnlySet<uint> Monsters);

public sealed record ChatCommandHelp(string Name, string Keyword, string Arguments, string Description)
{
    public string Typed => $"{GameMasterChat.CommandMark}{Keyword}{(Arguments.Length == 0 ? string.Empty : " " + Arguments)}";
}

public sealed class GameCatalog
{
    private GameCatalog(string? source, string? problem, ItemNames items, IReadOnlyList<CatalogMonster> monsters, IReadOnlyList<CatalogNpc> npcs, IReadOnlyList<CatalogMap> maps, IReadOnlyList<CatalogSkill> skills, IReadOnlyList<MyCampItemEntry> campItems, Func<IReadOnlyDictionary<string, string>>? words = null, Func<IReadOnlyDictionary<int, DrillParamEntry>>? drills = null, Func<CharacterTypeNames>? characterTypes = null, Func<IReadOnlyDictionary<int, int>>? timerMinutes = null, IReadOnlyDictionary<int, string>? characterFiles = null, IReadOnlyDictionary<int, string>? characterNames = null, Func<GuardianGiftCatalog>? guardians = null)
    {
        _guardians = new Lazy<GuardianGiftCatalog?>(() => guardians?.Invoke());
        CharacterNames = characterNames ?? new Dictionary<int, string>();
        _characterFiles = characterFiles ?? new Dictionary<int, string>();
        _words = new Lazy<IReadOnlyDictionary<string, string>>(words ?? (() => new Dictionary<string, string>()));
        _characterTypes = new Lazy<CharacterTypeNames>(characterTypes ?? (() => CharacterTypeNames.Empty));
        _timerMinutes = new Lazy<IReadOnlyDictionary<int, int>>(timerMinutes ?? (() => new Dictionary<int, int>()));
        _drills = new Lazy<IReadOnlyDictionary<int, DrillParamEntry>>(drills ?? (() => new Dictionary<int, DrillParamEntry>()));
        Source = source;
        Problem = problem;
        Items = items;
        Monsters = monsters;
        Npcs = npcs;
        Maps = maps;
        _mapsById = new Dictionary<int, CatalogMap>();
        foreach (var map in maps) _mapsById.TryAdd(map.Id, map);
        Skills = skills;
        CampItems = campItems;
        ChatCommands = GameMasterChat.Commands.Select(command => new ChatCommandHelp(command.Name, command.Keyword, command.Arguments, command.Description)).ToList();
    }

    private const string NpcPictures = @"data\npc\";
    private readonly Dictionary<int, CatalogMap> _mapsById;
    private readonly IReadOnlyDictionary<int, string> _characterFiles;
    private readonly Lazy<IReadOnlyDictionary<string, string>> _words;
    private readonly Lazy<IReadOnlyDictionary<int, DrillParamEntry>> _drills;
    private readonly Lazy<CharacterTypeNames> _characterTypes;
    private readonly Lazy<IReadOnlyDictionary<int, int>> _timerMinutes;
    private readonly Lazy<GuardianGiftCatalog?> _guardians;

    public string? Source { get; }

    public GuardianGiftCatalog? Guardians => _guardians.Value;

    public string? Problem { get; }

    public ItemNames Items { get; }

    public IReadOnlyList<CatalogMonster> Monsters { get; }

    public IReadOnlyList<CatalogNpc> Npcs { get; }

    public IReadOnlyDictionary<int, string> CharacterNames { get; }

    public bool IsNpcPicture(int type) => _characterFiles.GetValueOrDefault(type, string.Empty).Replace('/', '\\').StartsWith(NpcPictures, StringComparison.OrdinalIgnoreCase);

    public IReadOnlyList<CatalogMap> Maps { get; }

    public IReadOnlyList<CatalogSkill> Skills { get; }

    public IReadOnlyList<MyCampItemEntry> CampItems { get; }

    public IReadOnlyList<ChatCommandHelp> ChatCommands { get; }

    public static GameCatalog Empty(string problem) =>
        new(null, problem, new ItemNames(Array.Empty<(string, ItemParamEntry)>()), Array.Empty<CatalogMonster>(), Array.Empty<CatalogNpc>(), Array.Empty<CatalogMap>(), Array.Empty<CatalogSkill>(), Array.Empty<MyCampItemEntry>());

    public static GameCatalog For(HostSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var libconfig = ServerClientData.LibConfigOrClient(settings);
        return File.Exists(libconfig)
            ? Load(libconfig, null, settings)
            : Empty(Loc.F(HostStr.HostGameCatalogTheGameDataFileWas, libconfig));
    }

    public static GameCatalog Load(string libconfigPath, InstallPaths? paths = null, HostSettings? settings = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(libconfigPath);
        var catalog = tPoseidon.Hosting.Content.HostingContent.Catalog(libconfigPath, paths, settings);
        var characters = catalog.Npcs.CharacterInfo;
        var pictures = characters
            .GroupBy(entry => entry.Id)
            .ToDictionary(group => group.Key, group => group.First().FileName.Trim());
        var names = characters
            .GroupBy(entry => entry.Id)
            .ToDictionary(group => group.Key, group => group.First().DisplayName.Trim());
        var monsters = catalog.Monsters.MonsterParamEx2
            .Where(entry => entry.Id >= 0 && GameMasterFrames.IsSummonableMonster((uint)entry.Id) && !string.IsNullOrWhiteSpace(entry.Name))
            .GroupBy(entry => entry.Id)
            .Select(group => group.First())
            .Select(entry => new CatalogMonster((uint)entry.Id, entry.Name.Trim(), entry.Level, entry.IsBoss, pictures.GetValueOrDefault(entry.Id, string.Empty)))
            .OrderBy(monster => monster.Type)
            .ToList();
        var npcs = characters
            .Where(entry => NpcManager.IsValidChrType(entry.Id))
            .GroupBy(entry => entry.Id)
            .Select(group => group.First())
            .Select(entry => new CatalogNpc((uint)entry.Id, entry.DisplayName, entry.FileName.Trim()))
            .OrderBy(npc => npc.Type)
            .ToList();
        var pools = catalog.Zones.ToMonsterPools();
        var maps = catalog.Maps.ToMapInfo()
            .GroupBy(map => map.Id)
            .Select(group => group.First())
            .Where(map => !string.IsNullOrWhiteSpace(map.Name))
            .Select(map => new CatalogMap(map.Id, map.Name.Trim(), MonstersOf(map, pools)))
            .OrderBy(map => map.Id)
            .ToList();
        var skills = catalog.Skills.SkillParam2
            .Where(entry => entry.Id > 0 && !string.IsNullOrWhiteSpace(entry.Name))
            .GroupBy(entry => entry.Id)
            .Select(group => group.First())
            .Select(entry => new CatalogSkill(entry.Id, entry.Name.Trim(), Math.Min(entry.MaxSkillLevel, SkillDefinition.HighestLevel), entry.IconFile, entry.IconBundle))
            .OrderBy(skill => skill.Id)
            .ToList();
        var campItems = catalog.ItemSystems.MyCampItems
            .Where(entry => MyCampGifts.IsItemIndex(entry.Id) && entry.Name.Length > 0)
            .GroupBy(entry => entry.Id)
            .Select(group => group.First())
            .OrderBy(entry => entry.Id)
            .ToList();
        return new GameCatalog(libconfigPath, null, catalog.Items.ToItemNames(), monsters, npcs, maps, skills, campItems, () => catalog.Texts.WordStrings, () => catalog.WorldSystems.DrillTables.Drills, () => catalog.Texts.CharacterTypes, () => catalog.ItemSystems.GeneralTimerItems, pictures, names, () => GuardiansOf(catalog));
    }

    private static GuardianGiftCatalog GuardiansOf(tPoseidon.Core.DataCatalog.StoreCatalog catalog) =>
        new(
            catalog.GuardianSoul.GuardianTables,
            catalog.GuardianSoul.SoulSeedTables.GuardianNames,
            catalog.GuardianSoul.RareTitles,
            catalog.Skills.SkillCards,
            catalog.Skills.RuneSkills.GroupBy(rune => rune.Id).ToDictionary(group => group.Key, group => group.First().Name));

    public ItemDetails DescribeItem(ItemName item) =>
        ItemDetailBuilder.Build(item, new ItemDetailData(_words.Value, _drills.Value, _characterTypes.Value, _timerMinutes.Value));

    public string CharacterFile(int characterType) => _characterFiles.GetValueOrDefault(characterType, string.Empty);

    public string? MapName(int id) => _mapsById.GetValueOrDefault(id)?.Name;

    public IEnumerable<CatalogMonster> FindMonsters(string text, int minimumLevel, int maximumLevel, ushort? mapId)
    {
        ArgumentNullException.ThrowIfNull(text);
        var onMap = mapId is { } id ? _mapsById.GetValueOrDefault(id)?.Monsters : null;
        return Monsters.Where(monster =>
            monster.Level >= minimumLevel && monster.Level <= maximumLevel
            && (onMap is null || onMap.Contains(monster.Type))
            && Matches(text, monster.Name, monster.Type));
    }

    public IEnumerable<CatalogNpc> FindNpcs(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return Npcs.Where(npc => Matches(text, npc.Name, npc.Type));
    }

    public IEnumerable<ItemName> FindItems(string text, string? table, byte? category = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        return Items.All
            .Where(item => (table is null || item.Table == table)
                && (category is null || PlayerShopSearchRules.CategoryOf(item.Definition) == category)
                && Matches(text, item.Name, (uint)item.Id))
            .OrderBy(item => item.Id);
    }

    public IEnumerable<CatalogSkill> FindSkills(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return Skills.Where(skill => Matches(text, skill.Name, (uint)skill.Id));
    }

    public IEnumerable<MyCampItemEntry> FindCampItems(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return CampItems.Where(item => Matches(text, item.Name, (uint)item.Id));
    }

    public IEnumerable<CatalogMap> FindMaps(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return Maps.Where(map => Matches(text, map.Name, map.Id));
    }

    private static bool Matches(string text, string name, uint id)
    {
        var wanted = text.Trim();
        return wanted.Length == 0
            || name.Contains(wanted, StringComparison.OrdinalIgnoreCase)
            || id.ToString(System.Globalization.CultureInfo.InvariantCulture).StartsWith(wanted, StringComparison.Ordinal);
    }

    private static HashSet<uint> MonstersOf(MapInfoEntry map, IReadOnlyDictionary<string, IReadOnlyList<MonsterPoolRow>> pools)
    {
        var monsters = new HashSet<uint>();
        foreach (var table in new[] { map.MonsterTable, map.BossMonsterTable })
        {
            if (table.Length == 0 || !pools.TryGetValue(table, out var rows)) continue;
            foreach (var row in rows)
            {
                if (row.MonsterId >= 0) monsters.Add((uint)row.MonsterId);
            }
        }

        return monsters;
    }
}
