using tPoseidon.Core.Game.Monsters;
using tPoseidon.Core.LibConfig;

namespace tPoseidon.Core.Game.Party;

public enum PartyFollowRefusal : byte
{
    DestIsTooFar = 0,
    NotAvailable = 1,
    IsNotVisible = 2,
    IsNotMyParty = 3,
    IsPortalLimit = 4,
    PortalClosed = 5,
    PortalNotAllowed = 7,
}

public enum PartyFollowStep
{
    Stop,
    Keep,
    Move,
}

public enum PartyFollowStart
{
    Ignored,
    Refused,
    Started,
}

public static class PartyFollowRules
{
    public const int StopDistance = 96;
    public const int PeriodMilliseconds = 500;

    public static readonly TimeSpan Period = TimeSpan.FromMilliseconds(PeriodMilliseconds);

    public static PartyFollowStart Start(bool followerDead, bool targetOnMap, bool sameParty)
    {
        if (followerDead) return PartyFollowStart.Ignored;
        return targetOnMap && sameParty ? PartyFollowStart.Started : PartyFollowStart.Refused;
    }

    public static PartyFollowStep Decide(bool followerAlive, bool targetPresent, bool sameParty, bool targetInSight, double distanceSquared)
    {
        if (!followerAlive || !targetPresent || !sameParty || !targetInSight) return PartyFollowStep.Stop;
        return distanceSquared > (double)StopDistance * StopDistance ? PartyFollowStep.Move : PartyFollowStep.Keep;
    }

    public static RouteLeg? NextLeg(ZoneGeometry geometry, int fromX, int fromY, int toX, int toY)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        if (WanderRoute.FindWaypoints(geometry, fromX, fromY, toX, toY) is not { } route) return null;
        var legs = WanderRoute.Legs(geometry, fromX, fromY, route);
        return legs.Count == 0 ? null : legs[0];
    }

    public static RouteLeg? NextLeg(PathInfo mover, int fromX, int fromY, int toX, int toY)
    {
        ArgumentNullException.ThrowIfNull(mover);
        if (WanderRoute.FindWaypoints(mover, fromX, fromY, toX, toY) is not { } route) return null;
        var legs = WanderRoute.Legs(mover, fromX, fromY, route);
        return legs.Count == 0 ? null : legs[0];
    }

    public static DateTimeOffset NextStepAt(DateTimeOffset now, DateTimeOffset walkArrivesAt) =>
        walkArrivesAt > now && walkArrivesAt < now + Period ? walkArrivesAt : now + Period;
}
