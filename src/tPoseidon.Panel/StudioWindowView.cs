using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using tPoseidon.Core.ClientArt;
using tPoseidon.Core.Common;
using tPoseidon.Core.Translator;

namespace tPoseidon.Panel;

public sealed class StudioWindowView : Border
{
    public const int MaxZoom = 4;
    public const int GripWidth = 5;
    public const int TitleHeight = ShopPreviewSpec.FrameTop;
    public const string KoreanFont = "gulim12.fnt";

    private static readonly byte[] InkColor = [0x57, 0x57, 0x57];
    private static readonly byte[] TitleColor = [0xFF, 0xFF, 0xFF];
    private static readonly IBrush Marker = new SolidColorBrush(Color.Parse("#B35B9DFF"));
    private static readonly IBrush Chosen = new SolidColorBrush(Color.Parse("#FF6A00"));
    private static readonly IBrush ChosenFill = new SolidColorBrush(Color.Parse("#40FFB347"));
    private static readonly IBrush Hover = new SolidColorBrush(Color.Parse("#1F5BFF"));
    private static readonly IBrush Over = new SolidColorBrush(Color.Parse("#E11D48"));
    private static readonly IBrush Plain = new SolidColorBrush(Color.Parse("#7A7360"));
    private static readonly IBrush Handle = new SolidColorBrush(Color.Parse("#FFFFFF"));
    private static readonly IBrush PlainSurface = new SolidColorBrush(Color.Parse("#FFFFE1"));

    private readonly TranslationStudioModel _model;
    private readonly Canvas _canvas = new() { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
    private readonly TextBlock _empty = new() { Foreground = Tokens.TextMuted, TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Center, Margin = new Thickness(16) };
    private readonly List<Border> _hits = [];
    private readonly List<Border> _grips = [];
    private ClientArtLibrary? _library;
    private string _libraryFor = string.Empty;
    private ClientFont? _korean;
    private string _koreanFor = string.Empty;
    private readonly Dictionary<string, NriFile?> _sheets = new(StringComparer.OrdinalIgnoreCase);
    private int _zoom = 2;
    private Size _area = new(double.PositiveInfinity, double.PositiveInfinity);

    public StudioWindowView(TranslationStudioModel model)
    {
        _model = model ?? throw new ArgumentNullException(nameof(model));
        HorizontalAlignment = HorizontalAlignment.Left;
        ClipToBounds = true;
        Child = _empty;
        Refresh();
    }

    public Canvas Window => _canvas;

    public int Zoom => _zoom;

    public static int ZoomFor(int width, int height, Size area)
    {
        var fit = Math.Min(double.IsInfinity(area.Width) ? MaxZoom : area.Width / Math.Max(width, 1), double.IsInfinity(area.Height) ? MaxZoom : area.Height / Math.Max(height, 1));
        return Math.Clamp((int)Math.Floor(fit), 1, MaxZoom);
    }

    public void FitTo(Size area)
    {
        _area = area;
        if (_model.Scene is { } scene && ZoomFor(scene.Width, scene.Height, area) != _zoom)
        {
            Refresh();
        }
    }

    public IReadOnlyList<Border> Hits => _hits;

    public IReadOnlyList<Border> Grips => _grips;

    public TextBlock Empty => _empty;

    public void Refresh()
    {
        _hits.Clear();
        _grips.Clear();
        var scene = _model.Scene;
        if (scene is null)
        {
            Child = _empty;
            _empty.Text = Loc.T(_model.Session is null ? Str.StudioWindowNoClient : Str.StudioWindowNoLayout);
            Width = 320;
            Height = 120;
            return;
        }

        if (!string.Equals(_libraryFor, _model.LoadedClient, StringComparison.Ordinal))
        {
            _libraryFor = _model.LoadedClient;
            _library = ClientArt.For(_libraryFor);
            _sheets.Clear();
        }

        _zoom = ZoomFor(scene.Width, scene.Height, _area);
        _canvas.Children.Clear();
        _canvas.Width = scene.Width;
        _canvas.Height = scene.Height;
        _canvas.Background = scene.Window.Frame ? null : scene.Window.Plain ? PlainSurface : scene.Art.Count > 0 ? null : new SolidColorBrush(Color.Parse("#E4DFD3"));
        var surface = new ClientPieceSurface(() => _library) { Width = scene.Width, Height = scene.Height };
        if (scene.Window.Frame)
        {
            var common = ShopPreviewSpec.CommonSheet;
            surface.Slice9(common, ShopPreviewSpec.ActiveFrame, new PieceRect(0, 0, scene.Width, scene.Height));
            surface.Slice9(common, ShopPreviewSpec.FormBody, ShopPreviewSpec.NpcClient(scene.Width, scene.Height));
        }

        _canvas.Children.Add(surface);
        foreach (var art in scene.Art)
        {
            AddArt(art);
        }

        foreach (var text in scene.Texts)
        {
            AddText(scene, text);
        }

        Width = scene.Width * _zoom;
        Height = scene.Height * _zoom;
        _canvas.RenderTransform = new ScaleTransform(_zoom, _zoom);
        _canvas.RenderTransformOrigin = RelativePoint.TopLeft;
        Child = _canvas;
    }

    private static Image Pixels(ClientPicture picture, double x, double y)
    {
        var image = new Image { Source = GmBitmaps.Of(picture), Width = picture.Width, Height = picture.Height, Stretch = Stretch.None, IsHitTestVisible = false };
        RenderOptions.SetBitmapInterpolationMode(image, BitmapInterpolationMode.None);
        Canvas.SetLeft(image, x);
        Canvas.SetTop(image, y);
        return image;
    }

    private static ClientPicture Colored(TextMask mask, byte[] color)
    {
        var rgba = new byte[mask.Width * mask.Height * 4];
        for (var i = 0; i < mask.Pixels.Length; i++)
        {
            if (mask.Pixels[i] != 0)
            {
                rgba[i * 4] = color[0];
                rgba[i * 4 + 1] = color[1];
                rgba[i * 4 + 2] = color[2];
                rgba[i * 4 + 3] = 255;
            }
        }

        return new ClientPicture(mask.Width, mask.Height, rgba);
    }

    private void AddArt(SceneArt art)
    {
        if (Sheet(art.Nri) is not { } file || file.Animations.FirstOrDefault(animation => animation.Name == art.Animation) is not { Frames.Count: > 0 } found)
        {
            return;
        }

        if (art.Span is not { } span)
        {
            if (Frame(file, found, 0) is { } picture)
            {
                _canvas.Children.Add(Pixels(picture, art.X, art.Y));
            }

            return;
        }

        if (found.Frames.Count < 3 || Frame(file, found, 0) is not { } left || Frame(file, found, 1) is not { } middle || Frame(file, found, 2) is not { } right)
        {
            return;
        }

        var inner = Math.Max(span - left.Width - right.Width, 0);
        _canvas.Children.Add(Pixels(left, art.X, art.Y));
        if (inner > 0)
        {
            var stretched = Pixels(middle, art.X + left.Width, art.Y);
            stretched.Width = inner;
            stretched.Stretch = Stretch.Fill;
            _canvas.Children.Add(stretched);
        }

        _canvas.Children.Add(Pixels(right, art.X + left.Width + inner, art.Y));
    }

    private static ClientPicture? Frame(NriFile file, NriAnimation animation, int index)
    {
        try
        {
            return file.Compose(animation.Frames[index]);
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }

    private NriFile? Sheet(string nri)
    {
        if (_library is null)
        {
            return null;
        }

        if (_sheets.TryGetValue(nri, out var known))
        {
            return known;
        }

        NriFile? file = null;
        if (ClientFiles.Locate(ClientFiles.Combine(_libraryFor, nri)) is { } path)
        {
            try
            {
                file = NriFile.Parse(File.ReadAllBytes(path));
            }
            catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
            {
                file = null;
            }
        }

        _sheets[nri] = file;
        return file;
    }

    private TextMask? Mask(string text)
    {
        var korean = TextRules.HasHangul(text);
        ClientFont? font;
        var codePage = _model.Selected.CodePage;
        if (korean)
        {
            if (!string.Equals(_koreanFor, _libraryFor, StringComparison.Ordinal))
            {
                _koreanFor = _libraryFor;
                _korean = ClientFont.Find(_libraryFor, KoreanFont);
            }

            font = _korean;
            codePage = ClientLanguage.Korean.CodePage;
        }
        else
        {
            font = _model.Font;
        }

        return font?.Render(text, codePage);
    }

    private void AddText(WindowScene scene, SceneText text)
    {
        if (text.Place == TextPlace.List)
        {
            return;
        }

        var shown = _model.TextOf(text);
        var mask = Mask(shown);
        var selected = _model.SelectedText is { } chosen && chosen.Table == text.Table && chosen.Key == text.Key;
        var title = text.Place == TextPlace.Title;
        var left = title ? Math.Max(0, (scene.Width - (mask?.Width ?? 0)) / 2) : text.X;
        var top = title ? Math.Max(0, (TitleHeight - (mask?.Height ?? 0)) / 2) : text.Y + Math.Max(0, (text.Height - (mask?.Height ?? 0)) / 2);
        var boxWidth = title ? Math.Max(mask?.Width ?? 0, 1) : text.Width;
        var boxHeight = title ? TitleHeight : text.Height;
        var overflow = !title && mask is not null && mask.Width > text.Width;
        if (mask is not null)
        {
            _canvas.Children.Add(Pixels(Colored(mask, title ? TitleColor : InkColor), left, top));
        }

        var edge = _zoom == 1 ? 2 : 1;
        var restBrush = selected ? Chosen : overflow ? Over : title ? null : Marker;
        var restThickness = new Thickness(selected ? edge + 1 : title ? 0 : 1);
        var hit = new Border
        {
            Width = boxWidth,
            Height = boxHeight,
            Background = selected ? ChosenFill : Brushes.Transparent,
            BorderBrush = restBrush,
            BorderThickness = restThickness,
            Cursor = new Cursor(text.Movable ? StandardCursorType.SizeAll : StandardCursorType.Hand),
            Tag = text,
        };
        hit.PointerEntered += (_, _) =>
        {
            if (!selected)
            {
                hit.BorderBrush = Hover;
                hit.BorderThickness = new Thickness(edge);
                hit.Background = ChosenFill;
            }
        };
        hit.PointerExited += (_, _) =>
        {
            if (!selected)
            {
                hit.BorderBrush = restBrush;
                hit.BorderThickness = restThickness;
                hit.Background = Brushes.Transparent;
            }
        };
        ToolTip.SetTip(hit, text.Table + "." + text.Key + "\n" + text.Korean);
        Canvas.SetLeft(hit, title ? left : text.X);
        Canvas.SetTop(hit, title ? 0 : text.Y);
        Wire(hit, text);
        _hits.Add(hit);
        _canvas.Children.Add(hit);
        if (selected)
        {
            AddHandles(title ? left : text.X, title ? 0 : text.Y, boxWidth, boxHeight);
        }

        if (text.Resizable)
        {
            var grip = new Border { Width = GripWidth, Height = boxHeight, Background = selected ? Chosen : Plain, Opacity = selected ? 1 : 0.45, BorderBrush = selected ? Handle : null, BorderThickness = new Thickness(selected ? 1 : 0), Cursor = new Cursor(StandardCursorType.SizeWestEast), Tag = text };
            Canvas.SetLeft(grip, text.X + text.Width - GripWidth);
            Canvas.SetTop(grip, text.Y);
            WireGrip(grip, text);
            _grips.Add(grip);
            _canvas.Children.Add(grip);
        }
    }

    private void AddHandles(int left, int top, int width, int height)
    {
        var size = _zoom == 1 ? 4 : 3;
        foreach (var (x, y) in new[] { (left, top), (left + width, top), (left, top + height), (left + width, top + height) })
        {
            var corner = new Border { Width = size, Height = size, Background = Handle, BorderBrush = Chosen, BorderThickness = new Thickness(1), IsHitTestVisible = false };
            Canvas.SetLeft(corner, x - size / 2.0);
            Canvas.SetTop(corner, y - size / 2.0);
            _canvas.Children.Add(corner);
        }
    }

    private void Wire(Border hit, SceneText text)
    {
        Point? start = null;
        var origin = new Point(Canvas.GetLeft(hit), Canvas.GetTop(hit));
        var moved = false;
        hit.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(hit).Properties.IsLeftButtonPressed)
            {
                start = e.GetPosition(_canvas);
                moved = false;
                e.Pointer.Capture(hit);
                e.Handled = true;
            }
        };
        hit.PointerMoved += (_, e) =>
        {
            if (start is not { } from || !text.Movable)
            {
                return;
            }

            var now = e.GetPosition(_canvas);
            var dx = (int)Math.Round(now.X - from.X);
            var dy = (int)Math.Round(now.Y - from.Y);
            moved = moved || dx != 0 || dy != 0;
            Canvas.SetLeft(hit, origin.X + dx);
            Canvas.SetTop(hit, origin.Y + dy);
        };
        hit.PointerReleased += (_, e) =>
        {
            if (start is not { } from)
            {
                return;
            }

            start = null;
            e.Pointer.Capture(null);
            var now = e.GetPosition(_canvas);
            if (moved && text.Movable)
            {
                _model.Place(text, text.X + (int)Math.Round(now.X - from.X), text.Y + (int)Math.Round(now.Y - from.Y), text.Width);
            }
            else
            {
                _model.SelectText(text);
            }
        };
    }

    private void WireGrip(Border grip, SceneText text)
    {
        Point? start = null;
        grip.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(grip).Properties.IsLeftButtonPressed)
            {
                start = e.GetPosition(_canvas);
                e.Pointer.Capture(grip);
                e.Handled = true;
            }
        };
        grip.PointerMoved += (_, e) =>
        {
            if (start is { } from)
            {
                Canvas.SetLeft(grip, text.X + text.Width - GripWidth + (int)Math.Round(e.GetPosition(_canvas).X - from.X));
            }
        };
        grip.PointerReleased += (_, e) =>
        {
            if (start is not { } from)
            {
                return;
            }

            start = null;
            e.Pointer.Capture(null);
            _model.Place(text, text.X, text.Y, text.Width + (int)Math.Round(e.GetPosition(_canvas).X - from.X));
        };
    }
}
