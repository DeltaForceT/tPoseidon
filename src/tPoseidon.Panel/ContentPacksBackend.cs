using System.Data.Common;
using Npgsql;
using tPoseidon.Core.Content;
using tPoseidon.Core.Data;
using tPoseidon.Core.Data.Postgres;
using tPoseidon.Core.LibConfig;
using tPoseidon.Hosting;
using tPoseidon.Hosting.Content;

namespace tPoseidon.Panel;

public sealed class ContentPacksBackend : IDisposable
{
    private static readonly TimeSpan ReloadWait = TimeSpan.FromSeconds(30);

    private readonly InstallPaths _paths;
    private readonly Func<HostSettings?> _settings;
    private NpgsqlDataSource? _dataSource;
    private ContentBase? _base;

    public ContentPacksBackend(InstallPaths paths, Func<HostSettings?> settings)
    {
        _paths = paths ?? throw new ArgumentNullException(nameof(paths));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
    }

    public string PackFolder => Path.Combine(_paths.ServerData, ServerContentSettings.FolderName);

    public ContentPacksModel CreateModel()
    {
        var folder = OpenFolder();
        return new ContentPacksModel(new ContentPacksEnvironment(folder, LoadBaseAsync, Options, ReloadAsync, PublishTarget() ? PublishAsync : null) { BaseStamp = BaseStamp });
    }

    public Func<IReadOnlyCollection<long>, IReadOnlyList<ItemHolding>>? HolderLookup()
    {
        if (_settings() is not { } settings || string.IsNullOrWhiteSpace(settings.Database.Connection)) return null;
        return ids =>
        {
            try
            {
                _dataSource ??= NpgsqlDataSource.Create(settings.Database.Connection);
                ActiveSchemaProvider.Set(settings.Database.Schema);
                var wide = ids.Where(id => id is >= int.MinValue and <= int.MaxValue).Select(id => (int)id).ToList();
                return new PostgresItemHolderStore(_dataSource).CountHolders(wide).Select(count => new ItemHolding(count.Place, count.Rows)).ToList();
            }
            catch (Exception ex) when (ex is DbException or InvalidOperationException or ArgumentException or IOException)
            {
                throw new ItemHoldersUnavailableException(ex.Message, ex);
            }
        };
    }

    public void Dispose() => _dataSource?.Dispose();

    private ServerContentSettings ContentSettings()
    {
        var settings = _settings() ?? throw new HostingException(Loc.T(Str.ContentPageTheServerIsNotSetUp), Loc.T(Str.ContentPageRunTheFirstTimeSetup), null);
        var libconfig = ServerClientData.LibConfigOrClient(_paths, settings);
        if (!File.Exists(libconfig)) throw new HostingException(Loc.F(Str.ContentPageTheGameDataFileWasNotFound, libconfig), Loc.T(Str.ContentPageSetTheClientFolderIn), null);
        return HostingContent.SettingsFor(libconfig, _paths, settings);
    }

    public Task<ContentBase> LoadBaseAsync() => Task.Run(() =>
    {
        try
        {
            _base = ServerContent.BaseData(ContentSettings());
            return _base;
        }
        catch (HostingException ex)
        {
            throw new InvalidOperationException(ex.Message, ex);
        }
    });

    public string BaseStamp()
    {
        try
        {
            var settings = ContentSettings();
            return CatalogHub.Stamp(settings.LibConfigPath, string.Empty);
        }
        catch (HostingException)
        {
            return string.Empty;
        }
    }

    public string CatalogStamp()
    {
        try
        {
            var settings = ContentSettings();
            return CatalogHub.Stamp(settings.LibConfigPath, settings.DataDirectory);
        }
        catch (HostingException)
        {
            return string.Empty;
        }
    }

    public Task<ContentBase> LoadFullAsync() => Task.Run(() =>
    {
        try
        {
            var settings = ContentSettings();
            var content = ServerContent.OpenCurrent(settings);
            return ContentBase.FromXml(GamePackRows.Merge(content.Supplement.Apply(LibConfigXmlReader.DecodeFile(settings.LibConfigPath)), settings.LibConfigPath));
        }
        catch (HostingException ex)
        {
            throw new InvalidOperationException(ex.Message, ex);
        }
    });

    public ContentOptions Options()
    {
        var options = ServerContent.CheckOptions(ContentSettings());
        return options with { PublishedVersions = PublishedPackVersions.Read(_paths) };
    }

    public ContentPackFolder OpenFolder() => new(PackFolder, new PackRemovalGuard(HolderLookup()), () => _base);

    public async Task<ContentReloadSummary?> ReloadAsync(CancellationToken ct)
    {
        var id = ContentReloadFiles.Request(_paths.ServerData);
        var outcome = await ContentReloadFiles.WaitAsync(_paths.ServerData, id, ReloadWait, ct).ConfigureAwait(false);
        return outcome is null ? null : new ContentReloadSummary(outcome.State, outcome.MapsChanged, outcome.NpcsPlaced, outcome.NpcsRemoved, outcome.MonstersRespawned, outcome.Messages);
    }

    public bool PublishTarget() => _settings() is { } settings && !string.IsNullOrWhiteSpace(settings.ClientFolder);

    public Task<string> PublishAsync() => Task.Run(() =>
    {
        var settings = _settings() ?? throw new HostingException(Loc.T(Str.ContentPageTheServerIsNotSetUp), Loc.T(Str.ContentPageRunTheFirstTimeSetup), null);
        var outcome = UpdateChannel.Publish(_paths, settings, Loc.T(Str.ContentPagePublishNote));
        return Loc.F(Str.ContentPagePublished, outcome.Manifest.Files.Count, outcome.Record.ContentPacks is { Length: > 0 } packs ? " (" + packs + ")" : string.Empty);
    });
}
