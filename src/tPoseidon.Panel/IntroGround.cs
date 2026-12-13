using SkiaSharp;

namespace tPoseidon.Panel;

[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1001", Justification = "Skia paints are released by their finalizers with the painter.")]
public sealed class IntroGround
{
    private static readonly SKColor Night = SKColor.Parse("#393163");
    private static readonly SKColor Light = SKColor.Parse("#F2D49A");
    private static readonly SKColor Sand = SKColor.Parse("#E2BF86");
    private static readonly SKColor Earth = SKColor.Parse("#B98A55");
    private static readonly SKColor Deep = SKColor.Parse("#8A5C36");

    private sealed record Chip(float X, float Angle, float Speed, float Size, float Spin, float Start, SKColor Color);

    private readonly Chip[] _soil;
    private readonly Chip[] _rubble;
    private readonly SKPath[] _cracks;
    private readonly SKPaint _stroke = new() { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeJoin = SKStrokeJoin.Round, StrokeCap = SKStrokeCap.Round };
    private readonly SKPaint _fill = new() { IsAntialias = true, Style = SKPaintStyle.Fill };

    public IntroGround()
    {
        var random = new Random(11);
        float Between(float low, float high) => low + (high - low) * (float)random.NextDouble();
        SKColor[] soil = [Light, Sand, Earth, Deep, SKColors.White];
        _soil = Enumerable.Range(0, 56)
            .Select(i => new Chip(Between(-34, 34), Between(-155, -25), Between(230, 520), Between(8, 17), Between(-6, 6), IntroPlan.ContactAt + (IntroPlan.SunkAt - IntroPlan.ContactAt + 0.1f) * i / 56, soil[i % soil.Length]))
            .ToArray();
        _rubble = Enumerable.Range(0, 44)
            .Select(i => new Chip(Between(-46, 46), Between(25, 155), Between(40, 210), Between(7, 16), Between(-6, 6), IntroPlan.CrackAt + 0.05f + (IntroPlan.BreakAt - IntroPlan.CrackAt) * i / 44, soil[i % soil.Length]))
            .ToArray();
        _cracks = Enumerable.Range(0, 7).Select(i => Crack(MathF.PI * (i + 0.5f) / 7, Between)).ToArray();
    }

    public static void AddHole(SKPath clip, float x, float surface, float scale)
        => clip.AddOval(new SKRect(x - 62 * scale, surface - 2 * scale, x + 62 * scale, surface + 22 * scale));

    public void DrawHole(SKCanvas canvas, float t, float x, float surface, float scale)
    {
        var open = IntroPlan.OutCubic(IntroPlan.Span(t, IntroPlan.ContactAt, IntroPlan.ContactAt + 0.2f)) * (1 - IntroPlan.InOut(IntroPlan.Span(t, IntroPlan.SunkAt - 0.06f, IntroPlan.ClosedAt)));
        if (open <= 0)
        {
            return;
        }

        canvas.Save();
        canvas.Translate(x + IntroPlan.Shake(t) * scale, surface + 10 * scale);
        canvas.Scale(scale * open);
        _stroke.Color = Night;
        _stroke.StrokeWidth = 4;
        foreach (var crack in _cracks)
        {
            canvas.DrawPath(crack, _stroke);
            canvas.Save();
            canvas.Scale(1, -0.6f);
            canvas.DrawPath(crack, _stroke);
            canvas.Restore();
        }

        _fill.Color = Earth;
        canvas.DrawOval(0, 0, 74, 19, _fill);
        _stroke.StrokeWidth = 5;
        canvas.DrawOval(0, 0, 74, 19, _stroke);
        _fill.Color = Night;
        canvas.DrawOval(0, 0, 62, 12, _fill);
        canvas.Restore();
    }

    public void DrawSoil(SKCanvas canvas, float t, float x, float surface, float scale) => DrawChips(canvas, _soil, t, x, surface, scale, 1350, 1 - IntroPlan.Span(t, IntroPlan.SunkAt - 0.06f, IntroPlan.HandoffAt));

    public void DrawRubble(SKCanvas canvas, float t, float x, float ceiling, float scale) => DrawChips(canvas, _rubble, t, x, ceiling, scale, 1500, 1);

    public void DrawBreach(SKCanvas canvas, float t, float x, float ceiling, float scale)
    {
        var open = IntroPlan.OutCubic(IntroPlan.Span(t, IntroPlan.CrackAt, IntroPlan.BreakAt));
        var fade = 1 - IntroPlan.Span(t, IntroPlan.HopAt, IntroPlan.PopAt - 0.1f);
        if (open <= 0 || fade <= 0)
        {
            return;
        }

        canvas.Save();
        canvas.Translate(x, ceiling);
        canvas.Scale(scale * open);
        canvas.ClipRect(new SKRect(-400, 0, 400, 400));
        _stroke.Color = Night.WithAlpha((byte)(235 * fade));
        _stroke.StrokeWidth = 4;
        foreach (var crack in _cracks)
        {
            canvas.DrawPath(crack, _stroke);
        }

        _fill.Color = Night.WithAlpha((byte)(255 * fade));
        canvas.DrawOval(0, 0, 66, 22, _fill);
        _stroke.Color = Earth.WithAlpha((byte)(255 * fade));
        _stroke.StrokeWidth = 5;
        canvas.DrawOval(0, 0, 70, 25, _stroke);
        canvas.Restore();
    }

    public void DrawDust(SKCanvas canvas, float age, float x, float y, float scale)
    {
        if (age is <= 0 or >= 0.45f)
        {
            return;
        }

        var q = age / 0.45f;
        foreach (var i in new[] { -2, -1, 1, 2 })
        {
            var cx = x + (i * 26 + MathF.Sign(i) * 70 * IntroPlan.OutCubic(q)) * scale;
            var cy = y - (6 + 16 * q) * scale;
            var radius = (10 + 12 * q) * (Math.Abs(i) == 1 ? 1.15f : 0.8f) * scale;
            _fill.Color = SKColors.White.WithAlpha((byte)(230 * (1 - q)));
            canvas.DrawCircle(cx, cy, radius, _fill);
            _stroke.Color = Night.WithAlpha((byte)(140 * (1 - q)));
            _stroke.StrokeWidth = 2.4f * scale;
            canvas.DrawCircle(cx, cy, radius, _stroke);
        }
    }

    private void DrawChips(SKCanvas canvas, Chip[] chips, float t, float x, float y, float scale, float gravity, float strength)
    {
        foreach (var chip in chips)
        {
            var age = t - chip.Start;
            if (age is <= 0 or > 0.65f)
            {
                continue;
            }

            var rad = chip.Angle * MathF.PI / 180;
            var alpha = strength * (1 - IntroPlan.Span(age, 0.42f, 0.65f));
            canvas.Save();
            canvas.Translate(x + scale * (chip.X + MathF.Cos(rad) * chip.Speed * age), y + scale * (6 + MathF.Sin(rad) * chip.Speed * age + 0.5f * gravity * age * age));
            canvas.Scale(scale);
            canvas.RotateDegrees(chip.Spin * age * 90);
            _fill.Color = chip.Color.WithAlpha((byte)(255 * alpha));
            _stroke.Color = Night.WithAlpha((byte)(255 * alpha));
            _stroke.StrokeWidth = 2.6f;
            var rect = new SKRect(-chip.Size / 2, -chip.Size / 2.6f, chip.Size / 2, chip.Size / 2.6f);
            canvas.DrawRoundRect(rect, 2.5f, 2.5f, _fill);
            canvas.DrawRoundRect(rect, 2.5f, 2.5f, _stroke);
            canvas.Restore();
        }
    }

    private static SKPath Crack(float angle, Func<float, float, float> between)
    {
        var path = new SKPath();
        var reach = between(74, 124);
        path.MoveTo(MathF.Cos(angle) * 50, MathF.Sin(angle) * 14);
        for (var k = 1; k <= 3; k++)
        {
            var bend = angle + between(-0.22f, 0.22f);
            var length = 50 + (reach - 50) * k / 3;
            path.LineTo(MathF.Cos(bend) * length * 1.15f, MathF.Sin(bend) * length * 0.62f);
        }

        return path;
    }
}
