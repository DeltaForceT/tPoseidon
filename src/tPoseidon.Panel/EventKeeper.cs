using System.Text.Json;
using Avalonia.Threading;
using tPoseidon.Core.Common;
using tPoseidon.Core.Common.Launcher;
using tPoseidon.Hosting;
using tPoseidon.Hosting.Events;

namespace tPoseidon.Panel;

public sealed record KeeperOutcome(bool Changed, bool Published, string Problem)
{
    public static KeeperOutcome Nothing { get; } = new(false, false, string.Empty);
}

public sealed class EventKeeper
{
    private static readonly TimeSpan Tick = TimeSpan.FromMinutes(1);
    private static readonly SemaphoreSlim One = new(1, 1);

    private readonly PanelHost _host;
    private readonly DispatcherTimer _timer = new() { Interval = Tick };
    private string? _done;
    private string? _told;

    public EventKeeper(PanelHost host)
    {
        _host = host ?? throw new ArgumentNullException(nameof(host));
        _timer.Tick += async (_, _) => await WatchAsync().ConfigureAwait(true);
    }

    public string EventsFile => Path.Combine(_host.Paths.ServerData, ServerEvents.FileName);

    public void Begin() => _timer.Start();

    public void End() => _timer.Stop();

    public async Task WatchAsync()
    {
        var outcome = await RunAsync().ConfigureAwait(true);
        if (outcome.Problem.Length > 0)
        {
            if (outcome.Problem == _told) return;
            _told = outcome.Problem;
            LogHub.Write(LogHub.PanelSource, LogLevel.Error, outcome.Problem);
            _host.Notify(BannerKind.Error, Loc.T(Str.EventsNotDressed), outcome.Problem);
        }
        else if (outcome.Changed)
        {
            _told = null;
            _host.Notify(BannerKind.Success, Loc.T(Str.EventsDressed), Describe(outcome));
        }
    }

    public static string Describe(KeeperOutcome outcome)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        return Loc.T(outcome.Published ? Str.EventsSent : Str.EventsSendYourself);
    }

    public async Task<KeeperOutcome> RunAsync()
    {
        if (_host.Settings is not { } settings) return KeeperOutcome.Nothing;
        await One.WaitAsync().ConfigureAwait(false);
        try
        {
            using var packs = new ContentPacksBackend(_host.Paths, () => _host.Settings);
            var folder = packs.OpenFolder();
            var events = ServerEvents.Load(EventsFile);
            var now = DateTime.Now;
            var key = EventDressing.Key(events, now, folder);
            if (key == _done) return KeeperOutcome.Nothing;
            var maps = string.IsNullOrWhiteSpace(settings.ClientFolder) ? null : ClientFolder.MapFolder(settings.ClientFolder);
            var changed = await Task.Run(() => EventDressing.Apply(events, now, folder, maps, Loc.T(Str.EventsPackName))).ConfigureAwait(false);
            _done = EventDressing.Key(events, now, folder);
            if (!changed) return KeeperOutcome.Nothing;
            if (_host.AnyServerRunning()) await packs.ReloadAsync(CancellationToken.None).ConfigureAwait(false);
            var send = packs.PublishTarget() && File.Exists(Path.Combine(_host.Paths.Updates, ManifestBuilder.ManifestFile));
            if (send) await packs.PublishAsync().ConfigureAwait(false);
            return new KeeperOutcome(true, send, string.Empty);
        }
        catch (Exception ex) when (ex is HostingException or IOException or UnauthorizedAccessException or JsonException or InvalidDataException or InvalidOperationException)
        {
            return new KeeperOutcome(false, false, ex.Message);
        }
        finally
        {
            One.Release();
        }
    }
}
