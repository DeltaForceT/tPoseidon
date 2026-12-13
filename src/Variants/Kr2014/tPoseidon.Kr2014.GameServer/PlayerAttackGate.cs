using tPoseidon.Core.Data;
using tPoseidon.Core.Game.Skills;

internal enum WalkClickAnswer
{
    Proceed,
    Ignore,
    StopFrame,
}

internal readonly record struct PlayerAttackGate(bool DropsTarget, bool HoldsMovement, bool SkipsSwing)
{
    public static PlayerAttackGate Of(int condition, bool puzzleHeld, bool ownerAttackBlocked)
    {
        var movementHeld = MonsterSkills.BlocksMovement(condition);
        var drops = puzzleHeld || (ownerAttackBlocked && movementHeld);
        return new PlayerAttackGate(drops, movementHeld, (ownerAttackBlocked && !drops) || MonsterSkills.BlocksNormalAttack(condition));
    }

    public static bool ShotHeld(int condition, bool puzzleHeld, bool ownerAttackBlocked)
    {
        var gate = Of(condition, puzzleHeld, ownerAttackBlocked);
        return gate.DropsTarget || gate.SkipsSwing;
    }

    public static bool WalkStartRefused(int condition, bool puzzleHeld) =>
        puzzleHeld || MonsterSkills.BlocksMovement(condition);

    public static WalkClickAnswer AnswerWalkClick(int condition, bool puzzleHeld)
    {
        if (MonsterSkills.BlocksClickWalk(condition)) return WalkClickAnswer.Ignore;
        return WalkStartRefused(condition, puzzleHeld) ? WalkClickAnswer.StopFrame : WalkClickAnswer.Proceed;
    }

    public static bool BeginRefused(int condition, bool puzzleHeld, bool ownerAttackBlocked) =>
        ownerAttackBlocked || MonsterSkills.BlocksMeleeStart(condition) || WalkStartRefused(condition, puzzleHeld);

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
