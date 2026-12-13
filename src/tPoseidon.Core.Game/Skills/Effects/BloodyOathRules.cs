namespace tPoseidon.Core.Game.Skills.Effects;

public enum BloodyOathOutcome
{
    None,
    Paid,
    Exhausted,
}

public static class BloodyOathRules
{
    public const int DarkSkillElement = 8;
    public const uint ExhaustedNotice = uint.MaxValue;

    public static float HpRatio(SkillEffect effect)
    {
        ArgumentNullException.ThrowIfNull(effect);
        return effect.Action?.Value(SkillEffectKinds.HpRatioColumn) ?? 0f;
    }

    public static int CostOf(SkillEffect effect) => (short)(int)(float)(effect.StoredCost * (double)HpRatio(effect));

    public static void DarkSkillExecuted(SkillEffect effect, int skillElement, int manaCost, long hp)
    {
        ArgumentNullException.ThrowIfNull(effect);
        if (!effect.IsApplied || effect.BonusOff || skillElement != DarkSkillElement || effect.StoredCost != 0) return;
        effect.StoredCost = (short)manaCost;
        if (hp <= (int)(float)(HpRatio(effect) * (double)effect.StoredCost)) effect.BonusOff = true;
    }

    public static (BloodyOathOutcome Outcome, int Loss) DarkHit(SkillEffect effect, long hp)
    {
        ArgumentNullException.ThrowIfNull(effect);
        if (!effect.IsApplied) return (BloodyOathOutcome.None, 0);
        var loss = CostOf(effect);
        effect.StoredCost = 0;
        if (hp <= loss)
        {
            effect.BonusOff = true;
            effect.EndNow();
            return (BloodyOathOutcome.Exhausted, loss);
        }
        return (BloodyOathOutcome.Paid, loss);
    }
}
