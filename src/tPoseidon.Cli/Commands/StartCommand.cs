using tPoseidon.Cli.Terminal;
using tPoseidon.Hosting;
using tPoseidon.Hosting.Servers;

namespace tPoseidon.Cli.Commands;

internal sealed class StartCommand
{
    private readonly InstallPaths _paths;
    private readonly CommandLine _commandLine;
    private readonly Prompt _prompt;

    public StartCommand(InstallPaths paths, CommandLine commandLine, Prompt prompt)
    {
        _paths = paths;
        _commandLine = commandLine;
        _prompt = prompt;
    }

    public async Task<int> RunAsync(CancellationToken ct)
    {
        _commandLine.RejectUnknown();
        var settings = CommandSupport.LoadSettings(_paths);
        ClientFolder.EnsureUsable(settings);

        var supervisor = new ServerSupervisor(_paths, settings);
        if (!ServerCatalog.Enabled(settings).Any(server => supervisor.State(server).Running))
        {
            OfferBackupAfterUpdate(settings);
        }

        var observer = new ConsoleStartupObserver();
        try
        {
            await ServerStartup.StartAllAsync(_paths, settings, observer, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is HostingException or OperationCanceledException)
        {
            observer.EndPendingLine();
            throw;
        }

        Console.WriteLine();
        Console.WriteLine(Loc.F(CliStr.CliStartCommandTposeidonIsRunningPlayersConnect, settings.Network.PublicAddress));
        Console.WriteLine(Loc.F(CliStr.CliStartCommandLogs, _paths.Logs));
        Console.WriteLine(Loc.T(CliStr.CliStartCommandStartTheGameWithTposeidon));
        return 0;
    }

    private void OfferBackupAfterUpdate(HostSettings settings)
    {
        if (!ServerStartup.NeedsBackupBeforeStart(settings))
        {
            return;
        }

        if (_commandLine.NoBackup)
        {
            Console.WriteLine(Loc.F(CliStr.CliStartCommandThisDatabaseWasLastUsed, settings.LastStartedVersion, VersionCommand.Current));
            return;
        }

        Console.WriteLine(Loc.F(CliStr.CliStartCommandThisDatabaseWasLastUsed2, settings.LastStartedVersion, VersionCommand.Current));
        Console.WriteLine(Loc.T(CliStr.CliStartCommandANewVersionCanChange));
        if (!_prompt.Confirm(Loc.T(CliStr.CliStartCommandBackUpTheDatabaseFirst), defaultValue: true))
        {
            return;
        }

        try
        {
            BackupCommand.Backup(_paths, settings);
        }
        catch (HostingException ex)
        {
            Console.WriteLine(Loc.T(CliStr.CliStartCommandTheDatabaseCouldNotBe));
            Console.WriteLine(ex.Message);
            if (!_prompt.Interactive)
            {
                throw new CliException(Loc.T(CliStr.CliStartCommandTheServersWereNotStarted), ex);
            }

            if (!_prompt.Confirm(Loc.T(CliStr.CliStartCommandStartWithoutABackup), defaultValue: false))
            {
                throw new CliException(Loc.T(CliStr.CliStartCommandTheServersWereNotStarted2), ex);
            }
        }
    }

    private sealed class ConsoleStartupObserver : IStartupObserver
    {
        private readonly object _gate = new();
        private ServerDefinition? _pending;

        public void CheckingDatabase(string database) => Console.WriteLine(Loc.F(CliStr.CliStartCommandCheckingTheDatabase, database));

        public void UpdatingTables() => Console.WriteLine(Loc.T(CliStr.CliStartCommandUpdatingTheDatabaseTables));

        public void RebuildingServerData() => Console.WriteLine(Loc.T(CliStr.CliStartCommandRebuildingTheServerDataFrom));

        public void StartingServers() => Console.WriteLine(Loc.T(CliStr.CliStartCommandStartingTheServers));

        public void RollingBack()
        {
            EndPendingLine();
            Console.WriteLine(Loc.T(CliStr.CliStartCommandStoppingTheServersThatDid));
        }

        public void Failed(ServerDefinition server)
        {
        }

        public void Report(ServerStartReport value)
        {
            lock (_gate)
            {
                Write(value);
            }
        }

        private void Write(ServerStartReport value)
        {
            switch (value.Stage)
            {
                case ServerStartStage.AlreadyRunning:
                    BreakLine();
                    Console.WriteLine(Loc.F(CliStr.CliStartCommandAlreadyRunningPid, value.Server.Title, value.ProcessId));
                    break;
                case ServerStartStage.Starting:
                    BreakLine();
                    Console.Write(Loc.F(CliStr.CliStartCommandStartingOnPort, value.Server.Title, value.Port));
                    _pending = value.Server;
                    break;
                case ServerStartStage.Up:
                    if (_pending != value.Server)
                    {
                        BreakLine();
                        Console.Write(Loc.F(CliStr.CliStartCommandStartingOnPort, value.Server.Title, value.Port));
                    }

                    Console.WriteLine(Loc.F(CliStr.CliStartCommandUpPid, value.ProcessId));
                    _pending = null;
                    break;
            }
        }

        private void BreakLine()
        {
            if (_pending is not null)
            {
                Console.WriteLine();
                _pending = null;
            }
        }

        public void EndPendingLine()
        {
            if (_pending is not null)
            {
                Console.WriteLine(Loc.T(CliStr.CliStartCommandFailed));
                _pending = null;
            }
        }
    }
}
