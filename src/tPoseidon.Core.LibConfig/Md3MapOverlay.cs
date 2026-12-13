namespace tPoseidon.Core.LibConfig;

public interface IMd3MapOverlay
{
    bool Covers(ushort mapId);

    Md3Map Apply(ushort mapId, Md3Map? map);

    IReadOnlyList<ushort> MapIds { get; }

    IReadOnlyList<Md3PointObject> AddedPoints(ushort mapId);
}

public static class Md3MapOverlays
{
    private static volatile IMd3MapOverlay? _current;

    public static IMd3MapOverlay? Current
    {
        get => _current;
        set => _current = value;
    }

    private static readonly AsyncLocal<ScopedOverlay?> Scoped = new();

    public static IMd3MapOverlay? Effective => Scoped.Value is { } scoped ? scoped.Overlay : _current;

    public static IDisposable Scope(IMd3MapOverlay? overlay)
    {
        var previous = Scoped.Value;
        Scoped.Value = new ScopedOverlay(overlay);
        return new ScopeEnd(previous);
    }

    public static Md3Map? Overlay(ushort mapId, Md3Map? map)
    {
        var overlay = Effective;
        return overlay is not null && overlay.Covers(mapId) ? overlay.Apply(mapId, map) : map;
    }

    private sealed record ScopedOverlay(IMd3MapOverlay? Overlay);

    private sealed class ScopeEnd(ScopedOverlay? previous) : IDisposable
    {
        public void Dispose() => Scoped.Value = previous;
    }
}
