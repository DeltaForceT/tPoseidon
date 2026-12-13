namespace tPoseidon.Core.Game.Skills;

public sealed class CooldownHandoff
{
    private readonly object _gate = new();
    private readonly Dictionary<ulong, (DateTimeOffset At, IReadOnlyList<(int SkillId, int Elapsed, int Total)> Running)> _held = new();

    public void Store(ulong characterId, IReadOnlyList<(int SkillId, int Elapsed, int Total)> running, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(running);
        lock (_gate)
        {
            if (running.Count == 0) _held.Remove(characterId);
            else _held[characterId] = (now, running);
        }
    }

    public IReadOnlyList<(int SkillId, int Elapsed, int Total)> Take(ulong characterId, DateTimeOffset now, TimeSpan timeToLive)
    {
        (DateTimeOffset At, IReadOnlyList<(int SkillId, int Elapsed, int Total)> Running) held;
        lock (_gate)
        {
            if (!_held.Remove(characterId, out held)) return Array.Empty<(int, int, int)>();
        }
        return now - held.At > timeToLive ? Array.Empty<(int, int, int)>() : held.Running;
    }
}
