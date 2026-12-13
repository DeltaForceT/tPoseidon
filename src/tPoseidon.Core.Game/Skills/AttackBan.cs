namespace tPoseidon.Core.Game.Skills;

public sealed class AttackBan
{
    private int _leftMs;

    public bool Active => _leftMs > 0;

    public void Start() => _leftMs = SkillChecks.AttackBanMs;

    public void Tick(int elapsedMs, bool held)
    {
        if (held || _leftMs <= 0) return;
        _leftMs = Math.Max(0, _leftMs - elapsedMs);
    }
}
