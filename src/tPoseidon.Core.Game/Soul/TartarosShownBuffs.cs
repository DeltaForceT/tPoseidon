namespace tPoseidon.Core.Game.Soul;

public sealed class TartarosShownBuffs
{
    private readonly object _gate = new();
    private readonly List<(int SkillId, int Level, ushort ObjectId)> _shown = new();

    public IReadOnlyList<(int SkillId, int Level, ushort ObjectId)> Snapshot()
    {
        lock (_gate) return _shown.ToList();
    }

    public bool Matches(IReadOnlyList<(int SkillId, int Level)> wanted)
    {
        ArgumentNullException.ThrowIfNull(wanted);
        lock (_gate) return _shown.Select(held => (held.SkillId, held.Level)).SequenceEqual(wanted);
    }

    public void Replace(IEnumerable<(int SkillId, int Level, ushort ObjectId)> started)
    {
        ArgumentNullException.ThrowIfNull(started);
        lock (_gate)
        {
            _shown.Clear();
            _shown.AddRange(started);
        }
    }

    public IReadOnlyList<(int SkillId, int Level, ushort ObjectId)> ForgetAll()
    {
        lock (_gate)
        {
            var forgotten = _shown.ToList();
            _shown.Clear();
            return forgotten;
        }
    }
}
