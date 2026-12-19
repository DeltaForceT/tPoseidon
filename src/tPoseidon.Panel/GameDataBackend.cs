using tPoseidon.Core.ClientArt;
using tPoseidon.Core.ClientArt.Outfits;
using tPoseidon.Core.Common;
using tPoseidon.Core.Content;
using tPoseidon.Core.LibConfig;
using tPoseidon.Core.Translator;
using tPoseidon.Core.Translator.Preview;
using tPoseidon.Hosting;
using tPoseidon.Hosting.Content;
using tPoseidon.Hosting.GameMaster;

namespace tPoseidon.Panel;

public sealed record PackImportContext(ContentBase Base, Func<string, IReadOnlyList<PackIdRange>> Claims);

public interface IGameDataBackend
{
    string ClientFolder { get; }

    bool ClientRunning { get; }

    bool ServersRunning { get; }

    ClientLanguage? Language { get; }

    ClientArtLibrary? Art { get; }

    OutfitRenderer? Outfits { get; }

    string CatalogStamp => string.Empty;

    Task<PreviewAssets?> PreviewAssetsAsync() => Task.FromResult<PreviewAssets?>(null);

    OverridePack LoadPack();

    Task<SkillEditorSession?> LoadAsync(OverridePack pack);

    Task<ItemEditorSession?> LoadItemsAsync(OverridePack pack);

    Task<ItemUsageIndex> UsageAsync();

    IDropsBackend? Drops => null;

    IPictureBackend? Pictures => null;

    Task<MonsterEditorSession?> LoadMonstersAsync(OverridePack pack) => Task.FromResult<MonsterEditorSession?>(null);

    Task<MonsterUsageIndex> MonsterUsageAsync() => Task.FromResult(MonsterUsageIndex.Empty);

    Task<RecipeEditorSession?> LoadRecipesAsync(OverridePack pack) => Task.FromResult<RecipeEditorSession?>(null);

    Task<TableRowSession?> LoadPetsAsync(OverridePack pack) => Task.FromResult<TableRowSession?>(null);

    Task<TableRowSession?> LoadGrowthAsync(OverridePack pack) => Task.FromResult<TableRowSession?>(null);

    Task<BoxEditorSession?> LoadBoxesAsync(OverridePack pack) => Task.FromResult<BoxEditorSession?>(null);

    Task<MapMusicSession?> LoadMusicAsync(OverridePack pack) => Task.FromResult<MapMusicSession?>(null);

    int? Measure(string text);

    PackClientResult Save(OverridePack pack);

    PackClientResult SaveImport(OverridePack pack) => Save(pack);

    Task<PackImportContext?> ImportContextAsync() => Task.FromResult<PackImportContext?>(null);

    string? BackupPackFile() => null;

    PackClientStatus ClientStatus();

    bool Pending(OverridePack pack);

    IReadOnlyList<PackBackup> Backups();

    PackClientResult RestoreBackup(string id);

    Task<IReadOnlyList<PackReloadResult>> ReloadServersAsync(CancellationToken ct);

    Task RestartServersAsync();
}

public sealed class GameDataBackend(PanelHost host) : IGameDataBackend
{
    private static readonly TimeSpan ReloadWait = TimeSpan.FromSeconds(12);

    private static readonly TimeSpan ReloadSettle = TimeSpan.FromMilliseconds(1500);

    public IDropsBackend? Drops => _drops ??= new DropsBackend(host);

    public IPictureBackend? Pictures => _pictures ??= new PictureBackend(() => PackFolder, () => ClientFolder);

    private PictureBackend? _pictures;

    private DropsBackend? _drops;

    private ClientArtLibrary? _art;

    private string _artFolder = string.Empty;

    private OutfitRenderer? _outfits;

    private string _outfitsFolder = string.Empty;

    private ClientFont? _font;

    private string _fontKey = string.Empty;

    public string ClientFolder => host.Settings?.ClientFolder ?? string.Empty;

    public bool ClientRunning
    {
        get
        {
            var folder = ClientFolder;
            if (folder.Length == 0 || !Directory.Exists(folder))
            {
                return false;
            }

            var executable = tPoseidon.Hosting.ClientScan.ClientScanContext.ForFolder(folder).ExecutablePath;
            return executable is not null && RunningClient.IsRunning(executable);
        }
    }

    public bool ServersRunning => host.AnyServerRunning();

    public ClientLanguage? Language => host.Settings is { } settings ? ClientLanguage.Find(settings.Launch.ClientLanguage) : null;

    public ClientArtLibrary? Art
    {
        get
        {
            var folder = ClientFolder;
            if (!string.Equals(folder, _artFolder, StringComparison.OrdinalIgnoreCase))
            {
                _art = ClientArt.For(folder);
                _artFolder = folder;
            }

            return _art;
        }
    }

    public OutfitRenderer? Outfits
    {
        get
        {
            var folder = ClientFolder;
            if (!HasClient)
            {
                return null;
            }

            if (!string.Equals(folder, _outfitsFolder, StringComparison.OrdinalIgnoreCase) || _outfits is null)
            {
                _outfits = new OutfitRenderer(folder, message => LogHub.Post(LogHub.PanelSource, LogLevel.Warn, message));
                _outfitsFolder = folder;
            }

            return _outfits;
        }
    }

    public string CatalogStamp => host.Settings is { } settings ? CatalogHub.Stamp(ServerClientData.LibConfigOrClient(host.Paths, settings), host.Paths.ServerData, PackPath, Path.Combine(PackFolder, ImportedPictureCatalog.FileName)) : string.Empty;

    private bool HasClient => ClientFolder.Length > 0 && Directory.Exists(ClientFolder);

    private string PackFolder => ServerClientData.Folder(host.Paths);

    private string PackPath => Path.Combine(PackFolder, OverridePack.FileName);

    public OverridePack LoadPack() => OverridePack.Load(PackPath);

    public Task<SkillEditorSession?> LoadAsync(OverridePack pack) => Task.Run(() => Baseline() is { } baseline ? new SkillEditorSession(baseline, pack) : null);

    public Task<ItemEditorSession?> LoadItemsAsync(OverridePack pack) => Task.Run(() => BaselinePath() is { } path ? new ItemEditorSession(new LibConfigXmlReader(path), pack, ReservedItemIds(), Extended(path)) : null);

    public Task<MonsterEditorSession?> LoadMonstersAsync(OverridePack pack) => Task.Run(() => BaselinePath() is { } path ? new MonsterEditorSession(new LibConfigXmlReader(path), pack, ReservedIds(ClaimFinder.Group(MonsterNames.Table)), Extended(path), FileOverrides()) : null);

    public Task<RecipeEditorSession?> LoadRecipesAsync(OverridePack pack) => Task.Run(() => BaselinePath() is { } path ? new RecipeEditorSession(new LibConfigXmlReader(path), pack, ReservedClaims(RecipeNames.EditableTables), Extended(path)) : null);

    public Task<TableRowSession?> LoadPetsAsync(OverridePack pack) => Task.Run(() => BaselinePath() is { } path ? PetNames.Open(new LibConfigXmlReader(path), pack, Extended(path)) : null);

    public Task<TableRowSession?> LoadGrowthAsync(OverridePack pack) => Task.Run(() =>
    {
        if (BaselinePath() is not { } path)
        {
            return null;
        }

        var levelExp = HasClient ? OverridePackClient.Game.ChartText(ClientFolder, GrowthCharts.LevelExpFile) : null;
        var status = HasClient ? OverridePackClient.Game.ChartText(ClientFolder, GrowthCharts.StatusFile) : null;
        return GrowthNames.Open(new LibConfigXmlReader(path), levelExp ?? string.Empty, status ?? string.Empty, pack, Extended(path));
    });

    public Task<BoxEditorSession?> LoadBoxesAsync(OverridePack pack) => Task.Run(() => BaselinePath() is { } path ? new BoxEditorSession(new LibConfigXmlReader(path), pack, ReservedClaims(BoxNames.RowTables), Extended(path)) : null);

    public Task<MapMusicSession?> LoadMusicAsync(OverridePack pack) => Task.Run(() => BaselinePath() is { } path ? MapMusicSession.Open(new LibConfigXmlReader(path), pack) : null);

    public Task<MonsterUsageIndex> MonsterUsageAsync() => Task.Run(() =>
    {
        if (host.Settings is not { } settings)
        {
            return MonsterUsageIndex.Empty;
        }

        var libconfig = ServerClientData.LibConfigOrClient(settings);
        if (!File.Exists(libconfig))
        {
            return MonsterUsageIndex.Empty;
        }

        var names = GameCatalog.Load(libconfig, host.Paths, settings);
        var catalog = HostingContent.Catalog(libconfig, host.Paths, settings);
        return MonsterUsageIndex.Build(new MonsterUsageSources(
            catalog.Monsters.MonsterDropRows,
            catalog.Monsters.MonsterDropTables,
            catalog.Zones.ToMonZones(),
            id => names.Items.Of(id) is { Length: > 0 } item ? item : "#" + id));
    });

    public Task<ItemUsageIndex> UsageAsync() => Task.Run(() =>
    {
        if (host.Settings is not { } settings)
        {
            return ItemUsageIndex.Empty;
        }

        var libconfig = ServerClientData.LibConfigOrClient(settings);
        if (!File.Exists(libconfig))
        {
            return ItemUsageIndex.Empty;
        }

        var names = GameCatalog.Load(libconfig, host.Paths, settings);
        var catalog = HostingContent.Catalog(libconfig, host.Paths, settings);
        var zones = catalog.Shops.ShopZoneTables;
        var tables = zones.Select(zone => zone.ItemTable).Where(table => table.Length > 0).ToHashSet(StringComparer.Ordinal);
        return ItemUsageIndex.Build(new ItemUsageSources(
            catalog.Monsters.MonsterParamEx2,
            catalog.Monsters.MonsterDropRows,
            catalog.Monsters.MonsterDropTables,
            zones,
            catalog.Shops.ShopGoods(tables),
            catalog.Quests.Quests,
            catalog.Quests.QuestResultTables,
            catalog.ItemSystems.BoxTables,
            type => names.CharacterNames.TryGetValue(type, out var name) && name.Length > 0 ? name : "#" + type,
            id => names.Items.Of(id) is { Length: > 0 } item ? item : "#" + id));
    });

    private PreviewAssets? _preview;

    private string _previewKey = string.Empty;

    private Task<PreviewAssets?>? _previewTask;

    public Task<PreviewAssets?> PreviewAssetsAsync()
    {
        if (!HasClient || BaselinePath() is not { } path)
        {
            return Task.FromResult<PreviewAssets?>(null);
        }

        var language = Language;
        var key = ClientFolder + "|" + (language?.Id ?? string.Empty) + "|" + path + "|" + TextStamp(language);
        lock (this)
        {
            if (_previewTask is not null && string.Equals(key, _previewKey, StringComparison.OrdinalIgnoreCase))
            {
                return _previewTask;
            }

            var folder = ClientFolder;
            var art = Art;
            _previewKey = key;
            _previewTask = Task.Run<PreviewAssets?>(() =>
            {
                var texts = PreviewTexts.LoadClient(folder, language, path);
                _preview = new PreviewAssets(folder, ClientTypeface.Open(folder, language), language, texts, (file, bundle) => art?.Icon(file, bundle));
                return _preview;
            });
            return _previewTask;
        }
    }

    private string TextStamp(ClientLanguage? language) =>
        PreviewTexts.ClientTextPath(ClientFolder, language) is { } text && File.Exists(text) ? File.GetLastWriteTimeUtc(text).Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture) : string.Empty;

    public int? Measure(string text)
    {
        if (Language is not { IsKorean: false } language || string.IsNullOrEmpty(language.Font) || !HasClient)
        {
            return null;
        }

        var key = ClientFolder + "|" + language.Font;
        if (!string.Equals(key, _fontKey, StringComparison.OrdinalIgnoreCase))
        {
            _font = ClientFont.Find(ClientFolder, language.Font);
            _fontKey = key;
        }

        return _font?.Measure(text, language.CodePage);
    }

    public PackClientResult SaveImport(OverridePack pack) => Save(pack, OverridePackClient.ReasonImport);

    public Task<PackImportContext?> ImportContextAsync() => Task.Run(() =>
    {
        if (BaselinePath() is not { } path)
        {
            return null;
        }

        var data = ContentBase.FromXml(LibConfigXmlReader.DecodeFile(path));
        return new PackImportContext(data, table => [.. ReservedIds(ClaimFinder.Group(table)).Select(range => new PackIdRange(range.From, range.To))]);
    });

    public string? BackupPackFile()
    {
        if (!File.Exists(PackPath))
        {
            return null;
        }

        var folder = Path.Combine(PackFolder, "import-backups");
        Directory.CreateDirectory(folder);
        var target = Path.Combine(folder, "game-pack-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmssfff", System.Globalization.CultureInfo.InvariantCulture) + ".json");
        File.Copy(PackPath, target);
        return target;
    }

    public PackClientResult Save(OverridePack pack) => Save(pack, null);

    private PackClientResult Save(OverridePack pack, string? reason)
    {
        ArgumentNullException.ThrowIfNull(pack);
        var settings = host.Settings ?? throw new HostingException(Loc.T(Str.SkillEdNoData));
        if (!HasClient)
        {
            pack.Save(PackPath);
            return new PackClientResult([], 0, [Loc.T(Str.SkillEdNoClient)], Loc.F(Str.SkillEdSaved, pack.Count));
        }

        ServerClientData.Ensure(host.Paths, settings);
        Pictures?.Deploy();
        return OverridePackClient.Game.Apply(ClientFolder, pack, Settings(settings) with { Reason = reason });
    }

    public PackClientStatus ClientStatus() => HasClient ? OverridePackClient.Game.Status(ClientFolder) : new PackClientStatus(false, string.Empty, 0, false, null);

    public bool Pending(OverridePack pack) => HasClient && OverridePackClient.Game.Pending(ClientFolder, pack);

    public IReadOnlyList<PackBackup> Backups() => HasClient ? OverridePackClient.Game.ListBackups(ClientFolder) : [];

    public PackClientResult RestoreBackup(string id)
    {
        var settings = host.Settings ?? throw new HostingException(Loc.T(Str.SkillEdNoData));
        return OverridePackClient.Game.RestoreBackup(ClientFolder, id, Settings(settings));
    }

    public async Task<IReadOnlyList<PackReloadResult>> ReloadServersAsync(CancellationToken ct)
    {
        if (!host.AnyServerRunning())
        {
            return [];
        }

        var data = host.Paths.ServerData;
        string[] sections = [PackReloadFiles.SkillsSection, PackReloadFiles.ItemsSection, PackReloadFiles.MonstersSection, PackReloadFiles.RecipesSection, PackReloadFiles.SetsSection, PackReloadFiles.PetsSection, PackReloadFiles.GrowthSection, PackReloadFiles.BoxesSection];
        var requests = sections.Select(section => PackReloadFiles.Request(data, section)).ToArray();
        var first = await Task.WhenAll(sections.Select((section, index) => PackReloadFiles.WaitAsync(data, section, requests[index], 1, ReloadWait, ct))).ConfigureAwait(false);
        if (first.Any(answers => answers.Count == 0))
        {
            return first.SelectMany(answers => answers).ToList();
        }

        await Task.Delay(ReloadSettle, ct).ConfigureAwait(false);
        var answered = sections.Select((section, index) => PackReloadFiles.Read(data, section, requests[index])).ToArray();
        return
        [
            .. answered[0].Select(answer =>
            {
                var others = answered.Skip(1).Select(list => list.FirstOrDefault(other => other.Server == answer.Server)).ToList();
                var done = answer.Reloaded && others.All(other => other is { Reloaded: true });
                var message = answer.Message;
                foreach (var other in others)
                {
                    if (other is null)
                    {
                        continue;
                    }

                    message = other.Reloaded ? message + ", " + other.Message : other.Message;
                }

                return answer with { Reloaded = done, Message = message };
            }),
        ];
    }

    public Task RestartServersAsync() => host.RestartAllAsync();

    private List<(long From, long To)> ReservedItemIds() => ReservedIds(ContentIds.ItemTables);

    private MonsterOverrides FileOverrides()
    {
        var path = Path.Combine(host.Paths.ServerData, MonsterOverrides.FileName);
        if (!File.Exists(path))
        {
            return MonsterOverrides.Default();
        }

        try
        {
            return MonsterOverrides.LoadFromFile(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            LogHub.Post(LogHub.PanelSource, LogLevel.Warn, ex.Message);
            return MonsterOverrides.Default();
        }
    }

    private List<(string Table, long From, long To)> ReservedClaims(IEnumerable<string> tables)
    {
        var claimed = new List<(string Table, long From, long To)>();
        foreach (var table in tables)
        {
            claimed.AddRange(ReservedIds([table]).Select(range => (table, range.From, range.To)));
        }

        return claimed;
    }

    private List<(long From, long To)> ReservedIds(IEnumerable<string> tables)
    {
        var folder = Path.Combine(host.Paths.ServerData, ServerContentSettings.FolderName);
        if (!Directory.Exists(folder))
        {
            return [];
        }

        var claimed = new List<(long From, long To)>();
        foreach (var file in ContentChecker.FindPackFiles(folder))
        {
            if (PackReader.ReadFile(file).Pack is not { } content)
            {
                continue;
            }

            foreach (var table in tables)
            {
                if (content.Claims.TryGetValue(table, out var ranges))
                {
                    claimed.AddRange(ranges.Select(range => (range.From, range.To)));
                }
            }
        }

        return claimed;
    }

    private LibConfigXmlReader? Extended(string source)
    {
        if (host.Settings is not { } settings)
        {
            return null;
        }

        try
        {
            var libconfig = ServerClientData.LibConfigOrClient(host.Paths, settings);
            var content = ServerContent.OpenCurrent(HostingContent.SettingsFor(libconfig, host.Paths, settings));
            return LibConfigXmlReader.FromDecodedXml(content.Supplement.Apply(LibConfigXmlReader.DecodeFile(source)), TranslationOverrides.ForLibConfigSource(source), PackOverrides.None, PackOverrides.None);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException)
        {
            LogHub.Post(LogHub.PanelSource, LogLevel.Warn, ex.Message);
            return null;
        }
    }

    private LibConfigXmlReader? Baseline() => BaselinePath() is { } path ? new LibConfigXmlReader(path) : null;

    private string? BaselinePath()
    {
        if (host.Settings is not { } settings)
        {
            return null;
        }

        var server = ServerClientData.LibConfig(host.Paths, settings);
        var source = File.Exists(server) ? server : ServerClientData.LibConfigOrClient(settings);
        if (!File.Exists(source))
        {
            return null;
        }

        var baseline = HasClient ? OverridePackClient.Game.BaselinePath(ClientFolder, source) ?? OverridePackClient.Game.BaselinePath(ClientFolder, Hosting.ClientFolder.LibConfigFor(settings)) ?? source : source;
        return baseline;
    }

    private PackClientSettings Settings(HostSettings settings) => new()
    {
        ClientRunning = () => ClientRunning,
        ServerCopyFolder = PackFolder,
        PackPath = PackPath,
    };
}
