using System.Globalization;
using Npgsql;
using tPoseidon.Cli.Terminal;
using tPoseidon.Core.Data.Postgres;
using tPoseidon.Hosting;

namespace tPoseidon.Cli.Commands;

internal static class CashCommand
{
    public static int Run(InstallPaths paths, CommandLine commandLine)
    {
        commandLine.RejectUnknown("account", "grant", "take");
        var settings = CommandSupport.LoadSettings(paths);
        var name = commandLine.Option("account")?.Trim();
        if (string.IsNullOrEmpty(name))
        {
            throw new CliException(Loc.T(CliStr.CliCashCommandSayWhichAccountTposeidonCash));
        }

        if (settings.ShopCash != "balance")
        {
            Console.WriteLine(Loc.F(CliStr.CliCashCommandTheItemShopIsSet, settings.ShopCash));
        }

        using var dataSource = NpgsqlDataSource.Create(settings.Database.Connection);
        ActiveSchemaProvider.Set(settings.Database.Schema);
        var account = new PostgresAccountStore(dataSource).GetAccountByUsername(name)
            ?? throw new CliException(Loc.F(CliStr.CliCashCommandThereIsNoAccountNamed, name));
        var store = new PostgresCashShopStore(dataSource);
        var grant = commandLine.Option("grant");
        var take = commandLine.Option("take");
        if (grant is not null && take is not null)
        {
            throw new CliException(Loc.T(CliStr.CliCashCommandGrantOrTake));
        }

        if (grant is null && take is null)
        {
            Console.WriteLine(Loc.F(CliStr.CliCashCommandCash, account.Username, store.Balance(account.AccountId, settings.ShopStartingCash).ToString("N0", CultureInfo.InvariantCulture)));
            return 0;
        }

        var text = grant ?? take!;
        var amount = long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : throw new CliException(Loc.F(CliStr.CliCashCommandIsNotAnAmount, text));
        if (take is not null && amount < 0)
        {
            throw new CliException(Loc.F(CliStr.CliCashCommandIsNotAnAmount, text));
        }

        var balance = store.Grant(account.AccountId, take is not null ? -amount : amount, settings.ShopStartingCash, take is not null ? "console-take" : "console");
        Console.WriteLine(Loc.F(CliStr.CliCashCommandNowCash, account.Username, balance.ToString("N0", CultureInfo.InvariantCulture)));
        return 0;
    }
}
