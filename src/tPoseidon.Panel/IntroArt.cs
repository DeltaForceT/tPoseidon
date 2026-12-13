using SkiaSharp;

namespace tPoseidon.Panel;

public readonly record struct IntroStage(float Scale, float X, float Y, float Width, float Height)
{
    public static IntroStage For(float width, float height)
    {
        var scale = Math.Clamp(MathF.Min(width / 980f, height / 760f), 0.45f, 1.3f);
        return new IntroStage(scale, width / 2, height / 2, width, height);
    }

    public SKRect HitBox => new(X - 260 * Scale, Y - 300 * Scale, X + 260 * Scale, Y + 220 * Scale);
}

[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1001", Justification = "Skia paints are released by their finalizers with the painter.")]
public sealed class IntroPainter
{
    private static readonly SKColor Mint = SKColor.Parse("#C4F5D6");

    private readonly IntroIcon _icon = new();
    private readonly IntroGround? _ground;
    private readonly BubbleArt _art = new();
    private readonly SKPath _clip = new();
    private readonly SKPaint _whirl = new() { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeCap = SKStrokeCap.Round };
    private readonly SKPaint _background = new() { Style = SKPaintStyle.Fill };
    private readonly IntroTiming _timing;

    public IntroPainter(bool reduced = false)
    {
        _timing = reduced ? IntroTiming.Fade : IntroTiming.Full;
        _ground = reduced ? null : new IntroGround();
    }

    public IntroTiming Timing => _timing;

    public IntroTarget? Target { get; set; }

    public bool Boxed { get; set; }

    public static IntroTarget DefaultTarget(float width, float height)
    {
        var left = (width - (float)IntroLayout.MainWidth) / 2;
        var top = (height - (float)IntroLayout.MainHeight) / 2;
        return new IntroTarget(left + 40, top + 39, 30, width / 2, top, top + (float)IntroLayout.MainHeight);
    }

    public static bool Inside(float x, float y, float width, float height) => IntroStage.For(width, height).HitBox.Contains(x, y);

    public void Paint(SKCanvas canvas, float width, float height, float t)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        var stage = IntroStage.For(width, height);
        if (Boxed)
        {
            var wash = 1 - IntroPlan.InOut(IntroPlan.Span(t, _timing.HandoffAt, _timing.HandoffAt + 0.3f));
            using var shader = SKShader.CreateLinearGradient(new SKPoint(0, 0), new SKPoint(0, height), [Mint.WithAlpha((byte)(255 * wash)), SKColor.Parse("#FFFFF7").WithAlpha((byte)(255 * wash))], [0, 1], SKShaderTileMode.Clamp);
            _background.Shader = shader;
            canvas.DrawRect(0, 0, width, height, _background);
            _background.Shader = null;
        }

        if (_ground is null)
        {
            var fade = IntroPlan.Span(t, 0, 0.28f) * (1 - IntroPlan.Span(t, _timing.PopAt, _timing.Duration));
            if (fade > 0)
            {
                _icon.Draw(canvas, new IntroPose(stage.X, stage.Y, IntroPlan.RestSize * stage.Scale, 0, 0, 0, 0, IntroIcon.Center), fade);
            }

            return;
        }

        var target = Target ?? DefaultTarget(width, height);
        var pose = IntroPlan.Pose(t, stage, target);
        if (t < IntroPlan.CrackAt)
        {
            PaintAbove(canvas, _ground, stage, pose, t);
        }
        else
        {
            PaintInside(canvas, _ground, stage, target, pose, t);
        }
    }

    private void PaintAbove(SKCanvas canvas, IntroGround ground, IntroStage stage, IntroPose pose, float t)
    {
        var surface = IntroPlan.Surface(stage);
        ground.DrawHole(canvas, t, stage.X, surface, stage.Scale);
        if (t < IntroPlan.SunkAt && pose.Size > 1)
        {
            canvas.Save();
            if (t >= IntroPlan.ContactAt)
            {
                _clip.Rewind();
                _clip.AddRect(new SKRect(-4000, -4000, 8000, surface + 10 * stage.Scale));
                IntroGround.AddHole(_clip, stage.X + IntroPlan.Shake(t) * stage.Scale, surface, stage.Scale);
                canvas.ClipPath(_clip, SKClipOperation.Intersect, true);
            }

            DrawSpinning(canvas, pose, t, IntroPlan.Span(t, 0.16f, 0.48f));
            canvas.Restore();
        }

        ground.DrawDust(canvas, t - IntroPlan.ContactAt, stage.X, surface, stage.Scale);
        ground.DrawSoil(canvas, t, stage.X, surface, stage.Scale);
    }

    private void PaintInside(SKCanvas canvas, IntroGround ground, IntroStage stage, IntroTarget target, IntroPose pose, float t)
    {
        ground.DrawBreach(canvas, t, target.Center, target.Ceiling, stage.Scale);
        if (t < IntroPlan.PopAt)
        {
            canvas.Save();
            if (t < IntroPlan.HopAt)
            {
                canvas.ClipRect(new SKRect(-4000, target.Ceiling, 8000, 8000));
            }

            DrawSpinning(canvas, pose, t, 0);
            canvas.Restore();
        }

        ground.DrawRubble(canvas, t, target.Center, target.Ceiling, stage.Scale);
        ground.DrawDust(canvas, t - IntroPlan.FloorAt, target.Center, target.Floor, stage.Scale);
        if (t >= IntroPlan.PopAt)
        {
            _art.DrawPop(canvas, target.X, target.Y, target.Size * 0.9f, IntroPlan.Span(t, IntroPlan.PopAt, IntroPlan.PopAt + IntroPlan.PopLength));
        }
    }

    private void DrawSpinning(SKCanvas canvas, IntroPose pose, float t, float glint)
    {
        DrawWhirl(canvas, pose, t, false);
        _icon.Draw(canvas, pose, 1, glint);
        DrawWhirl(canvas, pose, t, true);
    }

    private void DrawWhirl(SKCanvas canvas, IntroPose pose, float t, bool front)
    {
        if (pose.Whirl < 0.3f)
        {
            return;
        }

        _whirl.StrokeWidth = pose.Size * 0.018f;
        _whirl.Color = SKColors.White.WithAlpha((byte)(210 * pose.Whirl));
        var lean = pose.Size * 0.07f;
        for (var i = 0; i < 4; i++)
        {
            var start = (t * 1500 + i * 97) % 360;
            if (front != start < 180)
            {
                continue;
            }

            var y = pose.Y + pose.Size * (-0.28f + 0.17f * i);
            var reach = pose.Size * (0.5f - 0.05f * i);
            using var path = new SKPath();
            path.AddArc(new SKRect(pose.X - reach, y - lean, pose.X + reach, y + lean), start, 70);
            canvas.DrawPath(path, _whirl);
        }
    }
}
