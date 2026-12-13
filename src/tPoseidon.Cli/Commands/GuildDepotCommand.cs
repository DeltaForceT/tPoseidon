using Npgsql;
using tPoseidon.Cli.Terminal;
using tPoseidon.Core.Data;
using tPoseidon.Core.Data.Postgres;
using tPoseidon.Hosting;

namespace tPoseidon.Cli.Commands;

internal static class GuildDepotCommand
{
    public static int Run(InstallPaths paths, CommandLine commandLine)
    {
        commandLine.RejectUnknown("guild", "tabs");
        var settings = CommandSupport.LoadSettings(paths);
        var name = commandLine.Option("guild")?.Trim();
        if (string.IsNullOrEmpty(name))
        {
            throw new CliException(Loc.T(CliStr.CliGuildDepotCommandSayWhichGuildTposeidonGuild));
        }

        using var dataSource = NpgsqlDataSource.Create(settings.Database.Connection);
        ActiveSchemaProvider.Set(settings.Database.Schema);
        var guild = new PostgresGuildStore(dataSource).FindGuildByName(name)
            ?? throw new CliException(Loc.F(CliStr.CliGuildCoinsCommandThereIsNoGuildNamed, name));
        var store = new PostgresGuildDepotStore(dataSource);
        var tabs = commandLine.Option("tabs");
        if (tabs is null)
        {
            Console.WriteLine(Loc.F(CliStr.CliGuildDepotCommandDepotTabs, guild.GuildName, store.TabsOf(guild.GuildCode)));
            return 0;
        }

        if (!int.TryParse(tabs, out var wanted) || wanted < 0 || wanted > GuildDepotRules.MaxTabs)
        {
            throw new CliException(Loc.F(CliStr.CliGuildDepotCommandTabsMustBeANumber, GuildDepotRules.MaxTabs, tabs));
        }

        if (!store.SetTabs(guild.GuildCode, wanted))
        {
            throw new CliException(Loc.F(CliStr.CliGuildDepotCommandKeepsItemsInTabsAbove, guild.GuildName, wanted));
        }

        Console.WriteLine(Loc.F(CliStr.CliGuildDepotCommandNowDepotTabsMembersSee, guild.GuildName, wanted));
        return 0;
    }
}
