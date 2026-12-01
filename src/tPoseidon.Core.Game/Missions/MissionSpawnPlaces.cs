using tPoseidon.Core.LibConfig;

namespace tPoseidon.Core.Game.Missions;

public static class MissionSpawnPlaces
{
    public static (int X, int Y)? PositionOf(ZoneGeometry? geometry, int regionId)
    {
        if (geometry is null) return null;
        var point = geometry.FirstPointOf(ZoneGeometry.PointTypeMissionMonster, regionId);
        if (point.Type == ZoneGeometry.PointTypeMissionMonster) return (point.X, point.Y);
        if (geometry.RegionOf(regionId) is not { } region) return null;
        return ((region.X1 + region.X2) / 2, (region.Y1 + region.Y2) / 2);
    }
}
