using tPoseidon.Core.Common;
using tPoseidon.Core.LibConfig;

namespace tPoseidon.Core.Game.Skills;

public sealed record PolarBearOutcome(IReadOnlyList<SkillHit> Hits, IReadOnlyList<SkillHit>? Sent = null, int? EventCount = null)
{
    public IReadOnlyList<SkillHit> SentHits => Sent ?? Hits;

    public long Sum => Hits.Where(Counts).Sum(hit => hit.Damage);

    public int Landed => Hits.Count(Counts);

    public int ResultCount => EventCount ?? Landed;

    public ushort? GuardLeft => EventCount is null ? Effects.MultiHitEvents.GuardLeftOf(Hits) : null;

    private static bool Counts(SkillHit hit) => hit.Damage > 0 && hit.Kind != SkillDamage.KindMiss;
}

public static class PolarBearHits
{
    public const int DoubleHammer = 1523;
    public const int OverSwing = 1535;

    public const int DoubleHammerHits = 2;
    public const int OverSwingHits = 3;

    public const string RatioColumn = "Ratio";
    public const string ApplyRatioColumn = "ApplyRatio";
    public const string DaRatioColumn = "AdRatio";

    public static int CountOf(int actionId) => actionId switch
    {
        DoubleHammer => DoubleHammerHits,
        OverSwing => OverSwingHits,
        _ => 0,
    };

    public static long PowerOf(int actionId, SkillTableRow action, SkillAttacker attacker, int hitIndex)
    {
        ArgumentNullException.ThrowIfNull(action);
        var attack = attacker.Ap * (double)(action.Value(RatioColumn) ?? 0f);
        var dig = actionId == OverSwing ? attacker.Da * (double)(action.Value(DaRatioColumn) ?? 0f) * hitIndex : 0.0;
        return WireLimits.Saturate(Math.Truncate(attack + dig));
    }

    public static PolarBearOutcome Resolve(int actionId, SkillTableRow action, SkillAttacker attacker, SkillTarget target, Random rng)
    {
        ArgumentNullException.ThrowIfNull(action);
        ArgumentNullException.ThrowIfNull(rng);
        var coefficient = action.Value(ApplyRatioColumn) ?? 0f;
        var hits = new List<SkillHit>(CountOf(actionId));
        for (var hitIndex = 0; hitIndex < CountOf(actionId); hitIndex++)
        {
            hits.Add(action.Formula is { Kind: FormulaKind.Damage } formula
                ? SkillFormulaEngine.Hit(formula, attacker, target, action, SkillActions.NoElement, rng, hitIndex)
                : SkillDamage.Physical(attacker, PowerOf(actionId, action, attacker, hitIndex), target, coefficient, SkillActions.NoElement, rng));
        }
        return new PolarBearOutcome(hits);
    }
}
