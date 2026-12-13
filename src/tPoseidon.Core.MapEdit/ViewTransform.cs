using tPoseidon.Core.LibConfig;

namespace tPoseidon.Core.MapEdit;

public readonly record struct ViewTransform(double Zoom, double OriginX, double OriginY)
{
    public const double MinZoom = 0.05;
    public const double MaxZoom = 8;
    public const double ZoomStep = 1.25;

    public static ViewTransform Identity { get; } = new(1, 0, 0);

    public double ToScreenX(double worldX) => (worldX - OriginX) * Zoom;

    public double ToScreenY(double worldY) => (worldY - OriginY) * Zoom;

    public double ToWorldX(double screenX) => screenX / Zoom + OriginX;

    public double ToWorldY(double screenY) => screenY / Zoom + OriginY;

    public static ViewTransform Fit(double worldWidth, double worldHeight, double viewWidth, double viewHeight, double margin = 12)
    {
        if (worldWidth <= 0 || worldHeight <= 0 || viewWidth <= 0 || viewHeight <= 0) return Identity;
        var zoom = Math.Clamp(Math.Min((viewWidth - 2 * margin) / worldWidth, (viewHeight - 2 * margin) / worldHeight), MinZoom, MaxZoom);
        return new ViewTransform(zoom, -(viewWidth / zoom - worldWidth) / 2, -(viewHeight / zoom - worldHeight) / 2);
    }

    public ViewTransform ZoomAt(double screenX, double screenY, double factor)
    {
        var zoom = Math.Clamp(Zoom * factor, MinZoom, MaxZoom);
        var worldX = ToWorldX(screenX);
        var worldY = ToWorldY(screenY);
        return new ViewTransform(zoom, worldX - screenX / zoom, worldY - screenY / zoom);
    }

    public ViewTransform PanBy(double screenDeltaX, double screenDeltaY) =>
        this with { OriginX = OriginX - screenDeltaX / Zoom, OriginY = OriginY - screenDeltaY / Zoom };
}

public readonly record struct GhostPlacement(int CellX, int CellY, int X, int Y, bool Blocked);

public static class GridSnap
{
    public static GhostPlacement Snap(ZoneGeometry geometry, double worldX, double worldY)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        var cellX = (int)Math.Floor(worldX / ZoneGeometry.CellSize);
        var cellY = (int)Math.Floor(worldY / ZoneGeometry.CellSize);
        var blocked = !geometry.ContainsCell(cellX, cellY) || !geometry.IsFreeDestination(cellX, cellY);
        return new GhostPlacement(cellX, cellY, ZoneGeometry.CentreOf(cellX), ZoneGeometry.CentreOf(cellY), blocked);
    }
}
