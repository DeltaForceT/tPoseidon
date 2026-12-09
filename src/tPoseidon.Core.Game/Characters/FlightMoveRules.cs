using tPoseidon.Core.Game.Combat;

namespace tPoseidon.Core.Game.Characters;

public static class FlightMoveRules
{
    public const byte FlightMoveType = 4;

    public static bool IsForged(byte moveType, bool flying) => moveType == FlightMoveType && !flying;
}
