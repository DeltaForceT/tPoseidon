using tPoseidon.Core.Game.Quests;
using tPoseidon.Core.Game.Warp;
using tPoseidon.Core.LibConfig;

namespace tPoseidon.Kr2014.GameServer;

public sealed class ZoneArrivalPoint
{
    public const byte PortalChangeType = 2;

    private readonly Func<IPortalLookup?> _portals;
    private readonly Func<ushort, ZoneGeometry?> _geometry;
    private readonly Random _rng;

    public ZoneArrivalPoint(Func<IPortalLookup?> portals, Func<ushort, ZoneGeometry?> geometry, Random rng)
    {
        _portals = portals ?? throw new ArgumentNullException(nameof(portals));
        _geometry = geometry ?? throw new ArgumentNullException(nameof(geometry));
        _rng = rng ?? throw new ArgumentNullException(nameof(rng));
    }

    public (ushort X, ushort Y) Resolve(byte changeType, ushort fromZone, ushort toZone, short requestedX, short requestedY)
    {
        var hasStart = requestedX >= 1 && requestedY >= 1;
        if (changeType == PortalChangeType) return PortalArrival(fromZone, toZone);
        if (hasStart) return ((ushort)requestedX, (ushort)requestedY);
        lock (_rng)
        {
            return changeType switch
            {
                TeleportArrival.ChangeZoneType => TeleportArrival.Pick(_geometry(toZone), _rng),
                NpcMoveRules.ChangeZoneType or RestartArrival.ChangeZoneType => RestartArrival.Pick(_geometry(toZone), _rng),
                _ => PortalArrival(fromZone, toZone),
            };
        }
    }

    private (ushort X, ushort Y) PortalArrival(ushort fromZone, ushort toZone) =>
        _portals() is { } portals
            ? portals.FindArrival(fromZone, toZone)
            : (PortalArrivalRule.FallbackX, PortalArrivalRule.FallbackY);
}
