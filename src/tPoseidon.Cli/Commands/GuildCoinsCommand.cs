using Npgsql;
using tPoseidon.Cli.Terminal;
using tPoseidon.Core.Data;
using tPoseidon.Core.Data.Postgres;
using tPoseidon.Hosting;

namespace tPoseidon.Cli.Commands;

internal static class GuildCoinsCommand
{
    public static int Run(InstallPaths paths, CommandLine commandLine)
    {
        commandLine.RejectUnknown("guild", "add");
        var settings = CommandSupport.LoadSettings(paths);
        var name = commandLine.Option("guild")?.Trim();
        if (string.IsNullOrEmpty(name))
        {
            throw new CliException(Loc.T(CliStr.CliGuildCoinsCommandSayWhichGuildTposeidonGuild));
        }

        using var dataSource = NpgsqlDataSource.Create(settings.Database.Connection);
        ActiveSchemaProvider.Set(settings.Database.Schema);
        var guild = new PostgresGuildStore(dataSource).FindGuildByName(name)
            ?? throw new CliException(Loc.F(CliStr.CliGuildCoinsCommandThereIsNoGuildNamed, name));
        var store = new PostgresGuildShopStore(dataSource);
        var add = commandLine.Option("add");
        if (add is null)
        {
            var state = store.StateOf(guild.GuildCode) ?? throw new CliException(Loc.F(CliStr.CliGuildCoinsCommandThereIsNoGuildNamed, name));
            Console.WriteLine(Loc.F(CliStr.CliGuildCoinsCommandGuildCoins, guild.GuildName, state.Coins));
            return 0;
        }

        if (!int.TryParse(add, out var amount))
        {
            throw new CliException(Loc.F(CliStr.CliGuildCoinsCommandAddMustBeAWhole, add));
        }

        var total = store.AddCoins(guild.GuildCode, amount)
            ?? throw new CliException(Loc.F(CliStr.CliGuildCoinsCommandCannotGoBelowOrAbove, guild.GuildName, int.MaxValue, amount));
        Console.WriteLine(Loc.F(CliStr.CliGuildCoinsCommandNowGuildCoinsMembersSee, guild.GuildName, total));
        return 0;
    }
}
