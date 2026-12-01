namespace tPoseidon.Core.Game.Skills.Effects;

public readonly record struct ScheduledEffectObject(ushort MapId, ushort HolderEntityId, ushort ObjectId, DateTimeOffset EndsAt);

public sealed class EffectObjectSchedule
{
    private readonly List<ScheduledEffectObject> _pending = [];

    public int Count
    {
        get
        {
            lock (_pending) return _pending.Count;
        }
    }

    public void Add(ushort mapId, ushort holderEntityId, ushort objectId, DateTimeOffset endsAt)
    {
        lock (_pending) _pending.Add(new ScheduledEffectObject(mapId, holderEntityId, objectId, endsAt));
    }

    public IReadOnlyList<ScheduledEffectObject> TakeDue(ushort mapId, DateTimeOffset now)
    {
        lock (_pending)
        {
            var due = _pending.Where(item => item.MapId == mapId && now >= item.EndsAt).ToList();
            if (due.Count > 0) _pending.RemoveAll(item => item.MapId == mapId && now >= item.EndsAt);
            return due;
        }
    }
}
