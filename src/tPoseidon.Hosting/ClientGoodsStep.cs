using Npgsql;
using tPoseidon.Core.Common.Launcher;
using tPoseidon.Core.Data;
using tPoseidon.Core.Data.Postgres;

namespace tPoseidon.Hosting;

public static class ClientGoodsStep
{
    public static string BaseFile(HostSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return Path.Combine(settings.ClientFolder, ClientGoodsCatalog.RelativePath.Replace('/', Path.DirectorySeparatorChar));
    }

    public static string TargetFile(InstallPaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        return Path.Combine(paths.Updates, ManifestBuilder.ClientFolder, ClientGoodsCatalog.RelativePath.Replace('/', Path.DirectorySeparatorChar));
    }

    public static GoodsCatalogOutcome? Refresh(InstallPaths paths, HostSettings settings, Func<HostSettings, IReadOnlyList<ShopGoods>?>? goodsSource = null)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(settings);
        if (!settings.ShopEnabled) return null;
        var source = BaseFile(settings);
        if (!File.Exists(source)) return null;
        var goods = (goodsSource ?? ReadGoods)(settings);
        if (goods is null || goods.Count == 0) return null;
        return Write(paths, source, goods);
    }

    public static GoodsCatalogOutcome Write(InstallPaths paths, string baseFile, IReadOnlyList<ShopGoods> goods)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentException.ThrowIfNullOrEmpty(baseFile);
        ArgumentNullException.ThrowIfNull(goods);
        var target = TargetFile(paths);
        try
        {
            var outcome = ClientGoodsCatalog.Generate(File.ReadAllBytes(baseFile), goods, DateTime.Today, MyShopLayout.Load(paths));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            var staging = target + ".new";
            File.WriteAllBytes(staging, outcome.File);
            File.Move(staging, target, overwrite: true);
            return outcome;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Xml.XmlException)
        {
            throw new HostingException($"Could not build the My Shop client file from {baseFile}: {ex.Message}", "Check that the client folder holds an unmodified data/libcmgds.dat.", ex);
        }
    }

    private static IReadOnlyList<ShopGoods>? ReadGoods(HostSettings settings)
    {
        if (string.IsNullOrWhiteSpace(settings.Database.Connection)) return null;
        try
        {
            using var dataSource = NpgsqlDataSource.Create(settings.Database.Connection);
            ActiveSchemaProvider.Set(settings.Database.Schema);
            return new PostgresCashShopStore(dataSource).ListGoods();
        }
        catch (NpgsqlException ex)
        {
            throw new HostingException($"The My Shop goods could not be read from the database: {ex.Message}", "Start the database, or turn the shop off in the setup, then publish again.", ex);
        }
    }
}
