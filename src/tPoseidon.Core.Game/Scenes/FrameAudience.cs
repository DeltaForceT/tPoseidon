using tPoseidon.Core.Game.Monsters;

namespace tPoseidon.Core.Game.Scenes;

public static class FrameAudience
{
    public static bool Receives(
        SectorGrid? grid, (int Column, int Row)? viewerSector, (int X, int Y) viewerPosition, IReadOnlyList<(int X, int Y)> points)
    {
        ArgumentNullException.ThrowIfNull(points);
        if (grid is not { } sectors || sectors.IsSingleSector || points.Count == 0) return true;
        var at = viewerSector ?? sectors.SectorOf(viewerPosition.X, viewerPosition.Y);
        foreach (var (x, y) in points)
        {
            if (SectorGrid.Sees(at, sectors.SectorOf(x, y))) return true;
        }
        return false;
    }

    public static IReadOnlyList<ushort> ActorsOf(ushort opcode, ReadOnlySpan<byte> payload)
    {
        if (KrFrameScopes.Of(opcode) is not { ActorFirst: true, Scope: not FrameScope.WholeZone } || payload.Length < 2) return [];
        var first = (ushort)(payload[0] | (payload[1] << 8));
        if (opcode is not (0x00E0 or 0x016D or 0x0138) || payload.Length < 4) return [first];
        var second = (ushort)(payload[2] | (payload[3] << 8));
        return second == first ? [first] : [first, second];
    }

    public static IReadOnlyList<(int X, int Y)> PointsOf(ushort opcode, ReadOnlySpan<byte> payload)
    {
        switch (opcode)
        {
            case 0x0018:
            case 0x001A:
                return payload.Length >= 10 ? [Point(payload, 2), Point(payload, 6)] : [];
            case 0x0019:
            case 0x001B:
            case 0x02D9:
                return payload.Length >= 6 ? [Point(payload, 2)] : [];
            case 0x001F:
                return payload.Length >= 14 ? [Point(payload, 6), Point(payload, 10)] : [];
            default:
                return [];
        }
    }

    private static (int X, int Y) Point(ReadOnlySpan<byte> payload, int at) =>
        (payload[at] | (payload[at + 1] << 8), payload[at + 2] | (payload[at + 3] << 8));
}
