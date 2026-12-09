using tPoseidon.Core.Game.Posture;

namespace tPoseidon.Core.Game.Trade;

public readonly record struct TradeParticipant(
    PostureState Posture,
    bool Dead,
    bool Trading,
    bool InCardBattle,
    bool KeepsShop,
    bool VisitsShop,
    bool DialogOpen,
    bool Drilling,
    bool OtherBusy);

public static class TradeInviteRules
{
    public static bool TargetFree(TradeParticipant target) =>
        target.Posture == PostureState.Standing
        && !target.Dead
        && !target.Trading
        && !target.InCardBattle
        && !target.KeepsShop
        && !target.VisitsShop
        && !target.DialogOpen
        && !target.Drilling
        && !target.OtherBusy;

    public static bool InviterRefused(bool dead) => dead;
}
