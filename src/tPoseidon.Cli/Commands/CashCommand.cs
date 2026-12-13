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
        commandLine.RejectUnknown("account", "grant");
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
        if (grant is null)
        {
            Console.WriteLine(Loc.F(CliStr.CliCashCommandCash, account.Username, store.Balance(account.AccountId, settings.ShopStartingCash).ToString("N0", CultureInfo.InvariantCulture)));
            return 0;
        }

        var amount = long.TryParse(grant, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : throw new CliException(Loc.F(CliStr.CliCashCommandIsNotAnAmount, grant));
        var balance = store.Grant(account.AccountId, amount, settings.ShopStartingCash, "console");
        Console.WriteLine(Loc.F(CliStr.CliCashCommandNowCash, account.Username, balance.ToString("N0", CultureInfo.InvariantCulture)));
        return 0;
    }
}
