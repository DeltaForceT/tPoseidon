using tPoseidon.Core.Common;
using tPoseidon.Hosting.Database;

namespace tPoseidon.Hosting.Servers;

public interface IStartupObserver : IProgress<ServerStartReport>
{
    void CheckingDatabase(string database);

    void UpdatingTables();

    void RebuildingServerData();

    void StartingServers();

    void RollingBack();

    void Failed(ServerDefinition server);
}

public static class ServerStartup
{
    public static readonly TimeSpan DatabaseReadyTimeout = TimeSpan.FromSeconds(15);

    public static string CurrentVersion { get; } = BuildIdentity.Current.Version;

    public static bool NeedsBackupBeforeStart(HostSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return !string.IsNullOrEmpty(settings.LastStartedVersion)
            && !string.Equals(settings.LastStartedVersion, CurrentVersion, StringComparison.Ordinal);
    }

    public static async Task PrepareDatabaseAsync(InstallPaths paths, HostSettings settings, IStartupObserver observer, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(observer);
        ClientFolder.EnsureUsable(settings);
        observer.CheckingDatabase(settings.Database.Describe());
        await DatabaseAdmin.WaitUntilReadyAsync(settings.Database.Connection, DatabaseReadyTimeout, ct).ConfigureAwait(false);
        observer.UpdatingTables();
        await DatabaseAdmin.ApplyMigrationsAsync(paths, settings.Database, null, ct).ConfigureAwait(false);
    }

    public static async Task StartAllAsync(InstallPaths paths, HostSettings settings, IStartupObserver observer, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(observer);
        await PrepareDatabaseAsync(paths, settings, observer, ct).ConfigureAwait(false);
        ServerClientData.Ensure(paths, settings);

        if (!ServerDataStep.IsCurrent(paths, settings))
        {
            observer.RebuildingServerData();
            await Task.Run(() => ServerDataStep.Run(paths, settings), ct).ConfigureAwait(false);
        }

        observer.StartingServers();
        var supervisor = new ServerSupervisor(paths, settings);
        var started = new List<ServerDefinition>();
        try
        {
            var enabled = ServerCatalog.Enabled(settings).ToList();
            foreach (var server in enabled.Where(server => !server.StartsWithOthers))
            {
                started.Add(server);
                await StartOneAsync(supervisor, server, observer, ct).ConfigureAwait(false);
            }

            var together = enabled.Where(server => server.StartsWithOthers).ToList();
            started.AddRange(together);
            await StartTogetherAsync(together, (server, token) => StartOneAsync(supervisor, server, observer, token), ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is HostingException or OperationCanceledException)
        {
            observer.RollingBack();
            foreach (var server in Enumerable.Reverse(started))
            {
                supervisor.Stop(server);
            }

            throw;
        }

        settings.LastStartedVersion = CurrentVersion;
        settings.Save(paths);
    }

    public static async Task StartTogetherAsync(
        IReadOnlyList<ServerDefinition> servers, Func<ServerDefinition, CancellationToken, Task> start, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(servers);
        ArgumentNullException.ThrowIfNull(start);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        HostingException? failure = null;
        async Task Guarded(ServerDefinition server)
        {
            try
            {
                await start(server, stop.Token).ConfigureAwait(false);
            }
            catch (HostingException ex)
            {
                Interlocked.CompareExchange(ref failure, ex, null);
                await stop.CancelAsync().ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (Volatile.Read(ref failure) is not null)
            {
            }
        }

        await Task.WhenAll(servers.Select(Guarded)).ConfigureAwait(false);
        if (failure is not null)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(failure);
        }
    }

    private static async Task StartOneAsync(ServerSupervisor supervisor, ServerDefinition server, IStartupObserver observer, CancellationToken ct)
    {
        try
        {
            await supervisor.StartAsync(server, observer, ct).ConfigureAwait(false);
        }
        catch (HostingException)
        {
            observer.Failed(server);
            throw;
        }
    }

    public static IReadOnlyList<ServerDefinition> StopAll(InstallPaths paths, HostSettings settings)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(settings);
        var supervisor = new ServerSupervisor(paths, settings);
        var stopped = new List<ServerDefinition>();
        foreach (var server in ServerCatalog.All.Reverse())
        {
            if (supervisor.Stop(server))
            {
                stopped.Add(server);
            }
        }

        return stopped;
    }
}
