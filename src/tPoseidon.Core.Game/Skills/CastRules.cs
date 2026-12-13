namespace tPoseidon.Core.Game.Skills;

public sealed record CastRules(
    bool ChecksCooldown,
    bool ChecksHiding,
    bool ChecksUseStyle,
    bool InterruptsAttack,
    bool WalksIntoRange,
    bool HasCastDelay,
    bool BreaksHiding,
    bool AcknowledgesCompletion,
    bool PaysCost,
    bool StartsCooldown,
    bool FeedsGauge,
    bool SendsUseNotice)
{
    public static readonly CastRules Normal = new(true, true, true, true, true, true, true, true, true, true, true, false);

    public static readonly CastRules EquipGrant = new(false, false, false, false, false, false, false, false, false, false, false, true);
}
