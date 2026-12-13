using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;

namespace tPoseidon.Panel;

public sealed class StatusGem : Control
{
    public const double Size = 20;
    private static readonly TimeSpan RippleLength = TimeSpan.FromMilliseconds(1000);
    private static readonly TimeSpan ShakeLength = TimeSpan.FromMilliseconds(500);

    private static readonly IBrush Rim = new SolidColorBrush(Color.Parse("#393163"));
    private static readonly IBrush Idle = new SolidColorBrush(Color.Parse("#CEC6E7"));
    private static readonly IBrush Busy = new SolidColorBrush(Color.Parse("#FF8421"));
    private static readonly IBrush Up = new SolidColorBrush(Color.Parse("#9CEF29"));
    private static readonly IBrush Down = new SolidColorBrush(Color.Parse("#EF4200"));
    private static readonly IBrush Shine = new SolidColorBrush(Color.FromArgb(200, 255, 255, 255));
    private static readonly Pen RimPen = new(Rim, 1.6);

    private readonly Motion _motion;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(16) };
    private readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();
    private ServerStatus _status = ServerStatus.Stopped;
    private double? _rippleAt;
    private double? _shakeAt;

    public StatusGem(Motion motion)
    {
        _motion = motion;
        Width = Size;
        Height = Size;
        IsHitTestVisible = false;
        _timer.Tick += (_, _) => Step();
    }

    public ServerStatus Status => _status;

    public bool Animating => _timer.IsEnabled;

    public void Set(ServerStatus status, bool ripple, bool shake)
    {
        _status = status;
        if (!_motion.Reduced)
        {
            var now = _clock.Elapsed.TotalSeconds;
            if (ripple)
            {
                _rippleAt = now;
            }

            if (shake)
            {
                _shakeAt = now;
            }
        }

        Step();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _timer.Stop();
        base.OnDetachedFromVisualTree(e);
    }

    private void Step()
    {
        var now = _clock.Elapsed.TotalSeconds;
        var ripple = _rippleAt is { } r && now - r < RippleLength.TotalSeconds;
        var shake = _shakeAt is { } s && now - s < ShakeLength.TotalSeconds;
        var pulse = _status == ServerStatus.Starting && !_motion.Reduced;
        if (ripple || shake || pulse)
        {
            _timer.Start();
        }
        else
        {
            _timer.Stop();
            _rippleAt = null;
            _shakeAt = null;
        }

        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        var now = _clock.Elapsed.TotalSeconds;
        var center = new Point(Size / 2, Size / 2);
        var shift = 0.0;
        if (_shakeAt is { } shake && now - shake < ShakeLength.TotalSeconds)
        {
            var p = (now - shake) / ShakeLength.TotalSeconds;
            shift = Math.Sin(p * 40) * 2 * (1 - p);
        }

        var radius = 6.5;
        if (_status == ServerStatus.Starting && !_motion.Reduced)
        {
            radius += 0.9 * Math.Sin(now * 7);
        }

        var body = _status switch
        {
            ServerStatus.Running => Up,
            ServerStatus.Starting => Busy,
            ServerStatus.Crashed => Down,
            _ => Idle,
        };
        if (_rippleAt is { } ripple && now - ripple < RippleLength.TotalSeconds)
        {
            var p = (now - ripple) / RippleLength.TotalSeconds;
            var ring = new Pen(new SolidColorBrush(Color.FromArgb((byte)(220 * (1 - p)), 0x73, 0xC6, 0xFF)), 2);
            context.DrawEllipse(null, ring, center, 7 + 3 * p, 7 + 3 * p);
        }

        center = new Point(center.X + shift, center.Y);
        context.DrawEllipse(body, RimPen, center, radius, radius);
        if (_status != ServerStatus.Stopped)
        {
            context.DrawEllipse(Shine, null, new Point(center.X - 2.2, center.Y - 2.4), 1.8, 1.4);
        }
    }
}
