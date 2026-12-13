using Avalonia.Threading;
using Npgsql;
using tPoseidon.Core.Content;
using tPoseidon.Core.Data;
using tPoseidon.Hosting;
using tPoseidon.Hosting.Content;
using tPoseidon.Hosting.Database;
using tPoseidon.Hosting.Processes;
using tPoseidon.Hosting.Servers;
using tPoseidon.Hosting.Updates;

namespace tPoseidon.Panel;

public enum ServiceTransition
{
    Refreshed,
    Started,
    Stopped,
    Crashed,
}

public sealed class ServiceModel
{
    public const string DatabaseName = "Postgres";

    public ServiceModel(ServerDefinition? server, int port)
    {
        Server = server;
        Port = port;
    }

    public ServerDefinition? Server { get; }

    public string Name => Server?.ShortName ?? DatabaseName;

    public string Title => Server?.Title ?? "PostgreSQL";

    public bool IsDatabase => Server is null;

    public int Port { get; internal set; }

    public ServerStatus Status { get; internal set; } = ServerStatus.Stopped;

    public DateTime? StartedUtc { get; internal set; }

    public double Cpu { get; internal set; }

    public double RamMb { get; internal set; }

    public string? Detail { get; internal set; }

    public bool Busy { get; internal set; }

    public bool Measured { get; internal set; }

    internal bool StopRequested { get; set; }
}

public sealed record PanelNotice(BannerKind Kind, string Title, string? Detail);

public sealed class PanelHost
{
    private const int DatabaseProbeEveryTicks = 5;
    private const int DefaultPostgresPort = 5432;
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(1);

    private readonly DispatcherTimer _poll = new() { Interval = PollInterval };
    private readonly ProcessMeter _meter = new();
    private List<ServiceModel> _services = [];
    private bool _launching;
    private bool _sampling;
    private bool _ended;
    private bool _firstSample = true;
    private int _tick;
    private string? _lastDatabaseState;

    public PanelHost(InstallPaths paths)
    {
        Paths = paths;
        Updater = new PanelUpdater(this);
        Keeper = new EventKeeper(this);
        _poll.Tick += (_, _) => Poll();
    }

    public event Action? ServicesRebuilt;

    public event Action<ServiceModel, ServiceTransition>? ServiceChanged;

    public event Action<PanelNotice>? Notice;

    public event Action? PlayAccountChanged;

    public InstallPaths Paths { get; }

    public PanelUpdater Updater { get; }

    public EventKeeper Keeper { get; }

    public HostSettings? Settings { get; private set; }

    public bool IsSetUp => Settings is not null;

    public bool AnyBusy => _services.Any(service => service.Busy);

    public IReadOnlyList<ServiceModel> Services => _services;

    public IEnumerable<ServiceModel> Servers => _services.Where(service => !service.IsDatabase);

    public void Reload()
    {
        try
        {
            Settings = HostSettings.Load(Paths);
        }
        catch (HostingException ex)
        {
            Settings = null;
            LogHub.Write(LogHub.PanelSource, LogLevel.Error, ex.Summary);
            Notify(BannerKind.Error, ex.Summary, ex.Hint);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Settings = null;
            LogHub.Write(LogHub.PanelSource, LogLevel.Error, Loc.F(Str.PanelHostCouldNotBeRead, Paths.SettingsFile, ex.Message));
            Notify(BannerKind.Error, Loc.T(Str.PanelHostTheSettingsCouldNotBe), $"{Paths.SettingsFile}: {ex.Message}");
        }

        var settings = Settings ?? new HostSettings();
        var services = new List<ServiceModel> { new(null, DatabasePort(settings)) };
        services.AddRange(ServerCatalog.Enabled(settings).Select(server => new ServiceModel(server, server.Port(settings.Ports))));
        _services = services;
        _firstSample = true;
        _tick = 0;
        _lastDatabaseState = null;
        LogHub.Follow(Settings is null
            ? []
            : ServerCatalog.Enabled(settings).Select(server => new LogSource(server.ShortName, Paths.LogFile(server.Name))).ToList());
        ServicesRebuilt?.Invoke();
        Poll();
    }

    public void Begin()
    {
        _ended = false;
        _poll.Start();
        Updater.Begin();
        Keeper.Begin();
    }

    public void End()
    {
        _ended = true;
        _poll.Stop();
        Updater.End();
        Keeper.End();
        LogHub.StopFollowing();
    }

    public async Task StartAllAsync()
    {
        if (Settings is not { } settings || AnyBusy)
        {
            return;
        }

        var servers = Servers.ToList();
        foreach (var service in servers)
        {
            service.Busy = true;
            service.StopRequested = false;
        }

        var observer = new StartupObserver(this);
        try
        {
            await Task.Run(() => ServerStartup.StartAllAsync(Paths, settings, observer, CancellationToken.None)).ConfigureAwait(true);
            LogHub.Write(LogHub.PanelSource, LogLevel.Info, Loc.F(Str.PanelHostAllServersAreRunningPlayers, settings.Network.PublicAddress));
        }
        catch (HostingException ex)
        {
            if (observer.Current is { } failed)
            {
                failed.Status = ServerStatus.Crashed;
                failed.Detail = ex.Summary;
                ServiceChanged?.Invoke(failed, ServiceTransition.Crashed);
            }

            foreach (var service in servers.Where(service => service != observer.Current))
            {
                service.StopRequested = true;
            }

            Fail(observer.Current?.Name ?? LogHub.PanelSource, ex);
        }
        finally
        {
            foreach (var service in servers)
            {
                service.Busy = false;
            }

            Poll();
        }
    }

    public async Task StopAllAsync()
    {
        if (Settings is not { } settings || AnyBusy)
        {
            return;
        }

        var servers = Servers.ToList();
        foreach (var service in servers)
        {
            service.Busy = true;
            service.StopRequested = true;
        }

        try
        {
            var stopped = await Task.Run(() => ServerStartup.StopAll(Paths, settings)).ConfigureAwait(true);
            foreach (var definition in stopped)
            {
                if (servers.FirstOrDefault(service => service.Server == definition) is { } service)
                {
                    MarkStopped(service);
                }
            }

            LogHub.Write(LogHub.PanelSource, LogLevel.Info, Loc.T(Str.PanelHostAllServersAreStoppedPostgresql));
        }
        finally
        {
            foreach (var service in servers)
            {
                service.Busy = false;
            }

            Poll();
        }
    }

    public async Task RestartAllAsync()
    {
        await StopAllAsync().ConfigureAwait(true);
        await StartAllAsync().ConfigureAwait(true);
    }

    public async Task StartAsync(ServiceModel service)
    {
        ArgumentNullException.ThrowIfNull(service);
        if (Settings is not { } settings || service.Server is not { } server || service.Busy)
        {
            return;
        }

        service.Busy = true;
        service.StopRequested = false;
        var progress = new StartupObserver(this);
        try
        {
            await Task.Run(() => new ServerSupervisor(Paths, settings).StartAsync(server, progress, CancellationToken.None)).ConfigureAwait(true);
        }
        catch (HostingException ex)
        {
            service.Status = ServerStatus.Crashed;
            service.Detail = ex.Summary;
            ServiceChanged?.Invoke(service, ServiceTransition.Crashed);
            Fail(service.Name, ex);
        }
        finally
        {
            service.Busy = false;
            Poll();
        }
    }

    public async Task StopAsync(ServiceModel service)
    {
        ArgumentNullException.ThrowIfNull(service);
        if (Settings is not { } settings || service.Server is not { } server || service.Busy)
        {
            return;
        }

        service.Busy = true;
        service.StopRequested = true;
        try
        {
            var stopped = await Task.Run(() => new ServerSupervisor(Paths, settings).Stop(server)).ConfigureAwait(true);
            MarkStopped(service);
            if (stopped)
            {
                LogHub.Write(service.Name, LogLevel.Info, Loc.F(Str.PanelHostStopped, server.Title));
            }
        }
        finally
        {
            service.Busy = false;
            Poll();
        }
    }

    public async Task RestartAsync(ServiceModel service)
    {
        ArgumentNullException.ThrowIfNull(service);
        await StopAsync(service).ConfigureAwait(true);
        await StartAsync(service).ConfigureAwait(true);
    }

    public bool AnyServerRunning() => Settings is { } settings && new ServerSupervisor(Paths, settings).AnyRunning();

    public async Task BackupAsync()
    {
        if (Settings is not { } settings)
        {
            return;
        }

        if (Servers.Any(service => service.Status is ServerStatus.Running or ServerStatus.Starting))
        {
            Notify(BannerKind.Warning, Loc.T(Str.PanelHostStopTheServersBeforeA), Loc.T(Str.PanelHostABackupTakenWhileThe));
            return;
        }

        try
        {
            var tool = await Task.Run(() => DatabaseBackup.Locate(settings)).ConfigureAwait(true);
            LogHub.Write(LogHub.PanelSource, LogLevel.Info, Loc.F(Str.PanelHostBackingUpWith, settings.Database.Describe(), tool.Describe()));
            var target = await Task.Run(() => DatabaseBackup.Run(Paths, settings, tool)).ConfigureAwait(true);
            LogHub.Write(LogHub.PanelSource, LogLevel.Info, Loc.F(Str.PanelHostBackupWrittenTo, target, DatabaseBackup.RestoreHint(target)));
            Notify(BannerKind.Success, Loc.T(Str.PanelHostBackupWritten), target);
        }
        catch (HostingException ex)
        {
            Fail(LogHub.PanelSource, ex);
        }
    }

    public async Task PublishLauncherUpdateAsync()
    {
        if (Settings is not { } settings)
        {
            return;
        }

        try
        {
            var outcome = await Task.Run(() => UpdateChannel.Publish(Paths, settings)).ConfigureAwait(true);
            var manifest = outcome.Manifest;
            var summary = Loc.F(Str.PanelHostFilesNewsItems, manifest.Files.Count, manifest.News.Count);
            LogHub.Write(LogHub.PanelSource, LogLevel.Info, Loc.F(Str.PanelHostPublishedTheLauncherUpdate, manifest.Name, summary));
            Notify(BannerKind.Success, Loc.T(Str.PanelHostLauncherUpdatePublished), Loc.F(Str.PanelHostFolder, summary, Paths.Updates));
        }
        catch (HostingException ex)
        {
            Fail(LogHub.PanelSource, ex);
        }
    }

    public async Task<bool> LaunchClientAsync()
    {
        if (Settings is not { } settings || _launching)
        {
            return false;
        }

        _launching = true;
        try
        {
            var (explanation, launch) = await Task.Run(() => (ClientFolder.Plan(settings).Explanation, GameClientLauncher.Launch(settings, Paths))).ConfigureAwait(true);
            LogHub.Write(LogHub.PanelSource, LogLevel.Info, explanation);
            foreach (var note in launch.Notes)
            {
                LogHub.Write(LogHub.PanelSource, LogLevel.Info, note);
            }

            LogHub.Write(LogHub.PanelSource, LogLevel.Info, Loc.F(Str.PanelHostStartedTheGameClientConnecting, launch.Target));
            _ = ReportQuickExitAsync(launch);
            return true;
        }
        catch (HostingException ex)
        {
            Fail(LogHub.PanelSource, ex);
            return false;
        }
        finally
        {
            _launching = false;
        }
    }

    public async Task<ContentOutcomeKind?> RestoreClientDataAsync()
    {
        if (Settings is not { } settings)
        {
            return null;
        }

        try
        {
            var executable = Path.Combine(settings.ClientFolder, settings.ClientExecutable);
            var outcome = await Task.Run(() => ContentPlayStep.Restore(settings, () => RunningClient.IsRunning(executable))).ConfigureAwait(true);
            foreach (var note in ContentPlayStep.Describe(outcome))
            {
                LogHub.Write(LogHub.PanelSource, LogLevel.Info, note);
            }

            return outcome.Kind;
        }
        catch (HostingException ex)
        {
            Fail(LogHub.PanelSource, ex);
            return null;
        }
    }

    private static async Task ReportQuickExitAsync(ClientLaunch launch)
    {
        if (await launch.Closed.ConfigureAwait(false) is { } message)
        {
            LogHub.Write(LogHub.PanelSource, LogLevel.Error, message);
        }
    }

    public string PlayAccountName => Settings?.Launch.Account ?? "";

    public string ClientLanguage => Settings?.Launch.ServiceName is { Length: > 0 } service ? service : ClientFolder.AutomaticService;

    public ClientDisplay? ClientDisplay => Settings?.Launch.Display;

    public async Task ChooseClientDisplayAsync(ClientDisplay? display)
    {
        if (Settings is not { } settings)
        {
            return;
        }

        try
        {
            if (display is not null)
            {
                ClientDisplay.Validated(display);
            }

            await Task.Run(() =>
            {
                settings.Launch.Display = display;
                settings.Save(Paths);
            }).ConfigureAwait(true);
            var text = display is null
                ? Loc.T(Str.PanelHostPlayKeepsWhateverTheClient)
                : Loc.F(Str.PanelHostPlayStartsTheClientAt, display.Resolution.Label, (display.FullScreen ? Loc.T(Str.PanelHostFullScreen) : Loc.T(Str.PanelHostInAWindow)));
            LogHub.Write(LogHub.PanelSource, LogLevel.Info, text);
            Notify(BannerKind.Success, Loc.T(Str.MainWindowGameWindow), text);
        }
        catch (HostingException ex)
        {
            Fail(LogHub.PanelSource, ex);
        }
    }

    public async Task ChooseClientLanguageAsync(string service)
    {
        if (Settings is not { } settings)
        {
            return;
        }

        try
        {
            await Task.Run(() =>
            {
                settings.Launch.ServiceName = service;
                settings.Save(Paths);
            }).ConfigureAwait(true);
            var mode = service switch
            {
                ClientFolder.KoreanService => Loc.T(Str.LauncherWizardWindowKorean),
                ClientFolder.EnglishService => Loc.T(Str.LauncherWizardWindowEnglish),
                _ => Loc.T(Str.PanelHostTheLanguageOfTheGame),
            };
            LogHub.Write(LogHub.PanelSource, LogLevel.Info, Loc.F(Str.PanelHostPlayNowStartsTheClient, mode));
            Notify(BannerKind.Success, Loc.F(Str.PanelHostClientLanguage, mode), Loc.T(Str.MiscPagesPlayUsesItFromThe));
        }
        catch (HostingException ex)
        {
            Fail(LogHub.PanelSource, ex);
        }
    }

    public async Task<bool> SaveUpdateSettingsAsync(UpdateSettings value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (Settings is not { } settings || value.Problems().Count > 0)
        {
            return false;
        }

        try
        {
            await Task.Run(() =>
            {
                settings.Updates = value;
                settings.Save(Paths);
            }).ConfigureAwait(true);
            LogHub.Write(LogHub.PanelSource, LogLevel.Info, Loc.F(Str.PanelHostUpdateSettingsSavedChannel, value.Mode, value.Channel));
            Notify(BannerKind.Success, Loc.T(Str.PanelHostUpdateSettingsSaved), null);
            await Updater.CheckAsync(manual: false).ConfigureAwait(true);
            return true;
        }
        catch (Exception ex) when (ex is HostingException or IOException or UnauthorizedAccessException)
        {
            LogHub.Write(LogHub.PanelSource, LogLevel.Error, Loc.F(Str.PanelHostTheUpdateSettingsCouldNot, ex.Message));
            return false;
        }
    }

    public int CharacterSlots => Settings?.CharacterSlots ?? CharacterSlotRules.Default;

    public async Task<bool> ChooseCharacterSlotsAsync(int slots)
    {
        if (Settings is not { } settings || !CharacterSlotRules.IsValid(slots))
        {
            return false;
        }

        try
        {
            await Task.Run(() =>
            {
                settings.CharacterSlots = slots;
                settings.Save(Paths);
            }).ConfigureAwait(true);
            LogHub.Write(LogHub.PanelSource, LogLevel.Info, Loc.F(Str.PanelHostCharacterSlotsPerAccountRestart, slots));
            Notify(BannerKind.Success, Loc.F(Str.PanelHostCharacterSlotsPerAccount, slots), Loc.T(Str.PanelHostRestartTheServersSoThe));
            return true;
        }
        catch (HostingException ex)
        {
            Fail(LogHub.PanelSource, ex);
            return false;
        }
    }

    public int GuildCoinsPerWin => Settings?.GuildCoinsPerWin ?? GuildCoinRules.DefaultPerWin;

    public async Task<bool> ChooseGuildCoinsPerWinAsync(int coins)
    {
        if (Settings is not { } settings || !GuildCoinRules.IsValid(coins))
        {
            return false;
        }

        try
        {
            await Task.Run(() =>
            {
                settings.GuildCoinsPerWin = coins;
                settings.Save(Paths);
            }).ConfigureAwait(true);
            LogHub.Write(LogHub.PanelSource, LogLevel.Info, Loc.F(Str.PanelHostGuildCoinsPerGuildGame, coins));
            Notify(BannerKind.Success, Loc.F(Str.PanelHostGuildCoinsPerWin, coins), Loc.T(Str.PanelHostRestartTheServersSoThe2));
            return true;
        }
        catch (HostingException ex)
        {
            Fail(LogHub.PanelSource, ex);
            return false;
        }
    }

    public async Task<IReadOnlyList<string>> ListAccountsAsync()
    {
        if (Settings is not { } settings)
        {
            return [];
        }

        try
        {
            return await Task.Run(() => new DatabaseAccountDirectory(settings.Database).Names()).ConfigureAwait(true);
        }
        catch (HostingException ex)
        {
            Fail(LogHub.PanelSource, ex);
            return [];
        }
    }

    public async Task ChoosePlayAccountAsync(string username)
    {
        if (Settings is not { } settings)
        {
            return;
        }

        try
        {
            var chosen = await Task.Run(() =>
            {
                var name = PlayAccount.Choose(settings, new DatabaseAccountDirectory(settings.Database), username);
                settings.Save(Paths);
                return name;
            }).ConfigureAwait(true);
            LogHub.Write(LogHub.PanelSource, LogLevel.Info, Loc.F(Str.PanelHostPlayNowLogsInWith, chosen));
            PlayAccountChanged?.Invoke();
        }
        catch (HostingException ex)
        {
            Fail(LogHub.PanelSource, ex);
        }
    }

    public void Notify(BannerKind kind, string title, string? detail) => Notice?.Invoke(new PanelNotice(kind, title, detail));

    private void Fail(string source, HostingException ex)
    {
        LogHub.Write(source, LogLevel.Error, ex.Summary);
        if (ex.Hint is { } hint)
        {
            foreach (var line in hint.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                LogHub.Write(source, LogLevel.Info, line);
            }
        }

        Notify(BannerKind.Error, ex.Summary, ex.Hint?.Split('\n')[0].Trim());
    }

    private void MarkStopped(ServiceModel service)
    {
        if (service.Status == ServerStatus.Stopped)
        {
            return;
        }

        service.Status = ServerStatus.Stopped;
        service.StartedUtc = null;
        service.Detail = null;
        ServiceChanged?.Invoke(service, ServiceTransition.Stopped);
    }

    private static int DatabasePort(HostSettings settings) =>
        string.IsNullOrEmpty(settings.Database.Connection) ? DefaultPostgresPort : new NpgsqlConnectionStringBuilder(settings.Database.Connection).Port;

    private void Poll()
    {
        if (_sampling)
        {
            return;
        }

        _sampling = true;
        var services = _services;
        var settings = Settings;
        var probeDatabase = settings is not null && _tick++ % DatabaseProbeEveryTicks == 0;
        _ = Task.Run(() => Sample(services, settings, probeDatabase)).ContinueWith(
            task => Dispatcher.UIThread.Post(() =>
            {
                _sampling = false;
                if (task.Exception is { } error)
                {
                    LogHub.Write(LogHub.PanelSource, LogLevel.Error, Loc.F(Str.PanelHostReadingTheServerStateFailed, error.GetBaseException().Message));
                    return;
                }

                if (!_ended && services == _services)
                {
                    Apply(task.Result);
                }
            }),
            CancellationToken.None,
            TaskContinuationOptions.None,
            TaskScheduler.Default);
    }

    private sealed record ServerSample(ServiceModel Service, ServerState? State, ProcessUsage? Usage);

    private sealed record Sampled(IReadOnlyList<ServerSample> Servers, DatabaseSample? Database);

    private sealed record DatabaseSample(Version? Version, string? Problem);

    private Sampled Sample(IReadOnlyList<ServiceModel> services, HostSettings? settings, bool probeDatabase)
    {
        if (settings is null)
        {
            return new Sampled([], null);
        }

        var supervisor = new ServerSupervisor(Paths, settings);
        var samples = new List<ServerSample>();
        var running = services.Where(service => service.Server is not null).ToList();
        var states = supervisor.States(running.Select(service => service.Server!).ToList());
        foreach (var (service, state) in running.Zip(states))
        {
            var usage = state.ProcessId is { } pid ? _meter.Sample(pid) : null;
            samples.Add(new ServerSample(service, state, usage));
        }

        DatabaseSample? database = null;
        if (probeDatabase)
        {
            try
            {
                database = new DatabaseSample(DatabaseAdmin.ProbeAsync(settings.Database.Connection, CancellationToken.None).GetAwaiter().GetResult(), null);
            }
            catch (HostingException ex)
            {
                database = new DatabaseSample(null, ex.Summary);
            }
        }

        return new Sampled(samples, database);
    }

    private void Apply(Sampled sampled)
    {
        var silent = _firstSample;
        _firstSample = false;
        foreach (var sample in sampled.Servers)
        {
            ApplyServer(sample, silent);
        }

        if (sampled.Database is { } database && _services.FirstOrDefault(service => service.IsDatabase) is { } row)
        {
            ApplyDatabase(row, database, silent);
        }

        foreach (var service in _services)
        {
            ServiceChanged?.Invoke(service, ServiceTransition.Refreshed);
        }
    }

    private void ApplyServer(ServerSample sample, bool silent)
    {
        var service = sample.Service;
        var state = sample.State!;
        service.Measured = sample.Usage is not null;
        service.Cpu = sample.Usage?.CpuPercent ?? 0;
        service.RamMb = sample.Usage?.MemoryMegabytes ?? 0;
        service.StartedUtc = state.StartedUtc;
        if (service.Busy)
        {
            return;
        }

        var previous = service.Status;
        var next = state.Running
            ? state.Listening ? ServerStatus.Running : ServerStatus.Starting
            : previous is ServerStatus.Running or ServerStatus.Starting && !service.StopRequested ? ServerStatus.Crashed
            : previous == ServerStatus.Crashed ? ServerStatus.Crashed
            : ServerStatus.Stopped;
        if (next == previous)
        {
            return;
        }

        service.Status = next;
        if (next == ServerStatus.Running)
        {
            service.Detail = null;
            if (!silent)
            {
                ServiceChanged?.Invoke(service, ServiceTransition.Started);
            }
        }
        else if (next == ServerStatus.Crashed)
        {
            service.Detail = Loc.T(Str.PanelHostStoppedUnexpectedly);
            LogHub.Write(service.Name, LogLevel.Error, Loc.F(Str.PanelHostStoppedUnexpectedlyItsLastLines, service.Title, Paths.LogFile(service.Server!.Name)));
            Notify(BannerKind.Error, Loc.F(Str.PanelHostStoppedUnexpectedly2, service.Title), Loc.T(Str.PanelHostOpenItsLogToSee));
            ServiceChanged?.Invoke(service, ServiceTransition.Crashed);
        }
        else if (next == ServerStatus.Stopped)
        {
            ServiceChanged?.Invoke(service, ServiceTransition.Stopped);
        }
    }

    private void ApplyDatabase(ServiceModel row, DatabaseSample sample, bool silent)
    {
        var describe = Settings?.Database.Describe() ?? "";
        if (sample.Version is { } version)
        {
            var text = Loc.F(Str.PanelHostPostgresql, version.Major, version.Minor);
            row.Detail = text;
            if (row.Status != ServerStatus.Running)
            {
                row.Status = ServerStatus.Running;
                ServiceChanged?.Invoke(row, silent ? ServiceTransition.Refreshed : ServiceTransition.Started);
            }

            if (_lastDatabaseState != text)
            {
                _lastDatabaseState = text;
                LogHub.Write(row.Name, LogLevel.Info, Loc.F(Str.PanelHostIsReachable, text, describe));
            }

            return;
        }

        var wasUp = row.Status == ServerStatus.Running;
        row.Status = wasUp || row.Status == ServerStatus.Crashed ? ServerStatus.Crashed : ServerStatus.Stopped;
        row.Detail = Loc.T(Str.MainWindowNotReachable);
        if (wasUp)
        {
            ServiceChanged?.Invoke(row, ServiceTransition.Crashed);
        }

        if (_lastDatabaseState != sample.Problem)
        {
            _lastDatabaseState = sample.Problem;
            LogHub.Write(row.Name, LogLevel.Error, Loc.F(Str.PanelHostPostgresqlIsNotReachable, sample.Problem));
        }
    }

    private sealed class StartupObserver : IStartupObserver
    {
        private readonly PanelHost _host;

        public StartupObserver(PanelHost host)
        {
            _host = host;
        }

        public ServiceModel? Current { get; private set; }

        public void CheckingDatabase(string database) => LogHub.Post(ServiceModel.DatabaseName, LogLevel.Info, Loc.F(Str.PanelHostCheckingTheDatabase, database));

        public void UpdatingTables() => LogHub.Post(ServiceModel.DatabaseName, LogLevel.Info, Loc.T(Str.PanelHostUpdatingTheDatabaseTables));

        public void RebuildingServerData() => LogHub.Post(LogHub.PanelSource, LogLevel.Info, Loc.T(Str.PanelHostRebuildingTheServerDataFrom));

        public void StartingServers() => LogHub.Post(LogHub.PanelSource, LogLevel.Info, Loc.T(Str.PanelHostStartingTheServersOneBy));

        public void RollingBack() => LogHub.Post(LogHub.PanelSource, LogLevel.Warn, Loc.T(Str.PanelHostStoppingTheServersThatDid));

        public void Failed(ServerDefinition server) => Current ??= _host._services.FirstOrDefault(service => service.Server == server);

        public void Report(ServerStartReport value)
        {
            var services = _host._services;
            if (services.FirstOrDefault(service => service.Server == value.Server) is not { } service)
            {
                return;
            }

            Dispatcher.UIThread.Post(() => Show(service, value));
        }

        private void Show(ServiceModel service, ServerStartReport value)
        {
            switch (value.Stage)
            {
                case ServerStartStage.Starting:
                    service.Status = ServerStatus.Starting;
                    service.Detail = null;
                    LogHub.Write(service.Name, LogLevel.Info, Loc.F(Str.PanelHostStartingTheOnPort, value.Server.Title.ToLowerInvariant(), value.Port));
                    _host.ServiceChanged?.Invoke(service, ServiceTransition.Refreshed);
                    break;
                case ServerStartStage.Up:
                    service.Status = ServerStatus.Running;
                    LogHub.Write(service.Name, LogLevel.Info, Loc.F(Str.PanelHostIsUpPid, value.Server.Title, value.ProcessId));
                    _host.ServiceChanged?.Invoke(service, ServiceTransition.Started);
                    break;
                case ServerStartStage.AlreadyRunning:
                    LogHub.Write(service.Name, LogLevel.Info, Loc.F(Str.PanelHostIsAlreadyRunningPid, value.Server.Title, value.ProcessId));
                    break;
            }
        }
    }
}
