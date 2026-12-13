using tPoseidon.Core.LibConfig;

namespace tPoseidon.Core.Game.Monsters;

public static class MonsterRetreat
{
    public const int StepDistance = 300;
    public const int WaitMinMs = 3000;
    public const int WaitMaxMs = 6000;
    public const int MaxMoveTries = 3;
    public const int RingSize = 16;
    public const int RequestLifetimeMs = 10000;

    public static IReadOnlyList<(int X, int Y)> Ring(int x, int y, int distance)
    {
        var half = distance >> 1;
        var offsets = new (int Dx, int Dy)[]
        {
            (-distance, -distance), (-half, -distance), (0, -distance), (half, -distance),
            (distance, -distance), (-distance, -half), (distance, -half), (-distance, 0),
            (distance, 0), (-distance, half), (distance, half), (-distance, distance),
            (-half, distance), (0, distance), (half, distance), (distance, distance),
        };
        var ring = new (int X, int Y)[RingSize];
        for (var i = 0; i < RingSize; i++) ring[i] = (x + offsets[i].Dx, y + offsets[i].Dy);
        return ring;
    }

    public static (int X, int Y) Destination(int x, int y, int distance, Func<int, int, bool> blockedAt, Random rng)
    {
        ArgumentNullException.ThrowIfNull(blockedAt);
        ArgumentNullException.ThrowIfNull(rng);
        var ring = Ring(x, y, distance);
        var open = ring.Where(point => !blockedAt(point.X, point.Y)).ToArray();
        return open.Length == 0 ? ring[rng.Next(RingSize)] : open[rng.Next(open.Length)];
    }

    public static bool BlockedAt(ZoneGeometry geometry, int x, int y)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        return RunAwayFlee.BlockedAt(geometry, x, y);
    }
}
