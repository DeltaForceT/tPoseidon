using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using tPoseidon.Core.MapArt;

namespace tPoseidon.Panel;

public readonly record struct MapTileKey(int Serial, ulong Mask, int Level, int X, int Y);

public sealed class MapTileCache : IDisposable
{
    public const int Capacity = 96;
    public const int Side = MapRenderer.IndexCell;

    private readonly object _gate = new();
    private readonly Dictionary<MapTileKey, LinkedListNode<(MapTileKey Key, WriteableBitmap Bitmap)>> _tiles = [];
    private readonly LinkedList<(MapTileKey Key, WriteableBitmap Bitmap)> _order = new();
    private readonly Dictionary<(int Serial, int Level, int X, int Y), WriteableBitmap> _latest = [];
    private readonly List<MapTileKey> _pending = [];
    private readonly HashSet<MapTileKey> _queued = [];
    private readonly Thread _worker;
    private readonly ManualResetEventSlim _wake = new(false);
    private volatile bool _stopped;
    private MapRenderer? _renderer;
    private int _serial;
    private int _revision;
    private int _reported = -1;

    public MapTileCache()
    {
        _worker = new Thread(Work) { IsBackground = true, Name = "map-tiles" };
        _worker.Start();
    }

    public event Action? TileReady;

    public int Serial => _serial;

    public int Count
    {
        get
        {
            lock (_gate)
            {
                return _tiles.Count;
            }
        }
    }

    public int Pending
    {
        get
        {
            lock (_gate)
            {
                return _pending.Count;
            }
        }
    }

    public void Reset(MapRenderer? renderer)
    {
        lock (_gate)
        {
            _renderer = renderer;
            _serial++;
            _tiles.Clear();
            _order.Clear();
            _latest.Clear();
            _pending.Clear();
            _queued.Clear();
        }
    }

    public int Revision => _revision;

    public void Invalidate(int x, int y, int width, int height)
    {
        lock (_gate)
        {
            _revision++;
            var stale = _tiles.Keys.Where(key => Hits(key, x, y, width, height)).ToList();
            foreach (var key in stale)
            {
                _order.Remove(_tiles[key]);
                _tiles.Remove(key);
            }

            foreach (var key in _latest.Keys.Where(key => key.Serial == _serial && Hits(new MapTileKey(key.Serial, 0, key.Level, key.X, key.Y), x, y, width, height)).ToList())
            {
                _latest.Remove(key);
            }

            _pending.Clear();
            _queued.Clear();
        }
    }

    private static bool Hits(MapTileKey key, int x, int y, int width, int height)
    {
        var side = Side << key.Level;
        return key.X * side < x + width && (key.X + 1) * side > x && key.Y * side < y + height && (key.Y + 1) * side > y;
    }

    public WriteableBitmap? TryGet(MapTileKey key)
    {
        lock (_gate)
        {
            if (!_tiles.TryGetValue(key, out var node)) return null;
            _order.Remove(node);
            _order.AddFirst(node);
            return node.Value.Bitmap;
        }
    }

    public WriteableBitmap? Latest(int level, int x, int y)
    {
        lock (_gate)
        {
            return _latest.GetValueOrDefault((_serial, level, x, y));
        }
    }

    public void Request(IReadOnlyList<MapTileKey> wanted)
    {
        lock (_gate)
        {
            _pending.Clear();
            _queued.Clear();
            foreach (var key in wanted)
            {
                if (key.Serial != _serial || _tiles.ContainsKey(key)) continue;
                _pending.Add(key);
                _queued.Add(key);
            }
        }

        if (wanted.Count > 0) _wake.Set();
    }

    public void RenderNow(MapTileKey key, Func<int, bool> visible)
    {
        MapRenderer? renderer;
        int revision;
        lock (_gate)
        {
            renderer = _renderer;
            revision = _revision;
        }

        if (renderer is null) return;
        Store(key, Produce(renderer, key, visible), revision);
    }

    public void Dispose()
    {
        _stopped = true;
        _wake.Set();
        _worker.Join(2000);
        _wake.Dispose();
    }

    private static WriteableBitmap Produce(MapRenderer renderer, MapTileKey key, Func<int, bool> visible)
    {
        var rgba = new byte[Side * Side * 4];
        renderer.RenderTile(visible, key.Level, key.X, key.Y, rgba);
        var bitmap = new WriteableBitmap(new PixelSize(Side, Side), new Vector(96, 96), PixelFormat.Rgba8888, AlphaFormat.Unpremul);
        using var frame = bitmap.Lock();
        System.Runtime.InteropServices.Marshal.Copy(rgba, 0, frame.Address, rgba.Length);
        return bitmap;
    }

    private void Store(MapTileKey key, WriteableBitmap bitmap, int revision)
    {
        lock (_gate)
        {
            if (key.Serial != _serial || revision != _revision) return;
            if (_tiles.TryGetValue(key, out var existing))
            {
                _order.Remove(existing);
                _tiles.Remove(key);
            }

            _tiles[key] = _order.AddFirst((key, bitmap));
            _latest[(key.Serial, key.Level, key.X, key.Y)] = bitmap;
            while (_tiles.Count > Capacity)
            {
                var last = _order.Last!;
                _order.RemoveLast();
                _tiles.Remove(last.Value.Key);
            }
        }
    }

    private void Work()
    {
        while (!_stopped)
        {
            _wake.Wait();
            _wake.Reset();
            while (!_stopped)
            {
                MapTileKey key;
                MapRenderer? renderer;
                int revision;
                lock (_gate)
                {
                    if (_pending.Count == 0) break;
                    key = _pending[0];
                    _pending.RemoveAt(0);
                    _queued.Remove(key);
                    renderer = _renderer;
                    revision = _revision;
                }

                if (renderer is null) continue;
                var mask = key.Mask;
                try
                {
                    Store(key, Produce(renderer, key, MapEditorModelMask(mask)), revision);
                }
                catch (Exception ex) when (ex is InvalidDataException or IndexOutOfRangeException or ArgumentOutOfRangeException or OverflowException)
                {
                    continue;
                }
                catch (Exception ex)
                {
                    Report(key.Serial, ex);
                    continue;
                }

                TileReady?.Invoke();
            }
        }
    }

    private void Report(int serial, Exception error)
    {
        if (_stopped || _reported == serial) return;
        _reported = serial;
        LogHub.Post(LogHub.PanelSource, LogLevel.Error, Loc.F(Str.MapTileFailed, error.Message));
    }

    private static Func<int, bool> MapEditorModelMask(ulong mask) => tPoseidon.Core.MapEdit.MapEditorModel.LayerVisibleFor(mask);
}
