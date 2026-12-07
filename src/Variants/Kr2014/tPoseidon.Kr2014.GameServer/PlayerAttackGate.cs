using tPoseidon.Core.Data;
using tPoseidon.Core.Game.Skills;

internal readonly record struct PlayerAttackGate(bool DropsTarget, bool HoldsMovement, bool SkipsSwing)
{
    public static PlayerAttackGate Of(int condition, bool puzzleHeld, bool ownerAttackBlocked)
    {
        var movementHeld = MonsterSkills.BlocksMovement(condition);
        return new PlayerAttackGate(puzzleHeld || (ownerAttackBlocked && movementHeld), movementHeld, MonsterSkills.BlocksNormalAttack(condition));
    }

    public static bool WalkStartRefused(int condition, bool puzzleHeld) =>
        puzzleHeld || MonsterSkills.BlocksMovement(condition);

    public static bool BeginRefused(int condition, bool puzzleHeld, bool ownerAttackBlocked) =>
        ownerAttackBlocked || WalkStartRefused(condition, puzzleHeld);

    public static PlayerAttackGate Resolve(InGameSessionState attacker, MonsterEntity? target, int condition, bool puzzleHeld, bool ownerAttackBlocked)
    {
        var gate = Of(condition, puzzleHeld, ownerAttackBlocked);
        if (!gate.DropsTarget) return gate;
        target?.RemoveAttacker(attacker.PlayerEntityId);
        attacker.CurrentTargetEntityId = 0;
        attacker.SwingNotBefore = attacker.NextSwingAt;
        attacker.NextSwingAt = default;
        attacker.AttackStopPending = false;
        return gate;
    }
}
