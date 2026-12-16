using tPoseidon.Core.Content;
using System.Data.Common;
using Npgsql;
using tPoseidon.Core.Data;
using tPoseidon.Core.Data.Postgres;
using tPoseidon.Core.LibConfig;
using tPoseidon.Hosting;
using tPoseidon.Hosting.Shops;

namespace tPoseidon.Panel;

public sealed class ShopsBackend : IDisposable
{
    private readonly InstallPaths _paths;
    private readonly Func<HostSettings?> _settings;
    private NpgsqlDataSource? _dataSource;

    public ShopsBackend(InstallPaths paths, Func<HostSettings?> settings)
    {
        _paths = paths ?? throw new ArgumentNullException(nameof(paths));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
    }

    public string? ClientFolderPath => _settings()?.ClientFolder;

    public string LayoutPath => MyShopLayout.PathOf(_paths);

    public string CatalogStamp() => _settings() is { } settings ? CatalogHub.Stamp(ServerClientData.LibConfigOrClient(_paths, settings), _paths.ServerData) : string.Empty;

    public string OverridesPath => Path.Combine(_paths.ServerData, ShopOverrides.FileName);

    public ShopsSource LoadSource()
    {
        var settings = _settings() ?? throw new HostingException(Loc.T(Str.ShopsBackendTheServerIsNotSet), Loc.T(Str.ShopsBackendRunTheFirstTimeSetup), null);
        var libconfig = ServerClientData.LibConfigOrClient(_paths, settings);
        if (!File.Exists(libconfig))
        {
            throw new HostingException(Loc.F(Str.ShopsBackendTheGameDataFileWas, libconfig), Loc.T(Str.ShopsBackendSetTheClientFolderIn), null);
        }

        return ShopsSource.Load(libconfig, ClientFolder.MapFolder(settings.ClientFolder), _paths, settings);
    }

    public ICashShopStore? OpenStore()
    {
        if (_settings() is not { } settings || string.IsNullOrWhiteSpace(settings.Database.Connection))
        {
            return null;
        }

        _dataSource ??= NpgsqlDataSource.Create(settings.Database.Connection);
        ActiveSchemaProvider.Set(settings.Database.Schema);
        return new PostgresCashShopStore(_dataSource);
    }

    public (string BaseFile, InstallPaths Paths)? PublishTarget() =>
        _settings() is { } settings && !string.IsNullOrWhiteSpace(settings.ClientFolder) ? (ClientGoodsStep.BaseFile(settings), _paths) : null;

    public void Dispose() => _dataSource?.Dispose();

    public static bool IsDatabaseFailure(Exception ex) => ex is DbException or InvalidOperationException or HostingException or ArgumentException;
}
