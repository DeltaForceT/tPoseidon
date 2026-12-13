using System.Globalization;
using Npgsql;
using tPoseidon.Cli.Terminal;
using tPoseidon.Core.Data.Postgres;
using tPoseidon.Hosting;

namespace tPoseidon.Cli.Commands;

internal static class ShopCommand
{
    public static int Run(InstallPaths paths, CommandLine commandLine)
    {
        commandLine.RejectUnknown("add", "remove", "name", "items", "price", "hours", "category", "desc");
        var settings = CommandSupport.LoadSettings(paths);
        var add = commandLine.Option("add");
        var remove = commandLine.Option("remove");
        if (add is not null && remove is not null)
        {
            throw new CliException(Loc.T(CliStr.CliShopCommandUseEitherAddOrRemove));
        }

        using var dataSource = NpgsqlDataSource.Create(settings.Database.Connection);
        ActiveSchemaProvider.Set(settings.Database.Schema);
        var store = new PostgresCashShopStore(dataSource);
        if (remove is not null)
        {
            var code = Number(remove, Loc.T(CliStr.CliShopCommandAGoodsCode));
            Console.WriteLine(store.RemoveGoods(code)
                ? Loc.F(CliStr.CliShopCommandGoodsRemovedFromTheShop, code)
                : Loc.F(CliStr.CliShopCommandThereAreNoGoodsWith, code));
            return 0;
        }

        if (add is not null)
        {
            var goods = ShopGoodsAdmin.Add(store, new ShopGoodsRequest(
                Number(add, Loc.T(CliStr.CliShopCommandAGoodsCode)),
                commandLine.Option("name") ?? string.Empty,
                commandLine.Option("items") ?? string.Empty,
                commandLine.Option("price") is { } price ? Number(price, Loc.T(CliStr.CliShopCommandAPrice)) : 0,
                commandLine.Option("hours") is { } hours ? Number(hours, Loc.T(CliStr.CliShopCommandANumberOfHours)) : 0,
                commandLine.Option("category") is { } category ? (byte)Number(category, Loc.T(CliStr.CliShopCommandACategory)) : (byte)0,
                commandLine.Option("desc") ?? string.Empty));
            Console.WriteLine(Loc.F(CliStr.CliShopCommandGoodsSavedWithItemS, goods.GoodsCode, goods.Name, goods.Items.Count));
            return 0;
        }

        foreach (var line in ShopGoodsAdmin.Describe(store.ListGoods()))
        {
            Console.WriteLine(line);
        }

        return 0;
    }

    private static int Number(string text, string what) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var value)
            ? value
            : throw new CliException(Loc.F(CliStr.CliCampCommandIsNot, text, what));
}
