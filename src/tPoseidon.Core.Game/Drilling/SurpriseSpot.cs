using tPoseidon.Core.LibConfig;

namespace tPoseidon.Core.Game.Drilling;

public sealed class SurpriseSpot
{
    public SurpriseSpot(int itemId, ushort zone, short x, short y, DateTimeOffset endsAt, bool treasure = false)
    {
        IsTreasure = treasure;
        ItemId = itemId;
        Zone = zone;
        X = x;
        Y = y;
        EndsAt = endsAt;
    }

    public int ItemId { get; }
    public ushort Zone { get; }
    public short X { get; }
    public short Y { get; }
    public DateTimeOffset EndsAt { get; }
    public bool CreviceFound { get; set; }
    public bool IsTreasure { get; }

    public SurpriseSpot MovedTo(short x, short y) => new(ItemId, Zone, x, y, EndsAt, IsTreasure);

    public SurpriseSpot Closed() => CreviceFound ? MovedTo(X, Y) : this;
}

public static class SurpriseSpotRules
{
    public const ushort PositionRequest = 0x040B;
    public const ushort PositionRequestKey = 0x1392;
    public const int PositionCell = 16;

    public const int PickAttempts = 4;
    public const int TeleportMapEffect = 44;
    public const int TreasureMapEffect = 43;
    public const byte Created = 1;
    public const byte Failed = 3;
    public const int SpotReachCells = 2;
    public const ushort LifeOverWord = 0;

    public static byte[] LifeOverPayload() => BitConverter.GetBytes(LifeOverWord);
    public const byte CreviceOpened = 1;
    public const byte CreviceClosedAsDeclined = 1;
    public const byte CreviceUsed = 0;
    public static readonly TimeSpan TeleportProtection = TimeSpan.FromMilliseconds(2000);
    public static readonly TimeSpan TeleportDelay = TimeSpan.FromMilliseconds(2000);

    public static bool IsOnSpot(SurpriseSpot spot, ushort mapId, int x, int y)
    {
        ArgumentNullException.ThrowIfNull(spot);
        return spot.Zone == mapId
            && Math.Abs(ZoneGeometry.CellOf(x) - ZoneGeometry.CellOf(spot.X)) <= SpotReachCells
            && Math.Abs(ZoneGeometry.CellOf(y) - ZoneGeometry.CellOf(spot.Y)) <= SpotReachCells;
    }

    public static bool HasExpired(SurpriseSpot spot, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(spot);
        return now >= spot.EndsAt;
    }

    public static IReadOnlyList<ZonePoint> MonsterPoints(ZoneGeometry geometry)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        return geometry.PointsOfType(ZoneGeometry.PointTypeSpawn);
    }

    public static ZonePoint? PickPoint(IReadOnlyList<ZonePoint> monsterPoints, Func<ZonePoint, bool> diggable, Func<int, int> next)
    {
        ArgumentNullException.ThrowIfNull(monsterPoints);
        ArgumentNullException.ThrowIfNull(diggable);
        ArgumentNullException.ThrowIfNull(next);
        if (monsterPoints.Count == 0) return null;
        for (var attempt = 0; attempt < PickAttempts; attempt++)
        {
            var candidate = monsterPoints[next(monsterPoints.Count)];
            if (diggable(candidate)) return candidate;
        }
        return null;
    }

    public static SurpriseSpot OnEnteringMap(SurpriseSpot spot, ushort mapId, Func<ZonePoint?> pickPoint)
    {
        ArgumentNullException.ThrowIfNull(spot);
        ArgumentNullException.ThrowIfNull(pickPoint);
        if (spot.Zone != mapId || pickPoint() is not { } point) return spot.Closed();
        return spot.MovedTo((short)point.X, (short)point.Y);
    }

    public static TreasureTeleportDestination? PickDestination(TreasureTeleportEntry row, Func<double> roll)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(roll);
        var total = row.Destinations.Sum(destination => (double)destination.Ratio);
        if (total <= 0) return null;
        var pick = roll() * total;
        var cumulative = 0.0;
        foreach (var destination in row.Destinations)
        {
            cumulative += destination.Ratio;
            if (pick < cumulative) return destination;
        }
        return row.Destinations[^1];
    }

    public static byte[] PositionFrame(SurpriseSpot? spot, int playerX, int playerY)
    {
        var w = new System.IO.MemoryStream(10);
        void Put(int value)
        {
            w.WriteByte((byte)value);
            w.WriteByte((byte)(value >> 8));
        }
        Put(spot?.Zone ?? 0);
        Put((spot?.X ?? 0) / PositionCell);
        Put((spot?.Y ?? 0) / PositionCell);
        Put(spot is null ? 0 : (short)playerX / PositionCell);
        Put(spot is null ? 0 : (short)playerY / PositionCell);
        return w.ToArray();
    }
}
