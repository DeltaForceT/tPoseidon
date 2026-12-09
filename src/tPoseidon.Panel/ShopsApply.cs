namespace tPoseidon.Panel;

public sealed class PanelShopsApply(PanelHost host) : IShopsApply
{
    private const string GameAssembly = "tPoseidon.Kr2014.GameServer";

    public IReadOnlyList<string> RunningGameServers() =>
        host.Servers
            .Where(service => service.Server?.Assembly == GameAssembly && service.Status == ServerStatus.Running)
            .Select(service => service.Name)
            .ToList();

    public IShopReloadWatch Watch(IReadOnlyList<string> servers) => new LogWatch(servers);

    public void Log(string line) => LogHub.Write(LogHub.PanelSource, LogLevel.Info, line);

    public void Warn(string title, string detail) => host.Notify(BannerKind.Warning, title, detail);

    private sealed class LogWatch : IShopReloadWatch
    {
        private readonly IReadOnlyList<string> _servers;
        private readonly DateTime _since = DateTime.Now;
        private readonly object _gate = new();
        private readonly HashSet<string> _applied = new(StringComparer.Ordinal);
        private readonly HashSet<string> _failed = new(StringComparer.Ordinal);
        private readonly TaskCompletionSource _done = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public LogWatch(IReadOnlyList<string> servers)
        {
            _servers = servers;
            LogHub.Added += OnAdded;
        }

        public async Task<ShopReloadOutcome> WaitAsync(TimeSpan timeout)
        {
            await Task.WhenAny(_done.Task, Task.Delay(timeout)).ConfigureAwait(true);

            lock (_gate)
            {
                return new ShopReloadOutcome(
                    _servers.Where(name => _applied.Contains(name) && !_failed.Contains(name)).ToList(),
                    _servers.Where(name => !_applied.Contains(name) && !_failed.Contains(name)).ToList(),
                    _servers.Where(_failed.Contains).ToList());
            }
        }

        public void Dispose() => LogHub.Added -= OnAdded;

        private void OnAdded(LogLine line)
        {
            if (line.Time < _since || !_servers.Contains(line.Server))
            {
                return;
            }

            lock (_gate)
            {
                if (line.Message.Contains(ShopsModel.FailedMarker, StringComparison.Ordinal))
                {
                    _failed.Add(line.Server);
                }
                else if (line.Message.Contains(ShopsModel.ReloadedMarker, StringComparison.Ordinal))
                {
                    _applied.Add(line.Server);
                }

                if (_servers.All(name => _applied.Contains(name) || _failed.Contains(name)))
                {
                    _done.TrySetResult();
                }
            }
        }
    }
}
