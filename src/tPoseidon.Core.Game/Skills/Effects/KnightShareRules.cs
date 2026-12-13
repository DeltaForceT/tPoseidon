namespace tPoseidon.Core.Game.Skills.Effects;

public sealed record KnightDelivery(KnightShare Share, ushort AttackerId);

public static class KnightShareRules
{
    public const int DelayedMs = 200;
    public const int ImmediateKindA = 1;
    public const int ImmediateKindB = 3;

    public static bool IsImmediate(int type) => type is ImmediateKindA or ImmediateKindB;

    public static KnightDelivery? Receive(KnightShare share, ushort attackerId)
    {
        ArgumentNullException.ThrowIfNull(share);
        var effect = share.Effect;
        effect.StoredShare = share;
        effect.StoredShareAttacker = attackerId;
        if (IsImmediate(share.Type)) return new KnightDelivery(share, attackerId);
        effect.ShareArmed = true;
        return null;
    }

    public static KnightDelivery? Tick(SkillEffect effect, int elapsedMs, bool knightPresent, bool attackerPresent)
    {
        ArgumentNullException.ThrowIfNull(effect);
        if (!effect.ShareArmed || !knightPresent || !attackerPresent || effect.StoredShare is not { } stored) return null;
        effect.ShareWaitMs += elapsedMs;
        if (effect.ShareWaitMs <= DelayedMs) return null;
        effect.ShareWaitMs = 0;
        effect.ShareArmed = false;
        return new KnightDelivery(stored, effect.StoredShareAttacker);
    }
}
