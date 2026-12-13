using Npgsql;
using tPoseidon.Core.Common.Launcher;
using tPoseidon.Core.Data;
using tPoseidon.Core.Data.Postgres;

namespace tPoseidon.Hosting;

public static class ClientGoodsStep
{
    public static string ClientFile(HostSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return Path.Combine(settings.ClientFolder, ClientGoodsCatalog.RelativePath.Replace('/', Path.DirectorySeparatorChar));
    }

    public static string OriginalFile(HostSettings settings) => ClientFile(settings) + ClientAddressPatch.BackupSuffix;

    public static string BaseFile(HostSettings settings)
    {
        var original = OriginalFile(settings);
        return File.Exists(original) ? original : ClientFile(settings);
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

    public static GoodsCatalogOutcome? ApplyToClient(InstallPaths paths, HostSettings settings, Func<HostSettings, IReadOnlyList<ShopGoods>?>? goodsSource = null)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(settings);
        if (!settings.ShopEnabled) return null;
        var target = ClientFile(settings);
        var source = BaseFile(settings);
        if (!File.Exists(source)) return null;
        var goods = (goodsSource ?? ReadGoods)(settings);
        var original = OriginalFile(settings);
        try
        {
            if (goods is null || goods.Count == 0)
            {
                if (File.Exists(original)) File.Copy(original, target, overwrite: true);
                return null;
            }

            var outcome = ClientGoodsCatalog.Generate(File.ReadAllBytes(source), goods, DateTime.Today, MyShopLayout.Load(paths));
            if (!File.Exists(original)) File.Copy(target, original);
            if (File.ReadAllBytes(target).AsSpan().SequenceEqual(outcome.File)) return outcome;
            var staging = target + ".new";
            File.WriteAllBytes(staging, outcome.File);
            File.Move(staging, target, overwrite: true);
            return outcome;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Xml.XmlException)
        {
            throw new HostingException(Loc.F(HostStr.HostClientGoodsStepCouldNotBuildTheMy, target, ex.Message), Loc.T(HostStr.HostClientGoodsStepCheckThatTheClientFolder), ex);
        }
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
            throw new HostingException(Loc.F(HostStr.HostClientGoodsStepCouldNotBuildTheMy, baseFile, ex.Message), Loc.T(HostStr.HostClientGoodsStepCheckThatTheClientFolder), ex);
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
            throw new HostingException(Loc.F(HostStr.HostClientGoodsStepTheMyShopGoodsCould, ex.Message), Loc.T(HostStr.HostClientGoodsStepStartTheDatabaseOrTurn), ex);
        }
    }
}
