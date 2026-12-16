using tPoseidon.Cli.Terminal;
using tPoseidon.Hosting;
using tPoseidon.Hosting.Database;
using tPoseidon.Hosting.Servers;

namespace tPoseidon.Cli.Commands;

internal static class StatusCommand
{
    public static int Run(InstallPaths paths, CommandLine commandLine)
    {
        commandLine.RejectUnknown();
        Console.WriteLine(Loc.F(CliStr.CliHelpCommandTposeidon, VersionCommand.Current));
        Console.WriteLine(Loc.F(CliStr.CliStatusCommandFolder, paths.Root));
        var settings = HostSettings.Load(paths);
        if (settings is null)
        {
            Console.WriteLine(Loc.T(CliStr.CliStatusCommandNotSetUpYetRun));
            return 0;
        }

        Console.WriteLine(Loc.F(CliStr.CliStatusCommandClient, settings.ClientFolder));
        Console.WriteLine(ClientFolder.DescribeLanguage(settings));
        Console.WriteLine(Loc.F(CliStr.CliStatusCommandPlayersConnectingTo, settings.Network.Audience.ToString().ToLowerInvariant(), settings.Network.PublicAddress));
        Console.WriteLine(Loc.F(CliStr.CliStatusCommandDatabase, settings.Database.Describe(), DatabaseState(settings)));

        Console.WriteLine();
        var supervisor = new ServerSupervisor(paths, settings);
        foreach (var server in ServerCatalog.Enabled(settings))
        {
            var state = supervisor.State(server);
            var port = server.Port(settings.Ports);
            var text = state.ProcessId switch
            {
                null => "stopped",
                { } pid when state.Listening => Loc.F(CliStr.CliStatusCommandRunningPid, pid),
                { } pid => Loc.F(CliStr.CliStatusCommandStartingOrNotAnsweringPid, pid),
            };
            Console.WriteLine(Loc.F(CliStr.CliStatusCommandPort, server.Title, port, text));
        }

        Console.WriteLine();
        Console.WriteLine(Loc.F(CliStr.CliStatusCommandLogs, paths.Logs));
        Console.WriteLine(Loc.F(CliStr.CliStatusCommandCrashes, paths.CrashDumps));
        return 0;
    }

    private static string DatabaseState(HostSettings settings)
    {
        try
        {
            var version = DatabaseAdmin.CheckServerAsync(settings.Database.Connection, CancellationToken.None).GetAwaiter().GetResult();
            return Loc.F(CliStr.CliStatusCommandReachablePostgresql, version.Major, version.Minor);
        }
        catch (HostingException ex)
        {
            return Loc.F(CliStr.CliStatusCommandNotReachable, ex.Message);
        }
    }
}
