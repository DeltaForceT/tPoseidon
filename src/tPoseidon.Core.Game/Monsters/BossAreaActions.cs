namespace tPoseidon.Core.Game.Monsters;

public enum BossAreaStepKind
{
    Hold,
    Teleport,
    Notify,
}

public readonly record struct BossAreaStep(BossAreaStepKind Kind, ushort Zone, uint Id, ushort MoveToZone, ushort MoveToDest, bool Flag);

public sealed class BossAreaActions
{
    public const int ProhibitTeleportDelayMs = 3000;
    public const int ProhibitFinishDelayMs = 500;
    public const int NoticeDelayMs = 1000;
    public const int HoldMs = ProhibitTeleportDelayMs + ProhibitFinishDelayMs;

    private readonly List<(long DueMs, long Order, BossAreaStep Step)> _pending = new();
    private readonly object _gate = new();
    private long _order;

    public int Pending
    {
        get
        {
            lock (_gate) return _pending.Count;
        }
    }

    public void StartProhibit(ushort zone, uint id, ushort moveToZone, ushort moveToDest, long nowMs)
    {
        lock (_gate)
        {
            _pending.Add((nowMs, _order++, new BossAreaStep(BossAreaStepKind.Hold, zone, id, moveToZone, moveToDest, false)));
            _pending.Add((nowMs + ProhibitTeleportDelayMs, _order++, new BossAreaStep(BossAreaStepKind.Teleport, zone, id, moveToZone, moveToDest, false)));
        }
    }

    public void StartNotice(ushort zone, uint id, bool flag, long nowMs)
    {
        lock (_gate)
        {
            _pending.Add((nowMs + NoticeDelayMs, _order++, new BossAreaStep(BossAreaStepKind.Notify, zone, id, 0, 0, flag)));
        }
    }

    public IReadOnlyList<BossAreaStep> Tick(long nowMs)
    {
        lock (_gate)
        {
            var due = _pending.Where(entry => entry.DueMs <= nowMs).OrderBy(entry => entry.DueMs).ThenBy(entry => entry.Order).ToArray();
            if (due.Length == 0) return Array.Empty<BossAreaStep>();
            _pending.RemoveAll(entry => entry.DueMs <= nowMs);
            return due.Select(entry => entry.Step).ToArray();
        }
    }
}
