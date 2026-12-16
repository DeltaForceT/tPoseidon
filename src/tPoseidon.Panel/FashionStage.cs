using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using tPoseidon.Core.ClientArt.Outfits;

namespace tPoseidon.Panel;

public interface IStageFrames
{
    IReadOnlyList<OutfitFrame> Frames { get; }

    event Action? FramesChanged;
}

public sealed class FashionStage : Border
{
    public const int DefaultZoom = 3;
    public const int CropLeft = 30;
    public const int CropTop = 22;
    public const int ShownWidth = 120;
    public const int ShownHeight = 124;

    private readonly IStageFrames _frames;
    private readonly FashionModel? _model;
    private readonly Image _image;
    private readonly DispatcherTimer _timer = new();
    private int _frame;

    public FashionStage(FashionModel model, int zoom = DefaultZoom, bool interactive = true)
        : this(model ?? throw new ArgumentNullException(nameof(model)), zoom, interactive, model)
    {
    }

    public FashionStage(IStageFrames frames, int zoom)
        : this(frames, zoom, false, null)
    {
    }

    private FashionStage(IStageFrames frames, int zoom, bool interactive, FashionModel? model)
    {
        _frames = frames ?? throw new ArgumentNullException(nameof(frames));
        _model = model;
        Zoom = zoom;
        _image = new Image { Width = OutfitRenderer.CanvasWidth * Zoom, Height = OutfitRenderer.CanvasHeight * Zoom, Stretch = Stretch.Fill };
        Background = Tokens.Surface0;
        BorderBrush = Tokens.BorderSubtle;
        BorderThickness = new Thickness(1);
        CornerRadius = new CornerRadius(8);
        var view = new Canvas { Width = ShownWidth * Zoom, Height = ShownHeight * Zoom, ClipToBounds = true };
        Canvas.SetLeft(_image, -CropLeft * Zoom);
        Canvas.SetTop(_image, -CropTop * Zoom);
        view.Children.Add(_image);
        Child = view;
        RenderOptions.SetBitmapInterpolationMode(_image, BitmapInterpolationMode.None);
        _timer.Tick += (_, _) => Next();
        AttachedToVisualTree += (_, _) =>
        {
            _frames.FramesChanged -= Reload;
            _frames.FramesChanged += Reload;
            Restart();
        };
        DetachedFromVisualTree += (_, _) =>
        {
            _frames.FramesChanged -= Reload;
            _timer.Stop();
        };
        if (!interactive || _model is null) return;
        Cursor = new Cursor(StandardCursorType.Hand);
        PointerPressed += (_, e) =>
        {
            var at = e.GetPosition(_image);
            Press((int)(at.X / Zoom), (int)(at.Y / Zoom));
        };
        PreviewDrag.Target(this, (key, _) => _model!.PutOn(key), over => BorderBrush = over ? Tokens.Accent : Tokens.BorderSubtle, PreviewDrag.FashionFormat);
    }

    public int Zoom { get; }

    public bool Picking { get; set; }

    public event Action? Picked;

    public IImage? Picture => _image.Source;

    public void Press(int x, int y)
    {
        if (_model is null) return;
        if (Picking)
        {
            if (_model.ColorAt(x, y) is not { } color) return;
            Picking = false;
            _model.SetChange(tPoseidon.Core.ClientArt.ColorChange.From(color));
            Picked?.Invoke();
            return;
        }

        if (_model.TypeAt(x, y) is { } type) _model.SelectType(type);
    }

    private void Reload() => Dispatcher.UIThread.Post(Restart);

    private void Restart()
    {
        _timer.Stop();
        _frame = Math.Min(_frame, Math.Max(0, _frames.Frames.Count - 1));
        Show();
        if (_frames.Frames.Count > 1 && VisualRoot is not null) _timer.Start();
    }

    private void Next()
    {
        if (_frames.Frames.Count == 0) return;
        _frame = (_frame + 1) % _frames.Frames.Count;
        Show();
    }

    private void Show()
    {
        if (_frames.Frames.Count == 0)
        {
            _image.Source = null;
            return;
        }

        var frame = _frames.Frames[Math.Min(_frame, _frames.Frames.Count - 1)];
        _image.Source = GmBitmaps.Of(frame.Picture);
        _timer.Interval = TimeSpan.FromMilliseconds(frame.DelayMs);
    }
}
