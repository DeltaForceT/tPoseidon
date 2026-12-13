namespace tPoseidon.Core.Game.Skills.Effects;

public static class OwnerMotion
{
    public static bool IsMoving(DateTimeOffset now, params DateTimeOffset?[] walkArrivals)
    {
        foreach (var arrival in walkArrivals)
        {
            if (arrival is { } at && at != default && now < at) return true;
        }
        return false;
    }

    public static bool IsCarried(IEnumerable<SkillEffect> effects)
    {
        ArgumentNullException.ThrowIfNull(effects);
        return effects.Any(effect => effect.IsApplied && effect.Kind.Periodic is SkillPeriodicHit.DashArrival or SkillPeriodicHit.FlashArrival);
    }
}
