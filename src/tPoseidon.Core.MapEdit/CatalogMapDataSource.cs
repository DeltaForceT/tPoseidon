using tPoseidon.Core.Common;
using tPoseidon.Core.Content;
using tPoseidon.Core.ClientArt;
using tPoseidon.Core.DataCatalog;
using tPoseidon.Core.LibConfig;
using tPoseidon.Core.MapArt;

namespace tPoseidon.Core.MapEdit;

public sealed class CatalogMapDataSource : IMapDataSource
{
    private const string NpcTablePrefix = "NpcTalk_";
    private const string MonsterTablePrefix = "Mon_";
    private const string NpcFolder = "data/npc/";
    private const string MonsterFolder = "data/monster/";

    private readonly StoreCatalog _catalog;
    private readonly string _clientFolder;
    private readonly string _mapFolder;
    private readonly SpriteCache _sprites;
    private readonly Dictionary<int, CharacterEntry> _characters;
    private readonly Dictionary<int, string> _mapNames;
    private readonly List<MapListEntry> _maps;
    private readonly HashSet<int> _usedIds;
    private readonly Lazy<ILookup<string, NpcTalkEntry>> _talk;
    private readonly Lazy<ILookup<string, MonZoneEntry>> _zones;
    private readonly Lazy<ILookup<string, Scripts.OriginalMessage>> _messages;

    public CatalogMapDataSource(string libconfigPath, string clientFolder, string mapFolder, string? contentFolder = null, StoreCatalog? catalog = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(libconfigPath);
        ArgumentException.ThrowIfNullOrEmpty(clientFolder);
        ArgumentException.ThrowIfNullOrEmpty(mapFolder);
        _clientFolder = clientFolder;
        _mapFolder = mapFolder;
        ConfigFile = Path.GetFileName(libconfigPath);
        _catalog = catalog ?? SharedCatalog.For(libconfigPath);
        _sprites = new SpriteCache(file => ClientSprites.LoadStanding(_clientFolder, file));
        var characters = _catalog.Npcs.CharacterInfo
            .Select(row => new CharacterEntry(row.Id, DisplayName(row), row.FileName.Trim().Replace('\\', '/')))
            .GroupBy(row => row.Id)
            .Select(group => group.First())
            .ToList();
        _characters = characters.ToDictionary(row => row.Id);
        Npcs = characters.Where(row => InFolder(row, NpcFolder)).ToList();
        Monsters = characters.Where(row => InFolder(row, MonsterFolder)).ToList();
        var rows = _catalog.Maps.Rows.GroupBy(row => row.Id).Select(group => group.First()).ToList();
        _mapNames = rows.ToDictionary(row => row.Id, row => row.Name.Trim());
        _maps = rows
            .Where(row => row.FileName.Trim().Length > 0)
            .Select(row => ToEntry(row.Id, row.Name, row.FileName, row.NpcTable, row.MonsterTable))
            .Where(entry => File.Exists(Path.Combine(_mapFolder, entry.Md3Name)))
            .OrderBy(entry => entry.Md3Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
        _usedIds = rows.Select(row => row.Id).ToHashSet();
        if (contentFolder is not null) ReadPackedNewMaps(contentFolder);
        _talk = new Lazy<ILookup<string, NpcTalkEntry>>(() => _catalog.Npcs.NpcTalkTables.ToLookup(row => NpcTablePrefix + row.MapName, StringComparer.OrdinalIgnoreCase));
        _messages = new Lazy<ILookup<string, Scripts.OriginalMessage>>(() => _catalog.Npcs.NpcMsgTables.ToLookup(row => row.TableName, row => new Scripts.OriginalMessage(row.No, row.Message), StringComparer.OrdinalIgnoreCase));
        _zones = new Lazy<ILookup<string, MonZoneEntry>>(() => _catalog.Zones.ToMonZones().ToLookup(row => MonsterTablePrefix + row.MapName, StringComparer.OrdinalIgnoreCase));
    }

    public string ConfigFile { get; }

    public StoreCatalog Catalog => _catalog;

    public IReadOnlyList<MapListEntry> Maps => _maps;

    public IReadOnlyList<int> UsedMapIds => [.. _usedIds];

    public IReadOnlyList<CharacterEntry> Npcs { get; }

    public IReadOnlyList<CharacterEntry> Monsters { get; }

    public MapDocument LoadDocument(int mapId)
    {
        var map = Maps.FirstOrDefault(entry => entry.Id == mapId) ?? throw new MapLoadException($"#{mapId}");
        ZoneGeometry geometry;
        try
        {
            geometry = Md3ZoneGeometryReader.Read(File.ReadAllBytes(PatchedClient.Locate(Path.Combine(_mapFolder, map.ArtMd3Name)) ?? Path.Combine(_mapFolder, map.ArtMd3Name))) ?? throw new MapLoadException(map.Md3Name);
        }
        catch (IOException ex)
        {
            throw new MapLoadException(map.Md3Name, ex);
        }

        var npcs = new List<NpcPlacement>();
        foreach (var row in map.IsNew ? [] : _talk.Value[map.NpcTable])
        {
            var point = geometry.Points.FirstOrDefault(candidate => candidate.Type == MapPointTypes.Npc && candidate.Id == row.PosId);
            if (point.Type != MapPointTypes.Npc) continue;
            _characters.TryGetValue(row.Type, out var character);
            npcs.Add(new NpcPlacement(row.PosId, point.X, point.Y, row.Type, character?.Name ?? $"#{row.Type}", character?.SpriteFile ?? string.Empty, map.NpcTable, row.MsgTable));
        }

        var spawns = (map.IsNew ? [] : _zones.Value[map.MonsterTable])
            .Select(row =>
            {
                _characters.TryGetValue(row.MonsterId, out var character);
                return new SpawnEntry(row.MonsterId, character?.Name ?? $"#{row.MonsterId}", character?.SpriteFile ?? string.Empty, row.Ratio, row.Avr, row.Max, row.TimeTable, row.Region, map.MonsterTable);
            })
            .ToList();
        return new MapDocument
        {
            Map = map,
            Geometry = geometry,
            Npcs = npcs,
            Spawns = spawns,
            ConfigFile = ConfigFile,
            MapNames = _mapNames,
        };
    }

    public MapRenderer? LoadArt(MapListEntry map)
    {
        ArgumentNullException.ThrowIfNull(map);
        var source = MapArtSource.TryLoad(_mapFolder, map.ArtFile);
        if (source is null) return null;
        try
        {
            return new MapRenderer(source);
        }
        catch (Exception ex) when (ex is InvalidDataException or IndexOutOfRangeException or ArgumentOutOfRangeException or OverflowException)
        {
            return null;
        }
    }

    public ClientPicture? LoadOverview(MapListEntry map)
    {
        ArgumentNullException.ThrowIfNull(map);
        return ClientSprites.LoadMinimap(_clientFolder, map.ArtMd3Name);
    }

    public SpriteFrame? LoadSprite(string clientRelativeFile) => _sprites.Get(clientRelativeFile);

    public IReadOnlyList<ShopSellerEntry> ShopSellers(MapListEntry map)
    {
        ArgumentNullException.ThrowIfNull(map);
        var suffix = map.NpcTable.StartsWith(NpcTablePrefix, StringComparison.OrdinalIgnoreCase) ? map.NpcTable[NpcTablePrefix.Length..] : map.NpcTable;
        return _catalog.Shops.ShopZoneTables
            .Where(row => string.Equals(row.MapName, suffix, StringComparison.OrdinalIgnoreCase))
            .Select(row => new ShopSellerEntry(row.NpcType, _characters.TryGetValue(row.NpcType, out var character) ? character.Name : $"#{row.NpcType}", row.PosId))
            .OrderBy(row => row.NpcType)
            .ToList();
    }

    public string? ItemName(int itemId) => _catalog.Items.GetNamed(itemId)?.Entry.Name;

    public IReadOnlyList<CatalogChoice> SearchItems(string text, int maximum)
    {
        var needle = (text ?? string.Empty).Trim();
        return _catalog.Items.Resolved(ItemPrecedence.DisplayName)
            .Where(record => !string.IsNullOrWhiteSpace(record.Entry.Name) && (needle.Length == 0 || record.Entry.Name.Contains(needle, StringComparison.OrdinalIgnoreCase) || record.Entry.Id.ToString(System.Globalization.CultureInfo.InvariantCulture).Contains(needle, StringComparison.Ordinal)))
            .OrderBy(record => record.Entry.Id)
            .Take(maximum)
            .Select(record => new CatalogChoice(record.Entry.Id, record.Entry.Name))
            .ToList();
    }

    public IReadOnlyList<Scripts.OriginalMessage> OriginalMessages(string messageTable) =>
        string.IsNullOrWhiteSpace(messageTable) ? [] : _messages.Value[messageTable.Trim()].OrderBy(row => row.No).ToList();

    public GateDonor? FindGateDonor(MapListEntry target)
    {
        ArgumentNullException.ThrowIfNull(target);
        var targetFile = PatchedClient.Locate(ClientFiles.Combine(_mapFolder, target.ArtFile + ".bac"));
        if (targetFile is null || !Directory.Exists(_mapFolder)) return null;
        var targetBytes = File.ReadAllBytes(targetFile);
        foreach (var file in Directory.EnumerateFiles(_mapFolder, "*.bac").OrderBy(path => path, StringComparer.OrdinalIgnoreCase))
        {
            if (string.Equals(Path.GetFileName(file), Path.GetFileName(targetFile), StringComparison.OrdinalIgnoreCase) || PatchedClient.Original(file) is not { } donor) continue;
            try
            {
                var donorBytes = File.ReadAllBytes(donor);
                var name = SpriteBank.Parse(donorBytes, packed: true).Animations.FirstOrDefault(item => item.Name.StartsWith(MapEditorModel.GateWord, StringComparison.Ordinal))?.Name;
                if (name is null) continue;
                BankTransplant.AddAnimation(targetBytes, donorBytes, name);
                return new GateDonor(Path.GetFileName(file), name);
            }
            catch (InvalidDataException)
            {
                continue;
            }
        }

        return null;
    }

    public bool MapFileTaken(string md3Name) =>
        _maps.Any(map => string.Equals(map.Md3Name, md3Name, StringComparison.OrdinalIgnoreCase)) || PatchedClient.Locate(Path.Combine(_mapFolder, md3Name)) is not null;

    public IReadOnlyList<string> BaseExtensions(MapListEntry map)
    {
        ArgumentNullException.ThrowIfNull(map);
        return MapRecipeParser.AllExtensions.Where(extension => PatchedClient.Locate(Path.Combine(_mapFolder, map.ArtFile + extension)) is not null).ToList();
    }

    public MapListEntry? PlanNewMap(NewMapRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (NewMapRules.Check(this, request.Base, request.Id, request.Name, request.Stem).Count > 0) return null;
        var origin = new NewMapOrigin(request.Base.Id, request.Base.MapFile, request.Base.Md3Name, BaseExtensions(request.Base));
        var entry = new MapListEntry(request.Id, request.Name.Trim(), request.Stem + NewMapRules.Extension, "NpcTalk_" + request.Stem, "Mon_" + request.Stem, origin, request.Base.FilePrefix);
        AddNewMap(entry);
        return entry;
    }

    private void AddNewMap(MapListEntry entry)
    {
        _maps.Add(entry);
        _maps.Sort((left, right) => StringComparer.OrdinalIgnoreCase.Compare(left.Md3Name, right.Md3Name));
        _usedIds.Add(entry.Id);
        _mapNames[entry.Id] = entry.Name;
    }

    private void ReadPackedNewMaps(string contentFolder)
    {
        if (!Directory.Exists(contentFolder)) return;
        var packs = new List<ContentPack>();
        foreach (var file in ContentChecker.FindPackFiles(contentFolder))
        {
            if (PackReader.ReadFile(file).Pack is { } pack) packs.Add(pack);
        }

        foreach (var pack in packs)
        {
            if (pack.Claims.TryGetValue("MapInfoEx", out var ranges))
            {
                foreach (var range in ranges)
                {
                    for (var id = range.From; id <= Math.Min(range.To, NewMapRules.LastId); id++) _usedIds.Add((int)id);
                }
            }
        }

        foreach (var definition in NewMapFiles.Read(packs, contentFolder))
        {
            var baseMap = _maps.FirstOrDefault(map => !map.IsNew && string.Equals(map.MapFile, definition.Recipe.BaseName, StringComparison.OrdinalIgnoreCase));
            if (baseMap is null || _maps.Any(map => map.Id == definition.MapId)) continue;
            var origin = new NewMapOrigin(baseMap.Id, baseMap.MapFile, baseMap.Md3Name, definition.Recipe.Extensions);
            AddNewMap(new MapListEntry(definition.MapId, definition.MapName, definition.Recipe.NewName + NewMapRules.Extension, "NpcTalk_" + definition.Recipe.NewName, "Mon_" + definition.Recipe.NewName, origin, baseMap.FilePrefix));
        }
    }

    private static string DisplayName(CharacterInfoEntry row)
    {
        var english = row.CommonNameEng.Trim();
        return english.Length > 0 ? english : row.CommonName.Trim();
    }

    private static bool InFolder(CharacterEntry row, string folder) => row.SpriteFile.StartsWith(folder, StringComparison.OrdinalIgnoreCase);

    private static MapListEntry ToEntry(int id, string name, string fileName, string npcTable, string monsterTable)
    {
        var file = fileName.Trim().Replace('\\', '/');
        var slash = fileName.Trim().LastIndexOfAny(['/', '\\']);
        return new MapListEntry(id, name.Trim(), file[(file.LastIndexOf('/') + 1)..], npcTable, monsterTable, null, slash < 0 ? string.Empty : fileName.Trim()[..(slash + 1)]);
    }
}
