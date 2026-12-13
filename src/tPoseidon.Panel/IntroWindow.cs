using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using Avalonia.Threading;
using SkiaSharp;

namespace tPoseidon.Panel;

public static class IntroLayout
{
    public const double MainWidth = 960;
    public const double MainHeight = 580;
    public const double OverlayWidth = 1120;
    public const double OverlayHeight = 920;
}

public sealed class IntroView : Control
{
    private readonly IntroPainter _painter;

    public IntroView(IntroPainter painter)
    {
        _painter = painter;
        IsHitTestVisible = false;
    }

    public float Time { get; set; }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        context.Custom(new Operation(new Rect(Bounds.Size), _painter, Time));
    }

    private sealed class Operation(Rect bounds, IntroPainter painter, float time) : ICustomDrawOperation
    {
        public Rect Bounds => bounds;

        public bool Equals(ICustomDrawOperation? other) => false;

        public bool HitTest(Point p) => false;

        public void Dispose()
        {
        }

        public void Render(ImmediateDrawingContext context)
        {
            if (context.TryGetFeature(typeof(ISkiaSharpApiLeaseFeature)) is not ISkiaSharpApiLeaseFeature feature)
            {
                return;
            }

            using var lease = feature.Lease();
            var canvas = lease.SkCanvas;
            canvas.Save();
            canvas.ClipRect(new SKRect(0, 0, (float)bounds.Width, (float)bounds.Height));
            painter.Paint(canvas, (float)bounds.Width, (float)bounds.Height, time);
            canvas.Restore();
        }
    }
}

public sealed class IntroWindow : Window
{
    private readonly Action<IntroWindow> _onHandoff;
    private readonly IntroPainter _painter;
    private readonly IntroView _view;
    private readonly IntroTiming _timing;
    private readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();
    private readonly Delegate? _subclass;
    private bool _handed;
    private bool _closing;
    private bool _boxed;
    private bool _popped;
    private bool _running;
    private IntroTarget? _target;
    private MainWindow? _main;
    private bool _holding;

    public IntroWindow(Action<IntroWindow> onHandoff, bool autoplay = true)
    {
        _onHandoff = onHandoff;
        if (OperatingSystem.IsWindows())
        {
            _subclass = new NativeWindows.SubclassProc(OnSubclass);
        }

        Width = IntroLayout.OverlayWidth;
        Height = IntroLayout.OverlayHeight;
        if (Screens.Primary is { } primary)
        {
            Width = Math.Min(Width, primary.WorkingArea.Width / primary.Scaling);
            Height = Math.Min(Height, primary.WorkingArea.Height / primary.Scaling);
        }

        CanResize = false;
        ShowInTaskbar = false;
        Topmost = true;
        SystemDecorations = SystemDecorations.None;
        WindowStartupLocation = WindowStartupLocation.Manual;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        Background = Brushes.Transparent;
        Title = Loc.T(Str.AskWindowTposeidon);
        Icon = PanelAssets.WindowIcon();
        Transitions = [new Avalonia.Animation.DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(200) }];

        _painter = new IntroPainter(Motion.Shared.Reduced);
        _timing = _painter.Timing;
        _view = new IntroView(_painter);
        Content = _view;
        PointerPressed += (_, _) => Skip();
        KeyDown += (_, e) => { if (e.Key is Key.Escape or Key.Enter or Key.Space) Skip(); };
        Activated += (_, _) => Motion.Shared.SetFocused(true);
        Opened += (_, _) =>
        {
            if (OperatingSystem.IsWindows() && _subclass is NativeWindows.SubclassProc subclass && TryGetPlatformHandle() is { } handle && !NativeWindows.Subclass(handle.Handle, subclass))
                UseBoxedFallback();
            if (ActualTransparencyLevel != WindowTransparencyLevel.Transparent)
                UseBoxedFallback();
            Activate();
            if (autoplay)
            {
                _clock.Restart();
                _running = true;
                RequestFrame();
            }
        };
    }

    public IntroTiming Timing => _timing;

    public IntroPainter Painter => _painter;

    public bool Handed => _handed;

    public bool IsClosing => _closing;

    public bool Popped => _popped;

    public int Frames { get; private set; }

    public void SkipNow() => Skip();

    public void Bind(MainWindow main, bool hold = true)
    {
        _main = main;
        _holding = hold;
        if (hold)
            main.Hold();
        else
            main.SetEmblemVisible(false);
        main.Opened += (_, _) => Aim();
        Closed += (_, _) => main.SetEmblemVisible(true);
    }

    public void Aim()
    {
        if (_main?.EmblemScreenBox() is not { } box)
            return;
        var local = this.PointToClient(new PixelPoint((int)Math.Round(box.X), (int)Math.Round(box.Y)));
        var scale = RenderScaling;
        var corner = this.PointToClient(_main.PointToScreen(default));
        var target = new IntroTarget(
            (float)local.X,
            (float)local.Y,
            (float)(box.Size / scale),
            (float)(corner.X + _main.Bounds.Width / 2),
            (float)corner.Y,
            (float)(corner.Y + _main.Bounds.Height));
        if (target == _target)
            return;
        _target = target;
        _painter.Target = target;
    }

    public void PlaceOverScreenCenter()
    {
        var screen = Screens.Primary ?? Screens.All[0];
        var area = screen.WorkingArea;
        var scale = screen.Scaling;
        var origin = new PixelPoint(
            area.X + (int)Math.Round((area.Width - IntroLayout.MainWidth * scale) / 2),
            area.Y + (int)Math.Round((area.Height - IntroLayout.MainHeight * scale) / 2));
        var dx = (int)Math.Round((Width - IntroLayout.MainWidth) / 2 * scale);
        var dy = (int)Math.Round((Height - IntroLayout.MainHeight) / 2 * scale);
        Position = new PixelPoint(origin.X - dx, origin.Y - dy);
    }

    public void UseBoxedFallback()
    {
        _boxed = true;
        Width = IntroLayout.MainWidth;
        Height = IntroLayout.MainHeight;
        Background = Tokens.Surface0;
        _painter.Boxed = true;
        PlaceOverScreenCenter();
    }

    public void Step(float seconds)
    {
        Frames++;
        _view.Time = seconds;
        _view.InvalidateVisual();
        Aim();
        if (!_popped && seconds >= _timing.PopAt)
        {
            _popped = true;
            _main?.SetEmblemVisible(true);
        }

        if (!_handed && seconds >= _timing.HandoffAt)
            Handoff();
        if (seconds >= _timing.Duration + 0.05f)
            CloseNow();
    }

    private void RequestFrame()
    {
        if (!_running || TopLevel.GetTopLevel(this) is not { } top)
            return;
        top.RequestAnimationFrame(_ =>
        {
            if (!_running)
                return;
            Step((float)_clock.Elapsed.TotalSeconds);
            RequestFrame();
        });
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private IntPtr OnSubclass(IntPtr window, uint message, IntPtr wParam, IntPtr lParam, UIntPtr id, UIntPtr data)
    {
        if (message == NativeWindows.HitTestMessage && !_boxed)
        {
            var packed = lParam.ToInt64();
            var sx = (short)(packed & 0xFFFF);
            var sy = (short)((packed >> 16) & 0xFFFF);
            var scale = RenderScaling;
            var inside = !_handed && IntroPainter.Inside((float)((sx - Position.X) / scale), (float)((sy - Position.Y) / scale), (float)Bounds.Width, (float)Bounds.Height);
            return inside ? NativeWindows.HitClient : NativeWindows.HitTransparent;
        }

        return NativeWindows.DefaultProc(window, message, wParam, lParam);
    }

    private void Handoff()
    {
        if (_handed)
            return;
        _handed = true;
        _onHandoff(this);
        if (_holding)
            _main?.Release();
    }

    private void Skip()
    {
        if (_closing)
            return;
        Handoff();
        if (!_popped)
        {
            _popped = true;
            _main?.SetEmblemVisible(true);
        }

        _closing = true;
        _running = false;
        Opacity = 0;
        DispatcherTimer.RunOnce(Close, TimeSpan.FromMilliseconds(220));
    }

    private void CloseNow()
    {
        if (_closing)
            return;
        _closing = true;
        _running = false;
        Close();
    }
}
