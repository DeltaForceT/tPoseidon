using tPoseidon.Core.Game.Skills.Effects;

namespace tPoseidon.Core.Game.Monsters;

public static class ShadowSight
{
    public static bool Sees(SkillEffectBook viewerBook, SkillEffectBook? masterBook)
    {
        ArgumentNullException.ThrowIfNull(viewerBook);
        return (masterBook ?? viewerBook).Snapshot().Any(held => held.IsApplied && held.Kind.ActionId == SkillEffectKinds.ThirdEye);
    }
}
