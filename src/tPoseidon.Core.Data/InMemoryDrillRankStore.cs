namespace tPoseidon.Core.Data;

public sealed record DrillRankReport(ulong CharacterId, int DepthSum, int Finds, DateTimeOffset At);

public sealed class InMemoryDrillRankStore : IDrillRankStore
{
    private readonly object _gate = new();
    private readonly List<DrillRankReport> _reports = new();

    public IReadOnlyList<DrillRankReport> Reports
    {
        get { lock (_gate) return _reports.ToArray(); }
    }

    public void Report(ulong characterId, int depthSum, int finds, DateTimeOffset at)
    {
        lock (_gate) _reports.Add(new DrillRankReport(characterId, depthSum, finds, at));
    }
}
