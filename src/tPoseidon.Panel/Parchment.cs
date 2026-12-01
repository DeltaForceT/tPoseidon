using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using SkiaSharp;

namespace tPoseidon.Panel;

public readonly record struct ScrollPose(double Travel, double Seal, double Content);

public static class ScrollMotion
{
    public static readonly TimeSpan OpenLength = TimeSpan.FromMilliseconds(700);
    public static readonly TimeSpan CloseLength = TimeSpan.FromMilliseconds(350);

    private const double SealShare = 0.26;
    private const double TravelStart = 0.1;
    private const double TravelShare = 0.62;
    private const double ContentStart = 0.64;

    public static ScrollPose Sample(double openness)
    {
        var x = Math.Clamp(openness, 0, 1);
        var seal = Smooth(Math.Clamp(x / SealShare, 0, 1));
        var travel = EaseOutQuad(Math.Clamp((x - TravelStart) / TravelShare, 0, 1));
        var content = Smooth(Math.Clamp((x - ContentStart) / (1 - ContentStart), 0, 1));
        return new ScrollPose(travel, seal, content);
    }

    public static double EaseOutCubic(double x) => 1 - Math.Pow(1 - x, 3);

    public static double EaseOutQuad(double x) => 1 - (1 - x) * (1 - x);

    public static double Smooth(double x) => x * x * (3 - 2 * x);
}

public static class ParchmentMetrics
{
    public const double HorizontalMargin = 38;
    public const double VerticalMargin = 22;
    public const double RollHeight = 34;
    public const double Overhang = 16;
    public const double ClosedOverlap = 3;
    public const double TurnDegrees = 300;
}

public static class InkPalette
{
    public static readonly FontFamily Heading = new("avares://tPoseidon.Panel/Assets/Fonts#Cinzel Decorative");
    public static readonly FontFamily Body = new("avares://tPoseidon.Panel/Assets/Fonts#Crimson Text");
    public static readonly IBrush Ink = Tokens.Brush("#3B2412");
    public static readonly IBrush Title = Tokens.Brush("#6B2A14");
    public static readonly IBrush Caption = Tokens.Brush("#8A5A2C");
    public static readonly IBrush Link = Tokens.Brush("#2C4C7C");
    public static readonly IBrush Rule = Tokens.Brush("#8A6232");
    public static readonly IBrush Wax = Tokens.Brush("#9E2A22");
    public static readonly IBrush WaxDark = Tokens.Brush("#7A1D18");
    public static readonly IBrush Cream = Tokens.Brush("#F6EAC8");
    public static readonly IBrush Tint = Tokens.Brush("#E4CB93");
    public static readonly IBrush Outline = Tokens.Brush("#5B3A1C");
}

[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1001", Justification = "Skia handles are freed by their finalizers when the draw operation is collected; the render thread may still hold the art when the control detaches.")]
public sealed class ParchmentScroll : Control
{
    public static readonly StyledProperty<double> OpennessProperty = AvaloniaProperty.Register<ParchmentScroll, double>(nameof(Openness), 1);

    private readonly ParchmentArt _art = new();

    static ParchmentScroll()
    {
        AffectsRender<ParchmentScroll>(OpennessProperty);
    }

    public double Openness
    {
        get => GetValue(OpennessProperty);
        set => SetValue(OpennessProperty, Math.Clamp(value, 0, 1));
    }

    public ScrollPose Pose => ScrollMotion.Sample(Openness);

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        var bounds = new Rect(Bounds.Size);
        context.DrawRectangle(Brushes.Transparent, null, bounds);
        context.Custom(new ScrollOperation(bounds, _art, Pose));
    }

    private sealed class ScrollOperation(Rect bounds, ParchmentArt art, ScrollPose pose) : ICustomDrawOperation
    {
        public Rect Bounds => bounds;

        public bool Equals(ICustomDrawOperation? other) => false;

        public bool HitTest(Point p) => bounds.Contains(p);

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
            art.Draw(lease.SkCanvas, (float)bounds.Width, (float)bounds.Height, pose);
        }
    }
}

public sealed class WaxSeal : Control
{
    public WaxSeal()
    {
        IsHitTestVisible = false;
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        context.Custom(new SealOperation(new Rect(Bounds.Size)));
    }

    private sealed class SealOperation(Rect bounds) : ICustomDrawOperation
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
            SealArt.Draw(lease.SkCanvas, (float)(bounds.Width / 2), (float)(bounds.Height / 2), (float)(Math.Min(bounds.Width, bounds.Height) / 2 - 3), -8, 1);
        }
    }
}

public sealed class Flourish : Control
{
    private static readonly Geometry Half = Geometry.Parse(
        "M -14 0 L -92 0 M -92 0 C -104 0 -108 -9 -100 -10 C -94 -11 -93 -4 -99 -4 " +
        "M -26 0 C -34 -8 -50 -8 -60 -2 C -50 -4 -38 -3 -26 0 Z " +
        "M -26 0 C -34 8 -50 8 -60 2 C -50 4 -38 3 -26 0 Z " +
        "M -66 0 C -72 -6 -80 -6 -86 -2 M -66 0 C -72 6 -80 6 -86 2");

    private static readonly Geometry Diamond = Geometry.Parse("M -7 0 L 0 -5 L 7 0 L 0 5 Z");

    public Flourish()
    {
        Width = 220;
        Height = 22;
        IsHitTestVisible = false;
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        var pen = new Pen(InkPalette.Rule, 1.2, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
        var centre = Matrix.CreateTranslation(Bounds.Width / 2, Bounds.Height / 2);
        using (context.PushTransform(centre))
        {
            context.DrawGeometry(InkPalette.Rule, pen, Half);
            using (context.PushTransform(Matrix.CreateScale(-1, 1)))
            {
                context.DrawGeometry(InkPalette.Rule, pen, Half);
            }

            context.DrawGeometry(InkPalette.Wax, new Pen(InkPalette.WaxDark, 1), Diamond);
        }
    }
}

internal static class SealArt
{
    private const int Lobes = 18;

    private static readonly Lazy<SKPath> Blob = new(BuildBlob);
    private static readonly Lazy<SKPath> Trident = new(BuildTrident);
    private static readonly Lazy<SKPath> Heads = new(BuildHeads);

    public static void Draw(SKCanvas canvas, float cx, float cy, float radius, float rotation, float alpha)
    {
        canvas.Save();
        canvas.Translate(cx, cy);
        canvas.RotateDegrees(rotation);
        canvas.Scale(radius);
        var layered = alpha < 0.999f;
        if (layered)
        {
            using var layer = new SKPaint { Color = SKColors.White.WithAlpha((byte)(Math.Clamp(alpha, 0, 1) * 255)) };
            canvas.SaveLayer(layer);
        }

        Body(canvas);
        if (layered)
        {
            canvas.Restore();
        }

        canvas.Restore();
    }

    public static void DrawBreaking(SKCanvas canvas, float cx, float cy, float radius, float progress)
    {
        if (progress <= 0)
        {
            Draw(canvas, cx, cy, radius, -8, 1);
            return;
        }

        var fade = 1 - (float)ScrollMotion.Smooth(Math.Clamp((progress - 0.45) / 0.55, 0, 1));
        if (fade <= 0.01f)
        {
            return;
        }

        var spread = (float)ScrollMotion.EaseOutCubic(progress);
        for (var side = -1; side <= 1; side += 2)
        {
            canvas.Save();
            canvas.Translate(cx, cy);
            canvas.Scale(radius);
            canvas.Translate(side * 0.45f * spread, 0.28f * progress * progress);
            canvas.RotateDegrees(side * 16 * spread);
            using var half = HalfPlane(side);
            canvas.ClipPath(half, SKClipOperation.Intersect, true);
            canvas.RotateDegrees(-8);
            using var layer = new SKPaint { Color = SKColors.White.WithAlpha((byte)(fade * 255)) };
            canvas.SaveLayer(layer);
            Body(canvas);
            canvas.Restore();
            canvas.Restore();
        }

        DrawFlecks(canvas, cx, cy, radius, progress, fade);
    }

    private static SKPath HalfPlane(int side)
    {
        float[] xs = [0.05f, -0.12f, 0.1f, -0.08f, 0.06f, 0f];
        float[] ys = [-1.3f, -0.7f, -0.2f, 0.3f, 0.75f, 1.3f];
        var path = new SKPath();
        path.MoveTo(xs[0], ys[0]);
        for (var i = 1; i < xs.Length; i++)
        {
            path.LineTo(xs[i], ys[i]);
        }

        path.LineTo(side * 1.6f, ys[^1]);
        path.LineTo(side * 1.6f, ys[0]);
        path.Close();
        return path;
    }

    private static void DrawFlecks(SKCanvas canvas, float cx, float cy, float radius, float progress, float fade)
    {
        var rng = new Random(0x5EA1);
        using var paint = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill };
        var travel = (float)ScrollMotion.EaseOutCubic(progress);
        for (var i = 0; i < 9; i++)
        {
            var angle = (float)(rng.NextDouble() * Math.PI * 2);
            var speed = 0.9f + (float)rng.NextDouble() * 1.3f;
            var size = 0.05f + (float)rng.NextDouble() * 0.07f;
            var x = cx + MathF.Cos(angle) * speed * radius * travel;
            var y = cy + MathF.Sin(angle) * speed * radius * travel + radius * 0.9f * progress * progress;
            paint.Color = SKColor.Parse("#9E2A22").WithAlpha((byte)(Math.Clamp(fade * 1.4f, 0, 1) * 230));
            canvas.Save();
            canvas.Translate(x, y);
            canvas.RotateDegrees(angle * 57.3f + progress * 220);
            canvas.DrawRect(-size * radius, -size * radius * 0.6f, size * radius * 2, size * radius * 1.2f, paint);
            canvas.Restore();
        }
    }

    private static void Body(SKCanvas canvas)
    {
        var blob = Blob.Value;
        using (var shadow = new SKPaint { IsAntialias = true, Color = SKColors.Black.WithAlpha(120), MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 0.09f) })
        {
            canvas.Save();
            canvas.Translate(0.05f, 0.1f);
            canvas.DrawPath(blob, shadow);
            canvas.Restore();
        }

        using (var fill = new SKPaint { IsAntialias = true })
        {
            fill.Shader = SKShader.CreateRadialGradient(new SKPoint(-0.32f, -0.38f), 1.5f, [SKColor.Parse("#D2564A"), SKColor.Parse("#9E2A22"), SKColor.Parse("#6E1914")], [0, 0.55f, 1], SKShaderTileMode.Clamp);
            canvas.DrawPath(blob, fill);
        }

        using (var rim = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 0.06f, Color = SKColor.Parse("#5E1410").WithAlpha(210) })
        {
            canvas.DrawPath(blob, rim);
        }

        using var ring = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 0.075f };
        ring.Color = SKColor.Parse("#611611").WithAlpha(210);
        canvas.DrawCircle(0.018f, 0.022f, 0.68f, ring);
        ring.Color = SKColor.Parse("#E37B6C").WithAlpha(150);
        canvas.DrawCircle(-0.02f, -0.024f, 0.68f, ring);

        using (var inner = new SKPaint { IsAntialias = true })
        {
            inner.Shader = SKShader.CreateRadialGradient(new SKPoint(-0.2f, -0.25f), 0.9f, [SKColor.Parse("#B8392E").WithAlpha(180), SKColor.Parse("#8A231C").WithAlpha(60)], [0, 1], SKShaderTileMode.Clamp);
            canvas.DrawCircle(0, 0, 0.64f, inner);
        }

        Emboss(canvas, 0.035f, 0.04f, SKColor.Parse("#4F100C").WithAlpha(230));
        Emboss(canvas, -0.022f, -0.026f, SKColor.Parse("#E88A7A").WithAlpha(190));
        Emboss(canvas, 0, 0, SKColor.Parse("#A82F26"));

        using var spec = new SKPaint { IsAntialias = true, Color = SKColors.White.WithAlpha(70), MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 0.07f) };
        canvas.DrawOval(-0.42f, -0.5f, 0.28f, 0.14f, spec);
    }

    private static void Emboss(SKCanvas canvas, float dx, float dy, SKColor color)
    {
        canvas.Save();
        canvas.Translate(dx, dy);
        using var line = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 0.085f, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round, Color = color };
        canvas.DrawPath(Trident.Value, line);
        using var tips = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill, Color = color };
        canvas.DrawPath(Heads.Value, tips);
        canvas.Restore();
    }

    private static SKPath BuildBlob()
    {
        var rng = new Random(0xB10B);
        var points = new SKPoint[Lobes];
        for (var i = 0; i < Lobes; i++)
        {
            var angle = (float)(i * Math.PI * 2 / Lobes);
            var bump = i % 6 == 2 ? 1.08f : 0.93f + (float)rng.NextDouble() * 0.1f;
            points[i] = new SKPoint(MathF.Cos(angle) * bump, MathF.Sin(angle) * bump);
        }

        var path = new SKPath();
        var start = new SKPoint((points[0].X + points[^1].X) / 2, (points[0].Y + points[^1].Y) / 2);
        path.MoveTo(start);
        for (var i = 0; i < Lobes; i++)
        {
            var next = points[(i + 1) % Lobes];
            path.QuadTo(points[i], new SKPoint((points[i].X + next.X) / 2, (points[i].Y + next.Y) / 2));
        }

        path.Close();
        return path;
    }

    private static SKPath BuildTrident()
    {
        var path = new SKPath();
        path.MoveTo(0, -0.44f);
        path.LineTo(0, 0.5f);
        path.MoveTo(-0.3f, -0.34f);
        path.CubicTo(-0.3f, 0.04f, 0.3f, 0.04f, 0.3f, -0.34f);
        path.MoveTo(-0.14f, 0.5f);
        path.LineTo(0.14f, 0.5f);
        return path;
    }

    private static SKPath BuildHeads()
    {
        var path = new SKPath();
        foreach (var x in new[] { -0.3f, 0f, 0.3f })
        {
            var top = x == 0 ? -0.64f : -0.56f;
            var base_ = x == 0 ? -0.4f : -0.32f;
            path.MoveTo(x, top);
            path.LineTo(x + 0.11f, base_);
            path.LineTo(x - 0.11f, base_);
            path.Close();
        }

        return path;
    }
}

internal sealed class ParchmentArt : IDisposable
{
    private const float Pad = 14;
    private const float BandDepth = 26;
    private const float CapRadiusX = 11;

    private SKImage? _sheet;
    private SKImage? _roll;
    private SKPath? _outline;
    private SKPath? _spiral;
    private SKPath? _ragged;
    private (int Width, int Height, int Scale) _key;

    public void Dispose()
    {
        _sheet?.Dispose();
        _roll?.Dispose();
        _outline?.Dispose();
        _spiral?.Dispose();
        _ragged?.Dispose();
    }

    public void Draw(SKCanvas canvas, float width, float height, ScrollPose pose)
    {
        if (width < 8 || height < 8)
        {
            return;
        }

        var scale = Math.Max(1, MathF.Abs(canvas.TotalMatrix.ScaleX));
        Ensure(width, height, scale);
        var roll = (float)ParchmentMetrics.RollHeight;
        var mid = height / 2;
        var closedHalf = (roll - (float)ParchmentMetrics.ClosedOverlap) / 2;
        var finalTop = (float)ParchmentMetrics.VerticalMargin + roll / 2;
        var travel = (float)pose.Travel;
        var closedTop = mid - closedHalf;
        var topY = closedTop + (finalTop - closedTop) * travel;
        var bottomY = 2 * mid - topY;
        var turn = travel * (float)ParchmentMetrics.TurnDegrees;
        var sheetLeft = (float)ParchmentMetrics.HorizontalMargin;
        var sheetRight = width - sheetLeft;

        if (bottomY - topY > 0.5f)
        {
            canvas.Save();
            canvas.ClipRect(new SKRect(0, topY, width, bottomY));
            using (var paint = new SKPaint { FilterQuality = SKFilterQuality.High })
            {
                canvas.DrawImage(_sheet, new SKRect(0, 0, _sheet!.Width / (_key.Scale / 100f), _sheet.Height / (_key.Scale / 100f)), paint);
            }

            DrawBands(canvas, sheetLeft, sheetRight, topY, bottomY, roll);
            canvas.Restore();
        }

        DrawRoll(canvas, width, topY, turn);
        DrawRoll(canvas, width, bottomY, -turn);
        if (pose.Seal < 1)
        {
            SealArt.DrawBreaking(canvas, width / 2, mid, 25, (float)pose.Seal);
        }
    }

    private static SKPath Smooth(IReadOnlyList<SKPoint> points, SKPath? into = null, bool reverse = false)
    {
        var path = into ?? new SKPath();
        var list = reverse ? points.Reverse().ToArray() : [.. points];
        var first = list[0];
        if (into is null)
        {
            path.MoveTo(first);
        }
        else
        {
            path.LineTo(first);
        }

        for (var i = 1; i < list.Length - 1; i++)
        {
            path.QuadTo(list[i], new SKPoint((list[i].X + list[i + 1].X) / 2, (list[i].Y + list[i + 1].Y) / 2));
        }

        path.LineTo(list[^1]);
        return path;
    }

    private static List<SKPoint> Edge(Random rng, float x, float top, float bottom, float inward, float phase, float roughness)
    {
        var points = new List<SKPoint>();
        var y = top - 4;
        var notchLeft = 0;
        var notchLength = 0;
        var notchDepth = 0f;
        while (y < bottom + 6)
        {
            var jitter = ((float)rng.NextDouble() * 2 - 1) * 1.2f * roughness;
            var wobble = (MathF.Sin(y * 0.021f + phase) * 1.7f) + (MathF.Sin(y * 0.057f + phase * 2) * 0.8f);
            var notch = 0f;
            if (notchLeft > 0)
            {
                notch = notchDepth * MathF.Sin(MathF.PI * (notchLength - notchLeft + 1) / (notchLength + 1));
                notchLeft--;
            }
            else if (rng.NextDouble() < 0.045)
            {
                notchLength = 2 + rng.Next(2);
                notchLeft = notchLength;
                notchDepth = 3 + (float)rng.NextDouble() * 2;
            }

            points.Add(new SKPoint(x + inward * (jitter + wobble + notch), y));
            y += 7 + (((float)rng.NextDouble() * 2 - 1) * 1.5f);
        }

        return points;
    }

    private static SKPath BuildOutline(float width, float height, float inset, int seed)
    {
        var rng = new Random(seed);
        var left = (float)ParchmentMetrics.HorizontalMargin + inset;
        var right = width - (float)ParchmentMetrics.HorizontalMargin - inset;
        var top = (float)ParchmentMetrics.VerticalMargin + (float)ParchmentMetrics.RollHeight / 2;
        var bottom = height - top;
        var path = Smooth(Edge(rng, left, top, bottom, 1, 0.7f, 1));
        Smooth(Edge(rng, right, top, bottom, -1, 2.3f, 1), path, true);
        path.Close();
        return path;
    }

    private void Ensure(float width, float height, float scale)
    {
        var key = ((int)MathF.Ceiling(width), (int)MathF.Ceiling(height), (int)MathF.Ceiling(scale * 100));
        if (_sheet is not null && _key == key)
        {
            return;
        }

        _sheet?.Dispose();
        _roll?.Dispose();
        _outline?.Dispose();
        _key = key;
        var s = key.Item3 / 100f;
        _outline = BuildOutline(width, height, 0, 0x7A11);
        _sheet = BuildSheet(width, height, s);
        _roll = BuildRoll(width, s);
        _spiral ??= BuildSpiral();
        _ragged ??= BuildRagged();
    }

    private SKImage BuildSheet(float width, float height, float s)
    {
        var info = new SKImageInfo((int)MathF.Ceiling(width * s), (int)MathF.Ceiling(height * s), SKColorType.Rgba8888, SKAlphaType.Premul);
        using var surface = SKSurface.Create(info);
        var canvas = surface.Canvas;
        canvas.Clear(SKColors.Transparent);
        canvas.Scale(s);
        var path = _outline!;
        var left = (float)ParchmentMetrics.HorizontalMargin;
        var right = width - left;
        var top = (float)ParchmentMetrics.VerticalMargin + (float)ParchmentMetrics.RollHeight / 2;
        var bottom = height - top;
        var centre = new SKPoint(width / 2, top + (bottom - top) * 0.42f);
        var span = Math.Max(right - left, bottom - top);

        using (var shadow = new SKPaint { IsAntialias = true, Color = SKColors.Black.WithAlpha(120), MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 5) })
        {
            canvas.Save();
            canvas.Translate(0, 4);
            canvas.DrawPath(path, shadow);
            canvas.Restore();
        }

        using (var fill = new SKPaint { IsAntialias = true })
        {
            fill.Shader = SKShader.CreateRadialGradient(centre, span * 0.78f, [SKColor.Parse("#F1E3BF"), SKColor.Parse("#DCC08A")], [0, 1], SKShaderTileMode.Clamp);
            canvas.DrawPath(path, fill);
        }

        canvas.Save();
        canvas.ClipPath(path, SKClipOperation.Intersect, true);
        Noise(canvas, path, 0.7f, 0.7f, 4, 11, SKColor.Parse("#6B4A22"), 2.6f, -1.25f, 0.2f);
        Noise(canvas, path, 0.7f, 0.7f, 4, 29, SKColor.Parse("#FFF7DE"), -2.6f, 1.2f, 0.22f);
        Noise(canvas, path, 0.008f, 0.008f, 3, 5, SKColor.Parse("#9A6E35"), 2.2f, -0.95f, 0.3f);
        Noise(canvas, path, 0.004f, 0.004f, 2, 41, SKColor.Parse("#C79A57"), 2.0f, -0.8f, 0.3f);
        Specks(canvas, left, right, top, bottom);
        Ring(canvas, right - 150, bottom - 130, 34);
        using (var burn = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 22, Color = SKColor.Parse("#9B6B35").WithAlpha(150), MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 7) })
        {
            canvas.DrawPath(path, burn);
        }

        using (var scorch = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 6, Color = SKColor.Parse("#7A4A1E").WithAlpha(110), MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 2.5f) })
        {
            canvas.DrawPath(path, scorch);
        }

        using var rim = BuildOutline(width, height, 1.6f, 0x3C55);
        using (var fibre = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1.5f, Color = SKColor.Parse("#F7ECD0").WithAlpha(150) })
        {
            canvas.DrawPath(rim, fibre);
        }

        canvas.Restore();
        using (var line = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1.6f, Color = SKColor.Parse("#5B3A1C"), StrokeJoin = SKStrokeJoin.Round })
        {
            canvas.DrawPath(path, line);
        }

        return surface.Snapshot();
    }

    private static void Noise(SKCanvas canvas, SKPath path, float fx, float fy, int octaves, int seed, SKColor color, float gain, float bias, float strength)
    {
        float[] matrix =
        [
            0, 0, 0, 0, color.Red / 255f,
            0, 0, 0, 0, color.Green / 255f,
            0, 0, 0, 0, color.Blue / 255f,
            gain * strength, 0, 0, 0, bias * strength,
        ];
        using var filter = SKColorFilter.CreateColorMatrix(matrix);
        using var shader = SKShader.CreatePerlinNoiseFractalNoise(fx, fy, octaves, seed);
        using var paint = new SKPaint { Shader = shader, ColorFilter = filter };
        canvas.DrawPath(path, paint);
    }

    private static void Specks(SKCanvas canvas, float left, float right, float top, float bottom)
    {
        var rng = new Random(0x51CE);
        using var paint = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill };
        for (var i = 0; i < 70; i++)
        {
            var x = left + (float)rng.NextDouble() * (right - left);
            var y = top + (float)rng.NextDouble() * (bottom - top);
            var size = 0.4f + (float)rng.NextDouble() * (i % 9 == 0 ? 1.7f : 0.8f);
            paint.Color = SKColor.Parse("#5A3A1A").WithAlpha((byte)(40 + rng.Next(70)));
            canvas.DrawCircle(x, y, size, paint);
        }
    }

    private static void Ring(SKCanvas canvas, float x, float y, float radius)
    {
        using var soft = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 5, Color = SKColor.Parse("#8A5C2A").WithAlpha(30), MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 1.6f) };
        canvas.DrawCircle(x, y, radius, soft);
        using var edge = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1.1f, Color = SKColor.Parse("#7A5022").WithAlpha(38) };
        canvas.DrawCircle(x, y, radius + 1.6f, edge);
        using var fill = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill, Color = SKColor.Parse("#9A6E35").WithAlpha(9) };
        canvas.DrawCircle(x, y, radius, fill);
    }

    private static SKImage BuildRoll(float width, float s)
    {
        var rollWidth = width - 2 * (float)ParchmentMetrics.HorizontalMargin + 2 * (float)ParchmentMetrics.Overhang;
        var rollHeight = (float)ParchmentMetrics.RollHeight;
        var info = new SKImageInfo((int)MathF.Ceiling((rollWidth + 2 * Pad) * s), (int)MathF.Ceiling((rollHeight + 2 * Pad) * s), SKColorType.Rgba8888, SKAlphaType.Premul);
        using var surface = SKSurface.Create(info);
        var canvas = surface.Canvas;
        canvas.Clear(SKColors.Transparent);
        canvas.Scale(s);
        var rect = new SKRect(Pad + CapRadiusX, Pad, Pad + rollWidth - CapRadiusX, Pad + rollHeight);
        using var body = new SKPath();
        body.AddRect(rect);

        using (var shadow = new SKPaint { IsAntialias = true, Color = SKColors.Black.WithAlpha(120), MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 4) })
        {
            canvas.Save();
            canvas.Translate(0, 4.5f);
            canvas.DrawPath(body, shadow);
            canvas.Restore();
        }

        using (var fill = new SKPaint { IsAntialias = true })
        {
            fill.Shader = SKShader.CreateLinearGradient(new SKPoint(0, rect.Top), new SKPoint(0, rect.Bottom), [SKColor.Parse("#D9BE88"), SKColor.Parse("#F1E1B9"), SKColor.Parse("#F7ECCC"), SKColor.Parse("#E2CB96"), SKColor.Parse("#C0995D"), SKColor.Parse("#8E693A")], [0, 0.14f, 0.3f, 0.52f, 0.8f, 1], SKShaderTileMode.Clamp);
            canvas.DrawPath(body, fill);
        }

        canvas.Save();
        canvas.ClipPath(body, SKClipOperation.Intersect, true);
        Noise(canvas, body, 0.7f, 0.7f, 4, 11, SKColor.Parse("#6B4A22"), 2.6f, -1.25f, 0.2f);
        Noise(canvas, body, 0.7f, 0.7f, 4, 29, SKColor.Parse("#FFF7DE"), -2.6f, 1.2f, 0.12f);
        Noise(canvas, body, 0.012f, 0.8f, 3, 8, SKColor.Parse("#7A5526"), 3.0f, -1.35f, 0.07f);
        Noise(canvas, body, 0.03f, 0.03f, 3, 13, SKColor.Parse("#9A6E35"), 2.2f, -0.95f, 0.22f);

        using (var turns = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 0.9f })
        {
            var rng = new Random(0x2011);
            for (var i = 0; i < 5; i++)
            {
                var y = rect.Top + rollHeight * (0.2f + 0.17f * i) + ((float)rng.NextDouble() - 0.5f) * 1.2f;
                turns.Color = SKColor.Parse("#6E4A22").WithAlpha((byte)(14 + rng.Next(14)));
                canvas.DrawLine(rect.Left + 18, y, rect.Right - 18, y, turns);
            }
        }

        using (var ends = new SKPaint())
        {
            ends.Shader = SKShader.CreateLinearGradient(new SKPoint(rect.Left, 0), new SKPoint(rect.Right, 0), [SKColors.Black.WithAlpha(70), SKColors.Black.WithAlpha(0), SKColors.Black.WithAlpha(0), SKColors.Black.WithAlpha(70)], [0, 0.05f, 0.95f, 1], SKShaderTileMode.Clamp);
            canvas.DrawPath(body, ends);
        }

        using (var gloss = new SKPaint { IsAntialias = true })
        {
            gloss.Shader = SKShader.CreateLinearGradient(new SKPoint(0, rect.Top + rollHeight * 0.16f), new SKPoint(0, rect.Top + rollHeight * 0.44f), [SKColors.White.WithAlpha(0), SKColors.White.WithAlpha(95), SKColors.White.WithAlpha(0)], [0, 0.5f, 1], SKShaderTileMode.Clamp);
            canvas.DrawRect(rect.Left, rect.Top + rollHeight * 0.16f, rollWidth, rollHeight * 0.28f, gloss);
        }

        using (var under = new SKPaint { IsAntialias = true })
        {
            under.Shader = SKShader.CreateLinearGradient(new SKPoint(0, rect.Top + rollHeight * 0.66f), new SKPoint(0, rect.Bottom), [SKColors.Black.WithAlpha(0), SKColors.Black.WithAlpha(70)], [0, 1], SKShaderTileMode.Clamp);
            canvas.DrawRect(rect.Left, rect.Top + rollHeight * 0.66f, rollWidth, rollHeight * 0.34f, under);
        }

        canvas.Restore();
        using (var line = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1.3f, Color = SKColor.Parse("#5B3A1C").WithAlpha(235) })
        {
            canvas.DrawPath(body, line);
        }

        return surface.Snapshot();
    }

    private static SKPath BuildSpiral()
    {
        var path = new SKPath();
        const float turns = 6.4f;
        const int steps = 260;
        var radius = (float)ParchmentMetrics.RollHeight / 2;
        var rng = new Random(0x5B17);
        var wobble = 0f;
        for (var i = 0; i <= steps; i++)
        {
            var t = i / (float)steps;
            var angle = t * turns * MathF.PI * 2;
            wobble += (((float)rng.NextDouble() - 0.5f) * 0.22f) - wobble * 0.2f;
            var r = radius * (0.1f + 0.84f * t) + wobble;
            var point = new SKPoint(MathF.Cos(angle) * r, MathF.Sin(angle) * r);
            if (i == 0)
            {
                path.MoveTo(point);
            }
            else
            {
                path.LineTo(point);
            }
        }

        return path;
    }

    private static SKPath BuildRagged()
    {
        var radius = (float)ParchmentMetrics.RollHeight / 2;
        var rng = new Random(0xCA9);
        var path = new SKPath();
        const int points = 44;
        var first = SKPoint.Empty;
        for (var i = 0; i < points; i++)
        {
            var angle = i * MathF.PI * 2 / points;
            var r = radius * (0.975f + ((float)rng.NextDouble() - 0.5f) * 0.07f);
            var point = new SKPoint(MathF.Cos(angle) * r, MathF.Sin(angle) * r);
            if (i == 0)
            {
                first = point;
                path.MoveTo(point);
            }
            else
            {
                path.LineTo(point);
            }
        }

        path.LineTo(first);
        path.Close();
        return path;
    }

    private void DrawBands(SKCanvas canvas, float sheetLeft, float sheetRight, float topY, float bottomY, float roll)
    {
        canvas.Save();
        canvas.ClipPath(_outline!, SKClipOperation.Intersect, true);
        SKColor[] fade = [SKColors.Black.WithAlpha(135), SKColors.Black.WithAlpha(58), SKColors.Black.WithAlpha(0)];
        float[] stops = [0, 0.28f, 1];
        using var top = new SKPaint { Shader = SKShader.CreateLinearGradient(new SKPoint(0, topY + roll / 2), new SKPoint(0, topY + roll / 2 + BandDepth), fade, stops, SKShaderTileMode.Clamp) };
        canvas.DrawRect(sheetLeft - 4, topY + roll / 2 - 1, sheetRight - sheetLeft + 8, BandDepth + 1, top);
        using var bottom = new SKPaint { Shader = SKShader.CreateLinearGradient(new SKPoint(0, bottomY - roll / 2), new SKPoint(0, bottomY - roll / 2 - BandDepth), fade, stops, SKShaderTileMode.Clamp) };
        canvas.DrawRect(sheetLeft - 4, bottomY - roll / 2 - BandDepth, sheetRight - sheetLeft + 8, BandDepth + 1, bottom);
        canvas.Restore();
    }

    private void DrawRoll(SKCanvas canvas, float width, float centreY, float turn)
    {
        var roll = (float)ParchmentMetrics.RollHeight;
        var rollLeft = (float)(ParchmentMetrics.HorizontalMargin - ParchmentMetrics.Overhang);
        var rollWidth = width - 2 * rollLeft;
        using (var paint = new SKPaint { FilterQuality = SKFilterQuality.High })
        {
            var unit = _key.Scale / 100f;
            canvas.DrawImage(_roll, SKRect.Create(rollLeft - Pad, centreY - roll / 2 - Pad, _roll!.Width / unit, _roll.Height / unit), paint);
        }

        Cap(canvas, rollLeft + CapRadiusX, centreY, roll / 2, turn, -1);
        Cap(canvas, rollLeft + rollWidth - CapRadiusX, centreY, roll / 2, turn, 1);
    }

    private void Cap(SKCanvas canvas, float x, float y, float radius, float turn, int side)
    {
        canvas.Save();
        canvas.Translate(x, y);
        canvas.Scale(CapRadiusX / radius, 1);
        canvas.ClipPath(_ragged, SKClipOperation.Intersect, true);
        using (var paper = new SKPaint { IsAntialias = true })
        {
            paper.Shader = SKShader.CreateRadialGradient(new SKPoint(-radius * 0.28f, -radius * 0.32f), radius * 1.55f, [SKColor.Parse("#F6E9C4"), SKColor.Parse("#E0C892"), SKColor.Parse("#B38B52")], [0, 0.55f, 1], SKShaderTileMode.Clamp);
            canvas.DrawCircle(0, 0, radius + 1, paper);
        }

        canvas.Save();
        canvas.RotateDegrees(turn * side);
        using (var light = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 0.8f, Color = SKColor.Parse("#FFF4D4").WithAlpha(135), StrokeCap = SKStrokeCap.Round })
        {
            canvas.Save();
            canvas.Translate(0.5f, -0.6f);
            canvas.DrawPath(_spiral, light);
            canvas.Restore();
        }

        using (var dark = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 0.95f, Color = SKColor.Parse("#5E3E1E").WithAlpha(215), StrokeCap = SKStrokeCap.Round })
        {
            canvas.DrawPath(_spiral, dark);
        }

        using (var core = new SKPaint { IsAntialias = true, Color = SKColor.Parse("#6A4620").WithAlpha(230) })
        {
            canvas.DrawCircle(0, 0, radius * 0.1f, core);
        }

        canvas.Restore();
        using (var shade = new SKPaint { IsAntialias = true })
        {
            shade.Shader = SKShader.CreateLinearGradient(new SKPoint(0, -radius), new SKPoint(0, radius), [SKColors.White.WithAlpha(46), SKColors.Black.WithAlpha(0), SKColors.Black.WithAlpha(85)], [0, 0.42f, 1], SKShaderTileMode.Clamp);
            canvas.DrawCircle(0, 0, radius + 1, shade);
        }

        canvas.Restore();
        canvas.Save();
        canvas.Translate(x, y);
        canvas.Scale(CapRadiusX / radius, 1);
        using var edge = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1.2f, Color = SKColor.Parse("#5B3A1C").WithAlpha(230), StrokeJoin = SKStrokeJoin.Round };
        canvas.DrawPath(_ragged, edge);
        canvas.Restore();
    }
}
