namespace tPoseidon.Core.Game.Skills;

public sealed class SkillCooldowns
{
    public const float StartedEarlierBy = 0.5f;
    public const float DefaultSpeed = 1f;

    private readonly Dictionary<int, (int Elapsed, int Total)> _running = new();

    public bool IsRunning(int skillId) => _running.ContainsKey(skillId);

    public void Start(int skillId, float coolTimeSeconds, float alreadyElapsedSeconds = 0f) => Begin(skillId, coolTimeSeconds - StartedEarlierBy - alreadyElapsedSeconds);

    public void Begin(int skillId, float seconds)
    {
        if (seconds <= 0f || _running.ContainsKey(skillId)) return;
        _running[skillId] = (0, (int)((double)seconds * 1000.0));
    }

    public void Stop(int skillId) => _running.Remove(skillId);

    public IReadOnlyList<(int SkillId, int Elapsed, int Total)> Snapshot() =>
        _running.Select(entry => (entry.Key, entry.Value.Elapsed, entry.Value.Total)).ToArray();

    public void Restore(IEnumerable<(int SkillId, int Elapsed, int Total)> running)
    {
        ArgumentNullException.ThrowIfNull(running);
        foreach (var (skillId, elapsed, total) in running)
        {
            if (total <= 0 || elapsed >= total || _running.ContainsKey(skillId)) continue;
            _running[skillId] = (Math.Max(0, elapsed), total);
        }
    }

    public void Tick(int elapsedMs, float speed = DefaultSpeed)
    {
        if (_running.Count == 0) return;
        List<int>? over = null;
        foreach (var (skillId, (elapsed, total)) in _running)
        {
            if (elapsed < total) continue;
            (over ??= new List<int>()).Add(skillId);
        }
        foreach (var skillId in _running.Keys.ToArray())
        {
            var (elapsed, total) = _running[skillId];
            if (elapsed < total) _running[skillId] = (elapsed + (int)(elapsedMs * (double)speed), total);
        }
        if (over is null) return;
        foreach (var skillId in over) _running.Remove(skillId);
    }
}
