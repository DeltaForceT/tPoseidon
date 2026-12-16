using tPoseidon.Cli.Terminal;
using tPoseidon.Hosting;

namespace tPoseidon.Cli.Commands;

internal static class PlayCommand
{
    public static async Task<int> RunAsync(InstallPaths paths, CommandLine commandLine, Prompt prompt, CancellationToken ct)
    {
        commandLine.RejectUnknown("account", "server", "client", "web-url");
        if (commandLine.Option("server") is { } server)
        {
            return await RunRemoteAsync(paths, commandLine, prompt, server.Trim(), ct).ConfigureAwait(false);
        }

        if (commandLine.Option("client") is not null || commandLine.Option("web-url") is not null)
        {
            throw new CliException(Loc.T(CliStr.CliPlayCommandClientAndWebUrlOnly));
        }

        var settings = CommandSupport.LoadSettings(paths);
        if (commandLine.Option("account") is { } requested)
        {
            var chosen = PlayAccount.Choose(settings, new DatabaseAccountDirectory(settings.Database), requested);
            settings.Save(paths);
            Console.WriteLine(Loc.F(CliStr.CliPlayCommandPlayNowLogsInWith, chosen));
        }
        else if (settings.Launch.Account.Length > 0)
        {
            Console.WriteLine(Loc.F(CliStr.CliPlayCommandPlayLogsInWithSwitch, settings.Launch.Account));
        }

        Console.WriteLine(ClientFolder.Plan(settings).Explanation);
        var launch = GameClientLauncher.Launch(settings, paths);
        Console.WriteLine(Loc.F(CliStr.CliPlayCommandStartedTheGameClientConnecting, launch.Target));
        return ReportQuickExit(launch);
    }

    private static async Task<int> RunRemoteAsync(InstallPaths paths, CommandLine commandLine, Prompt prompt, string server, CancellationToken ct)
    {
        var account = commandLine.Option("account")?.Trim();
        if (string.IsNullOrEmpty(account))
        {
            throw new CliException(Loc.T(CliStr.CliPlayCommandSayWhichAccountToLog));
        }

        var settings = HostSettings.Load(paths) ?? new HostSettings();
        if (commandLine.Option("client") is { } folder)
        {
            settings.ClientFolder = Path.GetFullPath(folder.Trim().Trim('"'));
        }

        if (string.IsNullOrWhiteSpace(settings.ClientFolder))
        {
            throw new CliException(Loc.T(CliStr.CliPlayCommandSayWhereYourGameClient));
        }

        var password = prompt.AskSecret(Loc.F(CliStr.CliPlayCommandPasswordForOn, account, server));
        var endpoint = PlayTicketClient.Endpoint(server, settings.Ports.Shop, commandLine.Option("web-url"));
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        var serverService = await PlayTicketClient.RequestAsync(http, endpoint, account, password, ct).ConfigureAwait(false);
        if (serverService is not null && settings.Launch.ClientLanguage.Length == 0 && string.Equals(settings.Launch.ServiceName, ClientFolder.AutomaticService, StringComparison.OrdinalIgnoreCase))
        {
            settings.Launch.ServiceName = serverService;
        }

        settings.Network.PublicAddress = server;
        settings.Launch.Account = account;
        Console.WriteLine(ClientFolder.Plan(settings).Explanation);
        var launch = GameClientLauncher.LaunchWithTicket(settings, paths);
        Console.WriteLine(Loc.F(CliStr.CliPlayCommandLoggedInStartedTheGame, launch.Target));
        return ReportQuickExit(launch);
    }

    private static int ReportQuickExit(ClientLaunch launch)
    {
        if (launch.Closed.GetAwaiter().GetResult() is not { } message)
        {
            return 0;
        }

        Console.Error.WriteLine(message);
        return 1;
    }
}
