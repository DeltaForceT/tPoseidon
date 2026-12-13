using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using tPoseidon.Core.ClientArt;
using tPoseidon.Core.ClientArt.Studio;

namespace tPoseidon.Panel;

public sealed class DrawingCanvas : Control
{
    public const int SmallestZoom = 2;
    public const int LargestZoom = 24;
    public const int GridFrom = 6;
    private const double CharacterOpacity = 0.62;
    private const double OriginalOpacity = 0.4;

    private static readonly IBrush Paper = new SolidColorBrush(Color.FromRgb(236, 240, 246));
    private static readonly IBrush PaperDark = new SolidColorBrush(Color.FromRgb(224, 230, 239));
    private static readonly Pen GridPen = new(new SolidColorBrush(Color.FromArgb(34, 20, 40, 70)), 1);
    private static readonly Pen MirrorPen = new(new SolidColorBrush(Color.FromArgb(190, 230, 60, 90)), 1, new DashStyle([4, 3], 0));
    private static readonly Pen DarkPen = new(new SolidColorBrush(Color.FromArgb(220, 20, 24, 34)), 1);
    private static readonly Pen LightPen = new(Brushes.White, 1, new DashStyle([4, 4], 0));

    private readonly FashionDrawing _drawing;
    private (int X, int Y)? _over;
    private bool _showCharacter = true;
    private bool _showOriginal;
    private bool _showGrid = true;
    private int _zoom = 7;

    public DrawingCanvas(FashionDrawing drawing)
    {
        _drawing = drawing ?? throw new ArgumentNullException(nameof(drawing));
        Focusable = true;
        Cursor = new Cursor(StandardCursorType.Cross);
        RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.None);
        Board.Changed += Refresh;
    }

    public event Action? ZoomChanged;

    public DrawingBoard Board => _drawing.Board;

    public int Zoom
    {
        get => _zoom;
        set
        {
            var next = Math.Clamp(value, SmallestZoom, LargestZoom);
            if (next == _zoom) return;
            _zoom = next;
            Refresh();
            ZoomChanged?.Invoke();
        }
    }

    public bool ShowCharacter
    {
        get => _showCharacter;
        set
        {
            _showCharacter = value;
            InvalidateVisual();
        }
    }

    public bool ShowOriginal
    {
        get => _showOriginal;
        set
        {
            _showOriginal = value;
            InvalidateVisual();
        }
    }

    public bool ShowGrid
    {
        get => _showGrid;
        set
        {
            _showGrid = value;
            InvalidateVisual();
        }
    }

    public override void Render(DrawingContext context)
    {
        var picture = Board.Picture;
        var view = _drawing.View;
        var area = new Rect(0, 0, picture.Width * Zoom, picture.Height * Zoom);
        context.FillRectangle(Paper, area);
        var square = 8 * Zoom;
        for (var y = 0; y * 8 < picture.Height; y++)
        {
            for (var x = y % 2; x * 8 < picture.Width; x += 2) context.FillRectangle(PaperDark, new Rect(x * square, y * square, square, square).Intersect(area));
        }

        if (ShowCharacter) Put(view.Character, CharacterOpacity);
        if (ShowOriginal) Put(view.Original, OriginalOpacity);
        Put(picture, 1);
        if (ShowGrid && Zoom >= GridFrom)
        {
            for (var x = 1; x < picture.Width; x++) context.DrawLine(GridPen, new Point(x * Zoom + 0.5, 0), new Point(x * Zoom + 0.5, area.Height));
            for (var y = 1; y < picture.Height; y++) context.DrawLine(GridPen, new Point(0, y * Zoom + 0.5), new Point(area.Width, y * Zoom + 0.5));
        }

        if (Board.Mirror) context.DrawLine(MirrorPen, new Point(area.Width / 2, 0), new Point(area.Width / 2, area.Height));
        if (Board.Selection is { } chosen) Frame(new Rect(chosen.X * Zoom, chosen.Y * Zoom, chosen.Width * Zoom, chosen.Height * Zoom));
        if (_over is not { } over || Board.Tool is DrawingTool.Select) return;
        var size = Board.Tool is DrawingTool.Fill or DrawingTool.Pick ? 1 : Board.Size;
        var back = (size - 1) / 2;
        Frame(new Rect((over.X - back) * Zoom, (over.Y - back) * Zoom, size * Zoom, size * Zoom));

        void Put(ClientPicture? shown, double opacity)
        {
            if (shown is null) return;
            using (context.PushOpacity(opacity)) context.DrawImage(GmBitmaps.Of(shown), new Rect(0, 0, shown.Width, shown.Height), area);
        }

        void Frame(Rect box)
        {
            var line = new Rect(box.X + 0.5, box.Y + 0.5, Math.Max(1, box.Width), Math.Max(1, box.Height));
            context.DrawRectangle(null, DarkPen, line);
            context.DrawRectangle(null, LightPen, line);
        }
    }

    protected override Size MeasureOverride(Size availableSize) => new(Board.Picture.Width * Zoom, Board.Picture.Height * Zoom);

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnPointerPressed(e);
        Focus();
        var point = e.GetCurrentPoint(this);
        var (x, y) = At(point.Position);
        if (point.Properties.IsRightButtonPressed) Board.Press(x, y, DrawingTool.Pick);
        else if (point.Properties.IsLeftButtonPressed) Board.Press(x, y);
        else return;
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnPointerMoved(e);
        var at = At(e.GetPosition(this));
        if (_over == at) return;
        _over = at;
        Board.Drag(at.X, at.Y);
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnPointerReleased(e);
        Board.Release();
        e.Pointer.Capture(null);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        Board.Release();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _over = null;
        InvalidateVisual();
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnPointerWheelChanged(e);
        if (e.KeyModifiers.HasFlag(KeyModifiers.Shift)) return;
        Zoom += Math.Sign(e.Delta.Y);
        e.Handled = true;
    }

    private (int X, int Y) At(Point point) => ((int)Math.Floor(point.X / Zoom), (int)Math.Floor(point.Y / Zoom));

    private void Refresh()
    {
        InvalidateMeasure();
        InvalidateVisual();
    }
}
