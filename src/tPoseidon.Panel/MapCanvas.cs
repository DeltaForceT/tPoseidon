using System.Diagnostics;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Rendering;
using tPoseidon.Core.ClientArt;
using tPoseidon.Core.LibConfig;
using tPoseidon.Core.MapArt;
using tPoseidon.Core.MapEdit;

namespace tPoseidon.Panel;

public sealed class MapCanvas : Control, IDisposable
{
    public const string DragFormat = "tposeidon-map-library";
    public const double LabelSize = 11;
    public const double LabelMinZoom = 0.3;
    public const double GridMinZoom = 0.45;
    public const int SampleLimit = 600;

    private static readonly IBrush Backdrop = new SolidColorBrush(Color.FromRgb(24, 24, 30));
    private static readonly IBrush Placeholder = new SolidColorBrush(Color.FromRgb(40, 42, 52));
    private static readonly IPen GridPen = new Pen(new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)), 1);
    private static readonly IPen SelectPen = new Pen(new SolidColorBrush(Color.FromRgb(255, 235, 90)), 2);
    private static readonly IPen HoverPen = new Pen(new SolidColorBrush(Color.FromRgb(255, 255, 255)), 1.5);
    private static readonly IBrush DotFill = new SolidColorBrush(Color.FromRgb(255, 255, 255));
    private static readonly IBrush NpcDot = new SolidColorBrush(Color.FromRgb(40, 220, 60));
    private static readonly IPen DotRim = new Pen(new SolidColorBrush(Color.FromRgb(20, 20, 30)), 1);
    private static readonly IBrush GhostOk = new SolidColorBrush(Color.FromArgb(110, 80, 230, 110));
    private static readonly IBrush GhostBad = new SolidColorBrush(Color.FromArgb(120, 240, 50, 50));
    private static readonly IBrush TipBack = new SolidColorBrush(Color.FromArgb(240, 18, 20, 34));
    private static readonly IPen TipRim = new Pen(new SolidColorBrush(Color.FromRgb(132, 140, 214)), 1);
    private static readonly IBrush NoticeBack = new SolidColorBrush(Color.FromArgb(220, 60, 46, 12));
    private static readonly Typeface LabelFace = new(Tokens.UiFont);

    private readonly MapEditorModel _model;
    private readonly MapTileCache _tiles = new();
    private readonly Dictionary<string, FormattedText> _texts = [];
    private readonly List<double> _samples = [];
    private WriteableBitmap? _blocked;
    private WriteableBitmap? _overview;
    private MapEditSession? _blockedSession;
    private int _blockedVersion = -1;
    private SceneItem? _dragCandidate;
    private bool _moving;
    private bool _painting;
    private ClientPicture? _overviewFor;
    private Point? _panStart;
    private Point _lastPointer;
    private bool _panned;
    private long _changeStamp;
    private double _lastRenderMilliseconds;

    public MapCanvas(MapEditorModel model)
    {
        _model = model ?? throw new ArgumentNullException(nameof(model));
        Focusable = true;
        ClipToBounds = true;
        Cursor = new Cursor(StandardCursorType.Arrow);
        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DragLeaveEvent, OnDragLeave);
        AddHandler(DragDrop.DropEvent, OnDrop);
        _model.Changed += OnModelChanged;
        _model.MapOpened += OnMapOpened;
        _model.ArtChanged += OnArtChanged;
        _model.TilesPainted += OnTilesPainted;
        _tiles.TileReady += () => Avalonia.Threading.Dispatcher.UIThread.Post(InvalidateVisual, Avalonia.Threading.DispatcherPriority.Render);
        OnMapOpened();
    }

    public MapEditorModel Model => _model;

    public MapTileCache Tiles => _tiles;

    public IReadOnlyList<double> RedrawSamples => _samples;

    public double LastRenderMilliseconds => _lastRenderMilliseconds;

    public long FramesDrawn { get; private set; }

    public void Detach() => Dispose();

    public void Dispose()
    {
        _model.Changed -= OnModelChanged;
        _model.MapOpened -= OnMapOpened;
        _model.ArtChanged -= OnArtChanged;
        _model.TilesPainted -= OnTilesPainted;
        _tiles.Dispose();
    }

    public void ResetSamples() => _samples.Clear();

    private void OnModelChanged()
    {
        _changeStamp = Stopwatch.GetTimestamp();
        InvalidateVisual();
    }

    private void OnMapOpened()
    {
        _tiles.Reset(_model.Art);
        _texts.Clear();
        _blocked = null;
        _overview = null;
        _blockedSession = null;
        _overviewFor = null;
    }

    private void OnArtChanged() => InvalidateVisual();

    private void OnTilesPainted((int X, int Y, int Width, int Height) area)
    {
        _tiles.Invalidate(area.X, area.Y, area.Width, area.Height);
        if (_model.Art is not null && Bounds.Width > 0)
        {
            var view = _model.View;
            var level = MapRenderer.LevelForZoom(view.Zoom);
            var side = MapTileCache.Side << level;
            var mask = _model.LayerMask;
            var left = view.ToWorldX(0);
            var top = view.ToWorldY(0);
            var right = view.ToWorldX(Bounds.Width);
            var bottom = view.ToWorldY(Bounds.Height);
            var firstX = Math.Max(0, (int)Math.Floor(Math.Max(left, area.X) / side));
            var firstY = Math.Max(0, (int)Math.Floor(Math.Max(top, area.Y) / side));
            var lastX = (int)Math.Floor(Math.Min(right, area.X + area.Width - 1) / side);
            var lastY = (int)Math.Floor(Math.Min(bottom, area.Y + area.Height - 1) / side);
            for (var ty = firstY; ty <= lastY; ty++)
            {
                for (var tx = firstX; tx <= lastX; tx++)
                {
                    _tiles.RenderNow(new MapTileKey(_tiles.Serial, mask, level, tx, ty), _model.LayerVisible);
                }
            }
        }

        InvalidateVisual();
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        _model.SetViewport(e.NewSize.Width, e.NewSize.Height);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Focus();
        var point = e.GetCurrentPoint(this);
        var position = point.Position;
        _lastPointer = position;
        _panned = false;
        if (point.Properties.IsRightButtonPressed)
        {
            StopTool();
            e.Handled = true;
            return;
        }

        if (point.Properties.IsMiddleButtonPressed)
        {
            _panStart = position;
            e.Pointer.Capture(this);
            return;
        }

        if (point.Properties.IsLeftButtonPressed)
        {
            var worldX = _model.View.ToWorldX(position.X);
            var worldY = _model.View.ToWorldY(position.Y);
            if (_model.Ghost is not null)
            {
                _model.MovePlacement(position.X, position.Y);
                _model.CommitPlacement();
                e.Handled = true;
                return;
            }

            if (_model.Tool != EditTool.Select)
            {
                _painting = _model.BeginStroke(worldX, worldY);
                if (_painting) e.Pointer.Capture(this);
                e.Handled = true;
                return;
            }

            var hit = _model.HitTest(worldX, worldY, SpriteBox);
            if (hit is not null)
            {
                _model.Select(hit);
                _dragCandidate = hit;
                _panStart = position;
                e.Pointer.Capture(this);
                return;
            }

            _panStart = position;
            e.Pointer.Capture(this);
        }
    }

    private void StopTool()
    {
        if (_model.Ghost is not null) _model.ClearPlacement();
        else if (_model.Tool != EditTool.Select) _model.SetTool(EditTool.Select);
        else _model.Select(null);
        _model.Session?.ClearRefusal();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var position = e.GetPosition(this);
        if (_painting)
        {
            _model.PaintAt(_model.View.ToWorldX(position.X), _model.View.ToWorldY(position.Y));
            _model.HoverAt(position.X, position.Y, SpriteBox);
            _lastPointer = position;
            return;
        }

        if (_panStart is { } start)
        {
            var far = (position - start).X * (position - start).X + (position - start).Y * (position - start).Y > 16;
            if (_dragCandidate is { } candidate)
            {
                if (!_moving && far)
                {
                    _moving = _model.BeginMove(candidate, _model.View.ToWorldX(start.X), _model.View.ToWorldY(start.Y));
                    Cursor = new Cursor(StandardCursorType.SizeAll);
                }

                if (_moving) _model.UpdateMove(_model.View.ToWorldX(position.X), _model.View.ToWorldY(position.Y));
                _lastPointer = position;
                return;
            }

            if (_panned || far)
            {
                _panned = true;
                _model.Pan(position.X - _lastPointer.X, position.Y - _lastPointer.Y);
                Cursor = new Cursor(StandardCursorType.SizeAll);
            }

            _lastPointer = position;
            return;
        }

        _lastPointer = position;
        if (_model.Ghost is not null) _model.MovePlacement(position.X, position.Y);
        _model.HoverAt(position.X, position.Y, SpriteBox);
        Cursor = new Cursor(_model.Hovered is null ? StandardCursorType.Arrow : StandardCursorType.Hand);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        var position = e.GetPosition(this);
        if (_painting)
        {
            _model.EndStroke();
            _painting = false;
            e.Pointer.Capture(null);
            return;
        }

        if (_panStart is null) return;
        if (_moving)
        {
            _model.EndMove(_model.View.ToWorldX(position.X), _model.View.ToWorldY(position.Y));
        }
        else if (!_panned && _dragCandidate is null && e.InitialPressMouseButton == MouseButton.Left)
        {
            var hit = _model.HitTest(_model.View.ToWorldX(position.X), _model.View.ToWorldY(position.Y), SpriteBox);
            _model.Select(hit);
        }

        _moving = false;
        _dragCandidate = null;
        _panStart = null;
        _panned = false;
        e.Pointer.Capture(null);
        Cursor = new Cursor(StandardCursorType.Arrow);
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        if (_panStart is null) _model.HoverLeft();
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        var position = e.GetPosition(this);
        _model.ZoomBy(Math.Pow(ViewTransform.ZoomStep, e.Delta.Y > 0 ? 1 : -1), position.X, position.Y);
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (Shortcut(_model, e))
        {
            e.Handled = true;
            return;
        }

        switch (e.Key)
        {
            case Key.F:
                _model.FitToView();
                e.Handled = true;
                break;
            case Key.Add or Key.OemPlus:
                _model.ZoomBy(ViewTransform.ZoomStep, Bounds.Width / 2, Bounds.Height / 2);
                e.Handled = true;
                break;
            case Key.Subtract or Key.OemMinus:
                _model.ZoomBy(1 / ViewTransform.ZoomStep, Bounds.Width / 2, Bounds.Height / 2);
                e.Handled = true;
                break;
        }
    }

    public static bool Shortcut(MapEditorModel model, KeyEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(e);
        var control = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        switch (e.Key)
        {
            case Key.Escape:
                if (model.Ghost is not null) model.ClearPlacement();
                else if (model.Tool != EditTool.Select) model.SetTool(EditTool.Select);
                else model.Select(null);
                model.Session?.ClearRefusal();
                return true;
            case Key.Delete or Key.Back when model.Selected is not null:
                model.DeleteSelected();
                return true;
            case Key.Z when control && e.KeyModifiers.HasFlag(KeyModifiers.Shift):
            case Key.Y when control:
                model.Redo();
                return true;
            case Key.Z when control:
                model.Undo();
                return true;
            default:
                return false;
        }
    }

    private void OnDragOver(object? sender, DragEventArgs e)
    {
        var key = e.Data.GetText();
        if (key is null) return;
        if (_model.Ghost is null && _model.FindEntry(key) is { } entry) _model.BeginPlacement(entry);
        var position = e.GetPosition(this);
        _model.MovePlacement(position.X, position.Y);
        e.DragEffects = _model.Ghost is { Placement.Blocked: false } ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void OnDragLeave(object? sender, DragEventArgs e) => _model.ClearPlacement();

    private void OnDrop(object? sender, DragEventArgs e)
    {
        var position = e.GetPosition(this);
        _model.MovePlacement(position.X, position.Y);
        _model.CommitPlacement();
        _model.ClearPlacement();
        e.Handled = true;
    }

    private BoxI? SpriteBox(SceneItem item)
    {
        if (_model.SpriteOf(item) is not { } frame) return null;
        return new BoxI(item.X - frame.OriginX, item.Y - frame.OriginY, item.X - frame.OriginX + frame.Picture.Width, item.Y - frame.OriginY + frame.Picture.Height);
    }

    private Rect Screen(double worldX, double worldY, double worldWidth, double worldHeight)
    {
        var view = _model.View;
        return new Rect(view.ToScreenX(worldX), view.ToScreenY(worldY), worldWidth * view.Zoom, worldHeight * view.Zoom);
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        var started = Stopwatch.GetTimestamp();
        var bounds = new Rect(Bounds.Size);
        context.DrawRectangle(Backdrop, null, bounds);
        if (_model.Document is null)
        {
            var hint = Text(Loc.T(MapStr.PickMap));
            context.DrawText(hint, new Point(Math.Max(8, (bounds.Width - hint.Width) / 2), bounds.Height / 2 - hint.Height / 2));
            Finish(started);
            return;
        }

        var view = _model.View;
        var worldLeft = view.ToWorldX(0);
        var worldTop = view.ToWorldY(0);
        var worldRight = view.ToWorldX(bounds.Width);
        var worldBottom = view.ToWorldY(bounds.Height);
        DrawArt(context, worldLeft, worldTop, worldRight, worldBottom);
        DrawBlocked(context);
        if (_model.Options.Grid) DrawGrid(context, worldLeft, worldTop, worldRight, worldBottom);
        DrawAreas(context);
        DrawPoints(context);
        DrawSprites(context);
        if (_model.Options.Names && view.Zoom >= LabelMinZoom) DrawLabels(context);
        DrawMarks(context);
        DrawEmphasis(context);
        DrawToolCell(context);
        DrawGhost(context);
        DrawTooltip(context, bounds);
        DrawNotice(context, bounds);
        Finish(started);
    }

    private void Finish(long started)
    {
        var now = Stopwatch.GetTimestamp();
        _lastRenderMilliseconds = (now - started) * 1000.0 / Stopwatch.Frequency;
        FramesDrawn++;
        if (_changeStamp != 0)
        {
            _samples.Add((now - _changeStamp) * 1000.0 / Stopwatch.Frequency);
            if (_samples.Count > SampleLimit) _samples.RemoveAt(0);
            _changeStamp = 0;
        }
    }

    private void DrawArt(DrawingContext context, double left, double top, double right, double bottom)
    {
        var view = _model.View;
        var width = _model.WorldWidth;
        var height = _model.WorldHeight;
        context.DrawRectangle(Placeholder, null, Screen(0, 0, width, height));
        if (_model.Art is null)
        {
            if (_model.Overview is { } overview)
            {
                if (!ReferenceEquals(_overviewFor, overview))
                {
                    _overview = GmBitmaps.Of(overview);
                    _overviewFor = overview;
                }

                using var smooth = context.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = BitmapInterpolationMode.MediumQuality });
                context.DrawImage(_overview!, new Rect(0, 0, overview.Width, overview.Height), Screen(0, 0, width, height));
            }

            return;
        }

        var level = MapRenderer.LevelForZoom(view.Zoom);
        var side = MapTileCache.Side << level;
        var mask = _model.LayerMask;
        var serial = _tiles.Serial;
        var firstX = Math.Max(0, (int)Math.Floor(left / side));
        var firstY = Math.Max(0, (int)Math.Floor(top / side));
        var lastX = Math.Min((width - 1) / side, (int)Math.Floor(right / side));
        var lastY = Math.Min((height - 1) / side, (int)Math.Floor(bottom / side));
        var wanted = new List<(MapTileKey Key, double Distance)>();
        var centreX = (left + right) / 2;
        var centreY = (top + bottom) / 2;
        var mode = view.Zoom * (1 << level) >= 1 ? BitmapInterpolationMode.None : BitmapInterpolationMode.MediumQuality;
        using var options = context.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = mode });
        for (var ty = firstY; ty <= lastY; ty++)
        {
            for (var tx = firstX; tx <= lastX; tx++)
            {
                var key = new MapTileKey(serial, mask, level, tx, ty);
                var destination = Screen(tx * side, ty * side, side, side);
                if (_tiles.TryGet(key) is { } ready)
                {
                    context.DrawImage(ready, new Rect(0, 0, MapTileCache.Side, MapTileCache.Side), destination);
                    continue;
                }

                var dx = tx * side + side / 2.0 - centreX;
                var dy = ty * side + side / 2.0 - centreY;
                wanted.Add((key, dx * dx + dy * dy));
                DrawStale(context, level, tx, ty, destination);
            }
        }

        if (wanted.Count > 0) _tiles.Request(wanted.OrderBy(item => item.Distance).Select(item => item.Key).ToList());
    }

    private void DrawStale(DrawingContext context, int level, int tx, int ty, Rect destination)
    {
        if (_tiles.Latest(level, tx, ty) is { } same)
        {
            context.DrawImage(same, new Rect(0, 0, MapTileCache.Side, MapTileCache.Side), destination);
            return;
        }

        for (var coarser = level + 1; coarser <= 3; coarser++)
        {
            var shift = coarser - level;
            if (_tiles.Latest(coarser, tx >> shift, ty >> shift) is not { } parent) continue;
            var span = MapTileCache.Side >> shift;
            var sub = new Rect((tx & ((1 << shift) - 1)) * span, (ty & ((1 << shift) - 1)) * span, span, span);
            context.DrawImage(parent, sub, destination);
            return;
        }
    }

    private void DrawBlocked(DrawingContext context)
    {
        var document = _model.Document!;
        var geometry = document.Geometry;
        var session = _model.Session;
        if (!ReferenceEquals(_blockedSession, session) || _blockedVersion != session?.CollisionVersion)
        {
            _blocked = BlockedBitmap(geometry);
            _blockedSession = session;
            _blockedVersion = session?.CollisionVersion ?? 0;
        }

        if (_blocked is null || !_model.Options.Grid) return;
        using var crisp = context.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = BitmapInterpolationMode.None });
        context.DrawImage(_blocked, new Rect(0, 0, geometry.CellsX, geometry.CellsY), Screen(0, 0, geometry.CellsX * ZoneGeometry.CellSize, geometry.CellsY * ZoneGeometry.CellSize));
    }

    private static WriteableBitmap? BlockedBitmap(ZoneGeometry geometry)
    {
        if (geometry.CellsX <= 0 || geometry.CellsY <= 0) return null;
        var rgba = new byte[geometry.CellsX * geometry.CellsY * 4];
        for (var i = 0; i < geometry.CellAttributes.Length; i++)
        {
            var attribute = geometry.CellAttributes[i];
            if (attribute == 0) continue;
            var blocked = attribute == ZoneGeometry.CellBlocked;
            rgba[i * 4] = 255;
            rgba[i * 4 + 1] = blocked ? (byte)40 : (byte)160;
            rgba[i * 4 + 2] = blocked ? (byte)30 : (byte)0;
            rgba[i * 4 + 3] = blocked ? (byte)105 : (byte)80;
        }

        var bitmap = new WriteableBitmap(new PixelSize(geometry.CellsX, geometry.CellsY), new Vector(96, 96), PixelFormat.Rgba8888, AlphaFormat.Unpremul);
        using var frame = bitmap.Lock();
        System.Runtime.InteropServices.Marshal.Copy(rgba, 0, frame.Address, rgba.Length);
        return bitmap;
    }

    private void DrawGrid(DrawingContext context, double left, double top, double right, double bottom)
    {
        var view = _model.View;
        if (view.Zoom < GridMinZoom) return;
        var geometry = _model.Document!.Geometry;
        var cell = ZoneGeometry.CellSize;
        var firstX = Math.Max(0, (int)Math.Floor(left / cell));
        var lastX = Math.Min(geometry.CellsX, (int)Math.Ceiling(right / cell));
        var firstY = Math.Max(0, (int)Math.Floor(top / cell));
        var lastY = Math.Min(geometry.CellsY, (int)Math.Ceiling(bottom / cell));
        var y0 = view.ToScreenY(firstY * cell);
        var y1 = view.ToScreenY(lastY * cell);
        var x0 = view.ToScreenX(firstX * cell);
        var x1 = view.ToScreenX(lastX * cell);
        for (var x = firstX; x <= lastX; x++)
        {
            var sx = Math.Round(view.ToScreenX(x * cell)) + 0.5;
            context.DrawLine(GridPen, new Point(sx, y0), new Point(sx, y1));
        }

        for (var y = firstY; y <= lastY; y++)
        {
            var sy = Math.Round(view.ToScreenY(y * cell)) + 0.5;
            context.DrawLine(GridPen, new Point(x0, sy), new Point(x1, sy));
        }
    }

    private static (IBrush Fill, IPen Line) AreaColors(SceneItem item)
    {
        var colour = item.Kind == MapObjectKind.Spawn ? Color.FromRgb(255, 170, 60) : item.Type switch
        {
            ZoneGeometry.RegionTypePortal => Color.FromRgb(60, 200, 255),
            ZoneGeometry.RegionTypeGuildSpawn => Color.FromRgb(200, 120, 255),
            _ => Color.FromRgb(255, 230, 80),
        };
        return (new SolidColorBrush(colour, 0.2), new Pen(new SolidColorBrush(colour), 2));
    }

    private void DrawAreas(DrawingContext context)
    {
        foreach (var item in _model.Scene!.Objects)
        {
            if (!item.IsArea || !_model.IsVisible(item)) continue;
            var (fill, line) = AreaColors(item);
            context.DrawRectangle(fill, line, Screen(item.X, item.Y, item.Right - item.X, item.Bottom - item.Y));
        }
    }

    private static IBrush PointBrush(SceneItem item) => item.Type switch
    {
        ZoneGeometry.PointTypeEntry => new SolidColorBrush(Color.FromRgb(90, 220, 110)),
        ZoneGeometry.PointTypeRestart => new SolidColorBrush(Color.FromRgb(220, 110, 210)),
        ZoneGeometry.PointTypeTeleportArrival => new SolidColorBrush(Color.FromRgb(100, 160, 240)),
        MapPointTypes.Shop or MapPointTypes.SkillShop => new SolidColorBrush(Color.FromRgb(230, 160, 70)),
        ZoneGeometry.PointTypeSpawn or ZoneGeometry.PointTypeRegionSpawn or ZoneGeometry.PointTypeMissionMonster => new SolidColorBrush(Color.FromRgb(240, 90, 70)),
        _ => DotFill,
    };

    private void DrawPoints(DrawingContext context)
    {
        foreach (var item in _model.Scene!.Objects)
        {
            if (item.Kind != MapObjectKind.Point || !_model.IsVisible(item)) continue;
            var x = _model.View.ToScreenX(item.X);
            var y = _model.View.ToScreenY(item.Y);
            context.DrawEllipse(PointBrush(item), DotRim, new Point(x, y), 4, 4);
        }
    }

    private void DrawFrame(DrawingContext context, SpriteFrame frame, double worldX, double worldY, double opacity)
    {
        var bitmap = GmBitmaps.Of(frame.Picture);
        var destination = Screen(worldX - frame.OriginX, worldY - frame.OriginY, frame.Picture.Width, frame.Picture.Height);
        if (opacity < 1)
        {
            using var faded = context.PushOpacity(opacity);
            context.DrawImage(bitmap, new Rect(0, 0, frame.Picture.Width, frame.Picture.Height), destination);
            return;
        }

        context.DrawImage(bitmap, new Rect(0, 0, frame.Picture.Width, frame.Picture.Height), destination);
    }

    private void DrawSprites(DrawingContext context)
    {
        using var crisp = context.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = _model.View.Zoom >= 1 ? BitmapInterpolationMode.None : BitmapInterpolationMode.MediumQuality });
        foreach (var item in _model.Scene!.Objects)
        {
            if (!_model.IsVisible(item) || item.SpriteFile.Length == 0) continue;
            if (item.Kind == MapObjectKind.Spawn)
            {
                if (_model.SpriteOf(item) is { } sample) DrawFrame(context, sample, item.CentreX, item.CentreY, 0.85);
                continue;
            }

            if (item.Kind == MapObjectKind.Art)
            {
                if (_model.SpriteOf(item) is { } artFrame) DrawFrame(context, artFrame, item.X, item.Y, 1);
                continue;
            }

            if (item.Kind != MapObjectKind.Npc) continue;
            if (_model.SpriteOf(item) is { } frame) DrawFrame(context, frame, item.X, item.Y, 1);
            context.DrawEllipse(NpcDot, DotRim, new Point(_model.View.ToScreenX(item.X), _model.View.ToScreenY(item.Y)), 4, 4);
        }

        foreach (var item in _model.Scene.Objects)
        {
            if (item.Kind == MapObjectKind.Npc && item.SpriteFile.Length == 0 && _model.IsVisible(item))
            {
                context.DrawEllipse(NpcDot, DotRim, new Point(_model.View.ToScreenX(item.X), _model.View.ToScreenY(item.Y)), 5, 5);
            }
        }
    }

    private static Color LabelColour(SceneItem item) => item.Kind switch
    {
        MapObjectKind.Npc => Color.FromArgb(225, 40, 80, 180),
        MapObjectKind.Spawn => Color.FromArgb(225, 160, 90, 20),
        MapObjectKind.Region when item.Type == ZoneGeometry.RegionTypePortal => Color.FromArgb(225, 20, 90, 130),
        MapObjectKind.Region => Color.FromArgb(225, 110, 90, 20),
        _ => item.Type switch
        {
            ZoneGeometry.PointTypeEntry => Color.FromArgb(225, 50, 130, 60),
            ZoneGeometry.PointTypeRestart => Color.FromArgb(225, 150, 60, 140),
            ZoneGeometry.PointTypeTeleportArrival => Color.FromArgb(225, 60, 100, 160),
            MapPointTypes.Shop or MapPointTypes.SkillShop => Color.FromArgb(225, 150, 95, 40),
            ZoneGeometry.PointTypeSpawn or ZoneGeometry.PointTypeRegionSpawn or ZoneGeometry.PointTypeMissionMonster => Color.FromArgb(225, 165, 50, 40),
            _ => Color.FromArgb(225, 90, 90, 100),
        },
    };

    private FormattedText Text(string text)
    {
        if (_texts.TryGetValue(text, out var known)) return known;
        if (_texts.Count > 2000) _texts.Clear();
        return _texts[text] = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, LabelFace, LabelSize, Brushes.White);
    }

    private void DrawLabel(DrawingContext context, string text, double x, double y, Color back)
    {
        var formatted = Text(text);
        var rect = new Rect(x - formatted.Width / 2 - 4, y, formatted.Width + 8, formatted.Height + 2);
        context.DrawRectangle(new SolidColorBrush(back), null, rect, 3, 3);
        context.DrawText(formatted, new Point(rect.X + 4, rect.Y + 1));
    }

    private static int LabelPriority(SceneItem item, SceneItem? selected, SceneItem? hovered)
    {
        if (ReferenceEquals(item, selected) || ReferenceEquals(item, hovered)) return 0;
        return item.Kind switch
        {
            MapObjectKind.Npc => 1,
            MapObjectKind.Region when item.Type == ZoneGeometry.RegionTypePortal => 2,
            MapObjectKind.Spawn => 3,
            MapObjectKind.Region => 4,
            _ => 5,
        };
    }

    private void DrawLabels(DrawingContext context)
    {
        var view = _model.View;
        var bounds = Bounds;
        var candidates = new List<(SceneItem Item, double X, double Y, int Priority)>();
        foreach (var item in _model.Scene!.Objects)
        {
            if (!_model.IsVisible(item)) continue;
            var x = view.ToScreenX(item.CentreX);
            var y = item.IsArea ? view.ToScreenY(item.Y) + 2 : view.ToScreenY(item.Y) + 7;
            if (x < -300 || x > bounds.Width + 300 || y < -30 || y > bounds.Height + 30) continue;
            candidates.Add((item, x, y, LabelPriority(item, _model.Selected, _model.Hovered)));
        }

        var placed = new List<Rect>();
        foreach (var (item, x, y, _) in candidates.OrderBy(candidate => candidate.Priority))
        {
            var formatted = Text(item.Label);
            var rect = new Rect(x - formatted.Width / 2 - 4, y, formatted.Width + 8, formatted.Height + 2);
            if (placed.Any(other => other.Intersects(rect))) continue;
            placed.Add(rect);
            DrawLabel(context, item.Label, x, y, LabelColour(item));
        }
    }

    private void DrawEmphasis(DrawingContext context)
    {
        foreach (var (item, pen) in new[] { (_model.Hovered, HoverPen), (_model.Selected, SelectPen) })
        {
            if (item is null || !_model.IsVisible(item)) continue;
            Rect rect;
            if (item.IsArea) rect = Screen(item.X, item.Y, item.Right - item.X, item.Bottom - item.Y);
            else if (SpriteBox(item) is { } box) rect = Screen(box.Left, box.Top, box.Right - box.Left, box.Bottom - box.Top);
            else rect = new Rect(_model.View.ToScreenX(item.X) - 8, _model.View.ToScreenY(item.Y) - 8, 16, 16);
            context.DrawRectangle(null, pen, rect.Inflate(2));
        }
    }

    private static readonly IBrush AddedBrush = new SolidColorBrush(Color.FromRgb(60, 200, 90));
    private static readonly IBrush ChangedBrush = new SolidColorBrush(Color.FromRgb(255, 170, 40));
    private static readonly IPen BadgeRim = new Pen(Brushes.White, 1.5);
    private static readonly IPen ProblemPen = new Pen(new SolidColorBrush(Color.FromRgb(240, 60, 60)), 2.5);
    private static readonly IBrush ProblemBrush = new SolidColorBrush(Color.FromRgb(240, 60, 60));
    private static readonly IBrush NoticeError = new SolidColorBrush(Color.FromArgb(235, 120, 24, 24));

    private static readonly IBrush PaintedBlock = new SolidColorBrush(Color.FromArgb(150, 200, 40, 220));
    private static readonly IBrush PaintedFree = new SolidColorBrush(Color.FromArgb(120, 60, 220, 240));
    private static readonly IPen PaintedRim = new Pen(new SolidColorBrush(Color.FromRgb(255, 255, 255)), 1);

    private void DrawPaintedCells(DrawingContext context)
    {
        if (_model.Session is not { } session || session.State.Cells.Count == 0 || _model.View.Zoom < 0.2) return;
        var original = session.Original.Geometry.CellAttributes;
        var view = _model.View;
        var width = session.Original.Geometry.CellsX;
        var bounds = new Rect(Bounds.Size);
        foreach (var (index, value) in session.State.Cells)
        {
            if (original[index] == value) continue;
            var rect = Screen(index % width * ZoneGeometry.CellSize, index / width * ZoneGeometry.CellSize, ZoneGeometry.CellSize, ZoneGeometry.CellSize);
            if (!rect.Intersects(bounds)) continue;
            context.DrawRectangle(value == 0 ? PaintedFree : PaintedBlock, view.Zoom >= 0.8 ? PaintedRim : null, rect);
        }
    }

    private void DrawMarks(DrawingContext context)
    {
        DrawPaintedCells(context);
        if (_model.Scene is not { } scene) return;
        foreach (var item in scene.Objects)
        {
            if (item.Change == ChangeKind.None && item.Problem is null) continue;
            if (!_model.IsVisible(item)) continue;
            Rect rect;
            if (item.IsArea) rect = Screen(item.X, item.Y, item.Right - item.X, item.Bottom - item.Y);
            else if (SpriteBox(item) is { } box) rect = Screen(box.Left, box.Top, box.Right - box.Left, box.Bottom - box.Top);
            else rect = new Rect(_model.View.ToScreenX(item.X) - 8, _model.View.ToScreenY(item.Y) - 8, 16, 16);
            if (item.Problem is not null) context.DrawRectangle(null, ProblemPen, rect.Inflate(3));
            var centre = new Point(rect.Right + 2, rect.Top - 2);
            var glyph = item.Problem is not null ? "!" : item.Change == ChangeKind.Added ? "+" : "*";
            context.DrawEllipse(item.Problem is not null ? ProblemBrush : item.Change == ChangeKind.Added ? AddedBrush : ChangedBrush, BadgeRim, centre, 9, 9);
            var mark = Text(glyph);
            context.DrawText(mark, new Point(centre.X - mark.Width / 2, centre.Y - mark.Height / 2));
        }
    }

    private void DrawToolCell(DrawingContext context)
    {
        if (_model.Tool == EditTool.Select || _model.Cursor is not { } cursor || _model.Document is null) return;
        var cx = cursor.X / ZoneGeometry.CellSize;
        var cy = cursor.Y / ZoneGeometry.CellSize;
        if (!_model.Document.Geometry.ContainsCell(cx, cy)) return;
        context.DrawRectangle(_model.Tool == EditTool.Block ? GhostBad : GhostOk, HoverPen, Screen(cx * ZoneGeometry.CellSize, cy * ZoneGeometry.CellSize, ZoneGeometry.CellSize, ZoneGeometry.CellSize));
    }

    private void DrawGhost(DrawingContext context)
    {
        if (_model.Ghost is not { } ghost || _model.Cursor is null) return;
        var placement = ghost.Placement;
        var view = _model.View;
        context.DrawRectangle(placement.Blocked ? GhostBad : GhostOk, null, Screen(placement.CellX * ZoneGeometry.CellSize, placement.CellY * ZoneGeometry.CellSize, ZoneGeometry.CellSize, ZoneGeometry.CellSize));
        if (_model.Thumbnail(ghost.Entry) is { } frame && ghost.Entry.Marker == LibraryMarker.None)
        {
            using var crisp = context.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = view.Zoom >= 1 ? BitmapInterpolationMode.None : BitmapInterpolationMode.MediumQuality });
            DrawFrame(context, frame, placement.X, placement.Y, placement.Blocked ? 0.35 : 0.8);
        }

        var text = placement.Blocked ? ghost.Refusal ?? Loc.T(MapStr.GhostBlocked) : ghost.Label;
        DrawLabel(context, text, view.ToScreenX(placement.X), view.ToScreenY(placement.Y) + 12, placement.Blocked ? Color.FromArgb(235, 150, 30, 30) : Color.FromArgb(235, 40, 80, 180));
    }

    private void DrawTooltip(DrawingContext context, Rect bounds)
    {
        if (_model.Hovered is not { } item || _model.Ghost is not null || !_model.IsVisible(item)) return;
        var lines = new[] { MapScene.Tooltip(item), MapScene.Help(item), item.Problem is { } problem ? Loc.F(MapStr.ProblemOn, problem) : null };
        var formatted = Text(string.Join('\n', lines.OfType<string>()));
        var x = Math.Min(_lastPointer.X + 14, bounds.Width - formatted.Width - 14);
        var y = Math.Min(_lastPointer.Y + 18, bounds.Height - formatted.Height - 10);
        var rect = new Rect(Math.Max(4, x), Math.Max(4, y), formatted.Width + 12, formatted.Height + 8);
        context.DrawRectangle(TipBack, TipRim, rect, 4, 4);
        context.DrawText(formatted, new Point(rect.X + 6, rect.Y + 4));
    }

    private void DrawNotice(DrawingContext context, Rect bounds)
    {
        if (_model.Refusal is { Length: > 0 } refusal)
        {
            var text = Text(refusal);
            var box = new Rect(bounds.Width / 2 - text.Width / 2 - 12, bounds.Height - text.Height - 42, text.Width + 24, text.Height + 12);
            context.DrawRectangle(NoticeError, null, box, 5, 5);
            context.DrawText(text, new Point(box.X + 12, box.Y + 6));
        }

        if (_model.Notice is not { Length: > 0 } notice) return;
        var formatted = Text(notice);
        var rect = new Rect(bounds.Width / 2 - formatted.Width / 2 - 10, 10, formatted.Width + 20, formatted.Height + 10);
        context.DrawRectangle(NoticeBack, null, rect, 4, 4);
        context.DrawText(formatted, new Point(rect.X + 10, rect.Y + 5));
    }
}
