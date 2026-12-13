using tPoseidon.Core.Game.Monsters;

internal static class ArrivalView
{
    public static IReadOnlyList<SectorObject> Visible(
        IEnumerable<SectorObject> objects, SectorGrid? grid, (int X, int Y) viewerAt, ushort viewerEntityId)
    {
        ArgumentNullException.ThrowIfNull(objects);
        return objects
            .Where(seen => seen.Owner != viewerEntityId && (grid is not { } sectors || sectors.Sees(viewerAt.X, viewerAt.Y, seen.X, seen.Y)))
            .ToList();
    }

    public static IReadOnlyList<SectorObject> InSectors(
        IEnumerable<SectorObject> objects, SectorGrid grid, ISet<(int Column, int Row)> sectors, ushort viewerEntityId)
    {
        ArgumentNullException.ThrowIfNull(objects);
        ArgumentNullException.ThrowIfNull(sectors);
        return objects.Where(seen => seen.Owner != viewerEntityId && sectors.Contains(grid.SectorOf(seen.X, seen.Y))).ToList();
    }
}
