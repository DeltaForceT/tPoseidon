using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using Avalonia.Threading;

namespace tPoseidon.Ui;

public sealed class DrillView : Control
{
    private static readonly TimeSpan Step = TimeSpan.FromMilliseconds(33);

    private readonly DrillShow _show;
    private readonly DrillArt _art = new();
    private readonly DispatcherTimer _timer;
    private readonly System.Diagnostics.Stopwatch _clock = new();

    public DrillView(int seed)
    {
        _show = new DrillShow(seed);
        IsHitTestVisible = false;
        Width = DrillShow.Width;
        Height = DrillShow.Height;
        _timer = new DispatcherTimer(Step, DispatcherPriority.Background, (_, _) =>
        {
            Time = (float)_clock.Elapsed.TotalSeconds;
            InvalidateVisual();
        });
        _timer.Stop();
    }

    public float Time { get; private set; }

    public bool Running => _timer.IsEnabled;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _clock.Start();
        _timer.Start();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _timer.Stop();
        _clock.Stop();
        base.OnDetachedFromVisualTree(e);
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        context.Custom(new Operation(new Rect(Bounds.Size), _art, _show, Time));
    }

    private sealed class Operation(Rect bounds, DrillArt art, DrillShow show, float time) : ICustomDrawOperation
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
            canvas.ClipRect(new SkiaSharp.SKRect(0, 0, (float)bounds.Width, (float)bounds.Height));
            canvas.Scale((float)bounds.Width / DrillShow.Width, (float)bounds.Height / DrillShow.Height);
            art.Draw(canvas, show, time);
            canvas.Restore();
        }
    }
}
