using tPoseidon.Core.LibConfig;

namespace tPoseidon.Core.Game.Monsters;

public static class RunAwayFlee
{
    public const int ScanIntervalMs = 1000;
    public const int FleeDelayMs = 1000;
    public const int DefaultViewRange = 200;
    public const int DefaultRetreatRadius = 200;
    public const int SectorCount = 8;
    public const int CandidateCount = 3;
    public const int TileSize = 16;

    public static int ViewRangeOf(int aiViewRange) => aiViewRange == 0 ? DefaultViewRange : aiViewRange;

    public static int RetreatRadiusOf(int aiRetreatArea) => aiRetreatArea == 0 ? DefaultRetreatRadius : aiRetreatArea;

    public static int SectorOf(int monsterX, int monsterY, int threatX, int threatY, Random rng)
    {
        ArgumentNullException.ThrowIfNull(rng);
        var dx = monsterX - threatX;
        var dy = monsterY - threatY;
        if (dx < 0)
        {
            if (dy < 0) return 1;
            return dy == 0 ? 4 : 6;
        }
        if (dx == 0)
        {
            if (dy < 0) return 2;
            return dy == 0 ? rng.Next(1, SectorCount) : 7;
        }
        if (dy < 0) return 3;
        return dy == 0 ? 5 : 8;
    }

    public static IReadOnlyList<(short X, short Y)> Candidates(int sector, int x, int y, int radius)
    {
        short Add(int value, int delta) => unchecked((short)(value + delta));
        var r = radius;
        return sector switch
        {
            1 => new[] { (Add(x, -r), Add(y, -r)), (Add(x, 0), Add(y, -r)), (Add(x, -r), Add(y, 0)) },
            2 => new[] { (Add(x, 0), Add(y, -r)), (Add(x, r), Add(y, -r)), (Add(x, -r), Add(y, -r)) },
            3 => new[] { (Add(x, r), Add(y, -r)), (Add(x, r), Add(y, 0)), (Add(x, 0), Add(y, -r)) },
            4 => new[] { (Add(x, -r), Add(y, 0)), (Add(x, -r), Add(y, -r)), (Add(x, -r), Add(y, r)) },
            5 => new[] { (Add(x, r), Add(y, 0)), (Add(x, r), Add(y, r)), (Add(x, r), Add(y, -r)) },
            6 => new[] { (Add(x, -r), Add(y, r)), (Add(x, -r), Add(y, 0)), (Add(x, 0), Add(y, r)) },
            7 => new[] { (Add(x, 0), Add(y, r)), (Add(x, -r), Add(y, r)), (Add(x, r), Add(y, r)) },
            8 => new[] { (Add(x, r), Add(y, r)), (Add(x, 0), Add(y, r)), (Add(x, r), Add(y, 0)) },
            _ => Array.Empty<(short X, short Y)>(),
        };
    }

    public static (int X, int Y)? Destination(IReadOnlyList<(short X, short Y)> candidates, Func<int, int, bool> blockedAt)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        ArgumentNullException.ThrowIfNull(blockedAt);
        foreach (var (x, y) in candidates)
        {
            if (!blockedAt(x, y)) return (x, y);
        }
        return null;
    }

    public static bool BlockedAt(ZoneGeometry geometry, int x, int y)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        var cellX = Math.Clamp(x / TileSize, 0, geometry.CellsX - 1);
        var cellY = Math.Clamp(y / TileSize, 0, geometry.CellsY - 1);
        return geometry.IsBlocked(cellX, cellY);
    }
}
