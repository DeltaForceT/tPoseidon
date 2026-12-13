namespace tPoseidon.Core.Game.Skills.Effects;

public enum BerserkStep
{
    Nothing,
    Attack,
    Reissue,
    End,
}

public readonly record struct BerserkDecision(BerserkStep Step, ushort TargetEntityId);

public static class BerserkRules
{
    public const int IdleEndsMs = 3000;
    public const int ReissueEveryMs = 1000;

    public static ushort Pick(bool pvpMode, Func<IEnumerable<ushort>> rivals, Func<IEnumerable<ushort>> monsters)
    {
        ArgumentNullException.ThrowIfNull(rivals);
        ArgumentNullException.ThrowIfNull(monsters);
        if (pvpMode && rivals().FirstOrDefault() is var rival and not 0) return rival;
        return monsters().FirstOrDefault();
    }

    public static BerserkDecision Scan(
        SkillEffect effect, int scanMs, ushort currentTargetEntityId, bool targetWithinRadius, bool ownerMoving, Func<ushort> pick)
    {
        ArgumentNullException.ThrowIfNull(effect);
        ArgumentNullException.ThrowIfNull(pick);
        effect.ReissueMs += scanMs;
        if (currentTargetEntityId != 0)
        {
            if (effect.ReissueMs < ReissueEveryMs) return new BerserkDecision(BerserkStep.Nothing, 0);
            effect.ReissueMs = 0;
            return targetWithinRadius
                ? new BerserkDecision(BerserkStep.Reissue, currentTargetEntityId)
                : new BerserkDecision(BerserkStep.Nothing, 0);
        }
        if (pick() is var picked and not 0) return new BerserkDecision(BerserkStep.Attack, picked);
        if (ownerMoving)
        {
            effect.IdleMs = 0;
            return new BerserkDecision(BerserkStep.Nothing, 0);
        }
        effect.IdleMs += scanMs;
        return effect.IdleMs >= IdleEndsMs
            ? new BerserkDecision(BerserkStep.End, 0)
            : new BerserkDecision(BerserkStep.Nothing, 0);
    }
}
