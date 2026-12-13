using tPoseidon.Core.Game.PvP;

namespace tPoseidon.Core.InterServer;

public static class PvpMatchReports
{
    public const uint MatchType = 0;

    public static PvpParticipantRecord Participant(PvpDuelSeatOutcome seat)
    {
        ArgumentNullException.ThrowIfNull(seat);
        return new PvpParticipantRecord(
            seat.TimedOut, seat.Won, seat.CharacterId, seat.ZoneId, seat.Winner, seat.ElapsedMs,
            seat.Record, seat.LadderGain, seat.Exp, seat.ResultCode);
    }

    public static PvpMatchRecord Match(DateTimeOffset begin, DateTimeOffset end) =>
        new(PvpSystemTime.FromLocal(begin), PvpSystemTime.FromLocal(end), MatchType, PvpDuel.TimeoutMinutes);
}
