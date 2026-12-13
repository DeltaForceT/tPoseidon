using SkiaSharp;

namespace tPoseidon.Ui;

[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1001", Justification = "Skia paints are released by their finalizers with the painter.")]
public sealed class DrillArt
{
    private static readonly SKColor Navy = SKColor.Parse("#0B2A5B");
    private static readonly SKColor White = SKColor.Parse("#F2FDFF");
    private static readonly SKColor Lid = SKColor.Parse("#3DB2E8");
    private static readonly SKColor Pink = SKColor.Parse("#FF6B94");
    private static readonly SKColor Light = SKColor.Parse("#F2D49A");
    private static readonly SKColor Sand = SKColor.Parse("#E2BF86");
    private static readonly SKColor Earth = SKColor.Parse("#B98A55");
    private static readonly SKColor Deep = SKColor.Parse("#8A5C36");
    private static readonly SKColor[] Soil = [Light, Sand, Earth, Deep];

    private readonly IntroIcon _icon = new();
    private readonly SKPaint _fill = new() { IsAntialias = true };
    private readonly SKPaint _line = new() { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round };
    private readonly SKPath _spiral = Spiral();

    public void Draw(SKCanvas canvas, DrillShow show, float time)
    {
        var round = show.RoundAt(time);
        var frame = show.At(time);
        Mound(canvas, back: true);
        if (frame.Mood == DrillMood.Dizzy && frame.Since >= 0) Orbit(canvas, frame, front: false);
        canvas.Save();
        canvas.ClipRect(new SKRect(-60, -80, DrillShow.Width + 60, DrillShow.Ground + 4));
        _icon.Draw(canvas, frame.Pose, eye: target => Eye(target, frame.Eye));
        canvas.Restore();
        Mound(canvas, back: false);
        Dirt(canvas, round, time - round.Start);
        if (frame.Since < 0) return;
        switch (frame.Mood)
        {
            case DrillMood.Bored: Dots(canvas, frame.Since); break;
            case DrillMood.Nod: Sparkles(canvas, frame.Since); break;
            case DrillMood.Shake: Flakes(canvas, frame.Since); break;
            case DrillMood.Topple: Dust(canvas, frame.Since - 0.92f); break;
            case DrillMood.Dizzy: Orbit(canvas, frame, front: true); break;
            default: Bubble(canvas, frame.Since); break;
        }
    }

    private void Eye(SKCanvas canvas, DrillEye eye)
    {
        const float x = 146;
        const float y = 128;
        var radius = 12 * eye.Size;
        var awake = DrillShow.Span(eye.Size, 1, 1.15f);
        if (awake > 0) Disc(canvas, x, y, radius + 5 * awake, Navy);
        Disc(canvas, x, y, radius, White);
        if (eye.Blush > 0)
        {
            Oval(canvas, 112, 160, 15, 8, Pink.WithAlpha((byte)(215 * eye.Blush)));
            Oval(canvas, 180, 160, 15, 8, Pink.WithAlpha((byte)(215 * eye.Blush)));
        }

        _line.Color = Navy;
        if (eye.Smile > 0)
        {
            _line.StrokeWidth = 6;
            using var arc = new SKPath();
            arc.MoveTo(x - radius * 0.6f, y + radius * 0.25f);
            arc.QuadTo(x, y - radius * 0.75f, x + radius * 0.6f, y + radius * 0.25f);
            canvas.DrawPath(arc, _line);
            return;
        }

        if (eye.Shut > 0)
        {
            _line.StrokeWidth = 5;
            using var arc = new SKPath();
            arc.MoveTo(x - radius * 0.65f, y);
            arc.QuadTo(x, y + radius * 0.4f, x + radius * 0.65f, y);
            canvas.DrawPath(arc, _line);
            return;
        }

        canvas.Save();
        using var ball = new SKPath();
        ball.AddCircle(x, y, radius);
        canvas.ClipPath(ball, antialias: true);
        if (eye.Spiral > 0)
        {
            canvas.Translate(x, y);
            canvas.RotateDegrees(eye.SpiralTurn);
            canvas.Scale(radius / 24);
            _line.StrokeWidth = 4.2f;
            canvas.DrawPath(_spiral, _line);
        }
        else if (awake > 0)
        {
            var pupil = 6.6f * eye.Pupil * awake;
            var px = x + eye.LookX * eye.Size * 0.7f;
            var py = y + eye.LookY * eye.Size * 0.7f;
            Disc(canvas, px, py, pupil, Navy);
            Disc(canvas, px - pupil * 0.3f, py - pupil * 0.4f, pupil * 0.36f, SKColors.White);
        }
        else
        {
            Disc(canvas, x - 4, y - 4, 3.5f, SKColors.White);
        }

        if (eye.Lid > 0)
        {
            var edge = y - radius + radius * 2 * eye.Lid;
            _fill.Color = Lid;
            canvas.DrawRect(x - radius - 2, y - radius - 2, radius * 2 + 4, edge - y + radius + 2, _fill);
            _line.StrokeWidth = 4;
            canvas.DrawLine(x - radius, edge, x + radius, edge, _line);
        }

        canvas.Restore();
    }

    private void Mound(SKCanvas canvas, bool back)
    {
        var y = DrillShow.Ground + 4;
        if (back)
        {
            Oval(canvas, DrillShow.Middle, y, 104, 12, Earth);
            Oval(canvas, DrillShow.Middle, y, 44, 6, Deep);
            return;
        }

        using var front = new SKPath();
        front.MoveTo(DrillShow.Middle - 104, y);
        front.QuadTo(DrillShow.Middle - 70, y + 5, DrillShow.Middle - 44, y);
        front.QuadTo(DrillShow.Middle, y + 12, DrillShow.Middle + 44, y);
        front.QuadTo(DrillShow.Middle + 70, y + 5, DrillShow.Middle + 104, y);
        front.QuadTo(DrillShow.Middle + 92, y + 19, DrillShow.Middle, y + 20);
        front.QuadTo(DrillShow.Middle - 92, y + 19, DrillShow.Middle - 104, y);
        front.Close();
        _fill.Color = Sand;
        canvas.DrawPath(front, _fill);
        Oval(canvas, DrillShow.Middle - 58, y + 10, 8, 2.5f, Light);
        Oval(canvas, DrillShow.Middle + 34, y + 14, 6, 2, Light);
    }

    private void Dirt(SKCanvas canvas, DrillRound round, float t)
    {
        var count = 10 + (int)(round.Speed * 7);
        for (var i = 0; i < count; i++)
        {
            var start = DrillShow.ContactAt + (DrillShow.UpAt - DrillShow.ContactAt - 0.1f) * i / count;
            var age = t - start;
            if (age is < 0 or > 0.7f) continue;
            var side = i % 2 == 0 ? 1 : -1;
            var speed = (38 + 120 * Noise(i, 1)) * (0.55f + round.Speed / 9);
            var angle = (28 + 50 * Noise(i, 2)) * MathF.PI / 180;
            var x = DrillShow.Middle + side * (16 + 12 * Noise(i, 3)) + side * MathF.Cos(angle) * speed * age;
            var y = DrillShow.Ground + 2 - MathF.Sin(angle) * speed * 1.7f * age + 420 * age * age;
            if (y > DrillShow.Ground + 12) continue;
            Chip(canvas, x, y, 3 + 5 * Noise(i, 4), age * 500 * side + i * 40, Soil[i % Soil.Length]);
        }
    }

    private void Flakes(SKCanvas canvas, float s)
    {
        for (var i = 0; i < 22; i++)
        {
            var age = s - 0.18f - 0.6f * i / 22;
            if (age is < 0 or > 0.65f) continue;
            var side = i % 2 == 0 ? 1 : -1;
            var x = DrillShow.Middle + side * (30 + 26 * Noise(i, 5)) + side * (90 + 90 * Noise(i, 6)) * age;
            var y = DrillShow.Ground - 30 - 110 * Noise(i, 7) - 50 * age + 330 * age * age;
            if (y > DrillShow.Ground + 12) continue;
            Chip(canvas, x, y, 3 + 4 * Noise(i, 8), age * 600 * side, Soil[i % Soil.Length]);
        }
    }

    private void Dust(SKCanvas canvas, float age)
    {
        if (age is < 0 or > 0.7f) return;
        var p = age / 0.7f;
        for (var i = 0; i < 7; i++)
        {
            var x = DrillShow.Middle + 20 + i * 20 + (i - 3) * 14 * p;
            Disc(canvas, x, DrillShow.Ground - 2 - 16 * p * (0.6f + Noise(i, 9)), (6 + 5 * Noise(i, 10)) * (0.5f + p), Light.WithAlpha((byte)(210 * (1 - p))));
        }
    }

    private void Dots(SKCanvas canvas, float s)
    {
        for (var i = 0; i < 3; i++)
        {
            var shown = DrillShow.Span(s, 0.45f + i * 0.28f, 0.6f + i * 0.28f) * (1 - DrillShow.Span(s, 1.75f, 1.95f));
            if (shown > 0) Disc(canvas, DrillShow.Middle + 62 + i * 17, DrillShow.Ground - 148 - i * 5, 5 * shown, Navy.WithAlpha((byte)(200 * shown)));
        }
    }

    private void Sparkles(SKCanvas canvas, float s)
    {
        (float X, float Y, float At)[] places = [(78, -128, 0.75f), (92, -92, 0.95f), (-84, -120, 0.85f)];
        foreach (var (x, y, at) in places)
        {
            var size = MathF.Sin(MathF.PI * DrillShow.Span(s, at, at + 0.5f)) * 13;
            if (size > 0.5f) Star(canvas, DrillShow.Middle + x, DrillShow.Ground + y, size, SKColor.Parse("#FFC93C"));
        }
    }

    private void Orbit(SKCanvas canvas, DrillFrame frame, bool front)
    {
        var fade = DrillShow.Span(frame.Since, 0.1f, 0.35f) * (1 - DrillShow.Span(frame.Since, 2.7f, 2.95f));
        if (fade <= 0) return;
        var head = frame.Pose.X + MathF.Sin(frame.Pose.Angle * MathF.PI / 180) * 70;
        for (var i = 0; i < 4; i++)
        {
            var turn = frame.Since * 5.2f + i * MathF.Tau / 4;
            if (MathF.Sin(turn) > 0 != front) continue;
            var x = head + MathF.Cos(turn) * 66;
            var y = DrillShow.Ground - 172 + MathF.Sin(turn) * 15;
            if (i % 2 == 0) Star(canvas, x, y, 12 * fade, SKColor.Parse("#FFC93C"));
            else Ring(canvas, x, y, 7 * fade, SKColor.Parse("#2FA8E6"));
        }
    }

    private void Bubble(SKCanvas canvas, float s)
    {
        if (s is > DrillShow.PuffAt and < DrillShow.FloatAt + 0.2f)
        {
            var p = DrillShow.Span(s, DrillShow.PuffAt, DrillShow.FloatAt + 0.2f);
            _line.StrokeWidth = 3.5f;
            _line.Color = SKColor.Parse("#8CB84A").WithAlpha((byte)(230 * (1 - p)));
            for (var i = -1; i <= 1; i++)
            {
                var y = DrillShow.Ground - 14 + i * 11;
                var from = DrillShow.Middle + 60 + 6 * p;
                canvas.DrawLine(from, y, from + 12 + 12 * p, y + i * 6, _line);
            }
        }

        var (x, yy, radius) = DrillShow.BubbleAt(MathF.Min(s, DrillShow.BurstAt));
        if (s < DrillShow.BurstAt)
        {
            if (radius <= 0) return;
            Disc(canvas, x, yy, radius, SKColor.Parse("#CBE88A").WithAlpha(150));
            Ring(canvas, x, yy, radius, SKColor.Parse("#7FA83E"));
            Oval(canvas, x - radius * 0.35f, yy - radius * 0.4f, radius * 0.26f, radius * 0.18f, SKColors.White);
            return;
        }

        var burst = DrillShow.Span(s, DrillShow.BurstAt, DrillShow.BurstAt + 0.35f);
        if (burst >= 1) return;
        _line.StrokeWidth = 5 * (1 - burst) + 2;
        _line.Color = SKColor.Parse("#7FA83E").WithAlpha((byte)(255 * (1 - burst)));
        for (var i = 0; i < 8; i++)
        {
            var angle = MathF.Tau * i / 8;
            var near = radius * (0.9f + 0.7f * burst);
            var far = radius * (1.15f + 1.25f * burst);
            canvas.DrawLine(x + MathF.Cos(angle) * near, yy + MathF.Sin(angle) * near, x + MathF.Cos(angle) * far, yy + MathF.Sin(angle) * far, _line);
        }
    }

    private void Chip(SKCanvas canvas, float x, float y, float size, float turn, SKColor color)
    {
        canvas.Save();
        canvas.Translate(x, y);
        canvas.RotateDegrees(turn);
        _fill.Color = color;
        canvas.DrawRoundRect(-size / 2, -size / 2, size, size * 0.8f, size * 0.25f, size * 0.25f, _fill);
        canvas.Restore();
    }

    private void Star(SKCanvas canvas, float x, float y, float size, SKColor color)
    {
        using var path = new SKPath();
        for (var i = 0; i < 8; i++)
        {
            var angle = MathF.Tau * i / 8 - MathF.PI / 2;
            var reach = i % 2 == 0 ? size : size * 0.36f;
            if (i == 0) path.MoveTo(x + MathF.Cos(angle) * reach, y + MathF.Sin(angle) * reach);
            else path.LineTo(x + MathF.Cos(angle) * reach, y + MathF.Sin(angle) * reach);
        }

        path.Close();
        _line.Color = Navy;
        _line.StrokeWidth = MathF.Max(1, size * 0.3f);
        canvas.DrawPath(path, _line);
        _fill.Color = color;
        canvas.DrawPath(path, _fill);
    }

    private void Ring(SKCanvas canvas, float x, float y, float radius, SKColor color)
    {
        _line.Color = color;
        _line.StrokeWidth = 3;
        canvas.DrawCircle(x, y, radius, _line);
    }

    private void Disc(SKCanvas canvas, float x, float y, float radius, SKColor color)
    {
        _fill.Color = color;
        canvas.DrawCircle(x, y, radius, _fill);
    }

    private void Oval(SKCanvas canvas, float x, float y, float width, float height, SKColor color)
    {
        _fill.Color = color;
        canvas.DrawOval(x, y, width, height, _fill);
    }

    private static float Noise(int i, int salt)
    {
        var v = MathF.Sin(i * 12.9898f + salt * 78.233f) * 43758.547f;
        return v - MathF.Floor(v);
    }

    private static SKPath Spiral()
    {
        var path = new SKPath();
        path.MoveTo(0, 0);
        for (var i = 1; i <= 70; i++)
        {
            var angle = i * 0.27f;
            var radius = angle * 1.32f;
            path.LineTo(MathF.Cos(angle) * radius, MathF.Sin(angle) * radius);
        }

        return path;
    }
}
