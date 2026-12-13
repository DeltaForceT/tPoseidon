using SkiaSharp;

namespace tPoseidon.Ui;

public readonly record struct IntroPose(float X, float Y, float Size, float Angle, float Phase, float Whirl, float Squash, float Pivot);

[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1001", Justification = "Skia paints are released by their finalizers with the painter.")]
public sealed class IntroIcon
{
    public const float ViewBox = 276;
    public const float Center = 128;

    private static readonly SKColor Navy = SKColor.Parse("#0B2A5B");

    private readonly SKPicture _picture = Record();
    private readonly SKPaint _layer = new();
    private readonly SKPaint _shine = new() { BlendMode = SKBlendMode.SrcATop, IsAntialias = true };
    private readonly SKPaint _thread = new() { BlendMode = SKBlendMode.SrcATop, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeCap = SKStrokeCap.Round, StrokeWidth = 11 };

    public void Draw(SKCanvas canvas, IntroPose pose, float alpha = 1, float glint = 0, Action<SKCanvas>? eye = null)
    {
        if (pose.Whirl > 0.35f)
        {
            DrawOnce(canvas, pose, pose.Phase - 0.8f, alpha * 0.22f * pose.Whirl, 0, null);
            DrawOnce(canvas, pose, pose.Phase - 0.4f, alpha * 0.4f * pose.Whirl, 0, null);
        }

        DrawOnce(canvas, pose, pose.Phase, alpha, glint, eye);
    }

    private void DrawOnce(SKCanvas canvas, IntroPose pose, float phase, float alpha, float glint, Action<SKCanvas>? eye)
    {
        var turn = MathF.Cos(phase);
        var side = MathF.CopySign(MathF.Max(0.16f, MathF.Abs(turn)), turn);
        canvas.Save();
        canvas.Translate(pose.X, pose.Y + pose.Squash * pose.Size * 0.42f);
        canvas.Scale(1 + pose.Squash, 1 - pose.Squash);
        canvas.RotateDegrees(pose.Angle);
        canvas.Scale(pose.Size / ViewBox * side, pose.Size / ViewBox);
        canvas.Translate(-pose.Pivot, -Center);
        _layer.Color = SKColors.White.WithAlpha((byte)(255 * Math.Clamp(alpha, 0, 1)));
        canvas.SaveLayer(_layer);
        canvas.DrawPicture(_picture);
        if (eye is null) Eye(canvas);
        else eye(canvas);
        if (pose.Whirl > 0)
        {
            _thread.Color = SKColors.White.WithAlpha((byte)(150 * pose.Whirl));
            var slide = MathF.Max(0, phase) / MathF.Tau * 46 % 46;
            for (var y = -60f; y < ViewBox + 60; y += 46)
            {
                canvas.DrawLine(-30, y + slide, 250, y + slide + 62, _thread);
            }

            _shine.Color = Navy.WithAlpha((byte)(70 * pose.Whirl * (1 - MathF.Abs(turn))));
            canvas.DrawRect(-30, -30, ViewBox + 60, ViewBox + 60, _shine);
        }

        if (glint is > 0 and < 1)
        {
            var x = -60 + (ViewBox + 120) * glint;
            canvas.RotateDegrees(22, x, Center);
            using var shader = SKShader.CreateLinearGradient(new SKPoint(x - 26, 0), new SKPoint(x + 26, 0), [SKColors.White.WithAlpha(0), SKColors.White, SKColors.White.WithAlpha(0)], [0, 0.5f, 1], SKShaderTileMode.Clamp);
            _shine.Shader = shader;
            _shine.Color = SKColors.White;
            canvas.DrawRect(x - 26, -120, 52, ViewBox + 240, _shine);
            _shine.Shader = null;
        }

        canvas.Restore();
        canvas.Restore();
    }

    private static void Eye(SKCanvas canvas)
    {
        Disc(canvas, 146, 128, 12, SKColor.Parse("#F2FDFF"));
        Disc(canvas, 142, 124, 3.5f, SKColors.White);
    }

    private static SKPicture Record()
    {
        using var body = Gradient(4, 240, ("#A8F0FA", 0), ("#5CD6EE", 0.3f), ("#2FA8E6", 0.7f), ("#0D47A1", 1));
        using var arms = Gradient(14, 230, ("#E2FCFF", 0), ("#A8F0FA", 0.4f), ("#5CD6EE", 1));
        using var water = SKShader.CreateLinearGradient(new SKPoint(18, 0), new SKPoint(238, 0), [SKColor.Parse("#5CD6EE"), SKColor.Parse("#2FA8E6")], [0, 1], SKShaderTileMode.Clamp);
        const string left = "M89 92 H42 Q30 92 30 80 V58";
        const string right = "M160 92 V58";
        const string shaft = "M89 212 V64";
        const string bowl = "M89 92 H146 C176 92 192 108 192 128 C192 148 176 164 146 164 H89";
        const string leftTip = "M30 24 L46 62 Q30 54 14 62 Z";
        const string rightTip = "M160 24 L176 62 Q160 54 144 62 Z";
        const string middleTip = "M89 6 L118 66 Q89 55 60 66 Z";
        const string wave = "M18 226 Q50 206 82 226 Q114 246 146 226 Q178 206 210 226";
        using var recorder = new SKPictureRecorder();
        var canvas = recorder.BeginRecording(new SKRect(-20, -20, ViewBox, ViewBox));
        canvas.Save();
        canvas.ClipRect(new SKRect(-20, -20, ViewBox, 240.5f));
        Line(canvas, left, Navy, null, 32);
        Line(canvas, right, Navy, null, 30);
        Line(canvas, shaft, Navy, null, 50);
        Line(canvas, bowl, Navy, null, 42);
        Line(canvas, leftTip, Navy, null, 12, true);
        Line(canvas, rightTip, Navy, null, 12, true);
        Line(canvas, middleTip, Navy, null, 12, true);
        Line(canvas, left, default, arms, 20);
        Line(canvas, right, default, arms, 18);
        Line(canvas, leftTip, default, arms, 2, true);
        Line(canvas, rightTip, default, arms, 2, true);
        Line(canvas, shaft, default, body, 38);
        Line(canvas, bowl, default, body, 30);
        Line(canvas, middleTip, default, body, 2, true);
        Line(canvas, "M80 104 V196", SKColors.White.WithAlpha(140), null, 6);
        canvas.Restore();
        Line(canvas, wave, Navy, null, 28);
        Line(canvas, wave, default, water, 16);
        Line(canvas, "M24 220 Q40 210 56 212", SKColors.White.WithAlpha(204), null, 4);
        Bubble(canvas, 222, 52, 11, 4);
        Bubble(canvas, 238, 24, 6, 3);
        return recorder.EndRecording();
    }

    private static SKShader Gradient(float y0, float y1, params (string Color, float Offset)[] stops)
        => SKShader.CreateLinearGradient(new SKPoint(0, y0), new SKPoint(0, y1), stops.Select(s => SKColor.Parse(s.Color)).ToArray(), stops.Select(s => s.Offset).ToArray(), SKShaderTileMode.Clamp);

    private static void Line(SKCanvas canvas, string d, SKColor color, SKShader? shader, float width, bool solid = false)
    {
        using var path = SKPath.ParseSvgPathData(d);
        using var paint = new SKPaint
        {
            IsAntialias = true,
            Style = solid ? SKPaintStyle.StrokeAndFill : SKPaintStyle.Stroke,
            StrokeWidth = width,
            StrokeCap = SKStrokeCap.Round,
            StrokeJoin = SKStrokeJoin.Round,
            Color = shader is null ? color : SKColors.White,
            Shader = shader,
        };
        canvas.DrawPath(path, paint);
    }

    private static void Disc(SKCanvas canvas, float x, float y, float r, SKColor color)
    {
        using var paint = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill, Color = color };
        canvas.DrawCircle(x, y, r, paint);
    }

    private static void Bubble(SKCanvas canvas, float x, float y, float r, float width)
    {
        using var ring = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = width, Color = SKColor.Parse("#2FA8E6") };
        Disc(canvas, x, y, r, SKColors.White.WithAlpha(46));
        canvas.DrawCircle(x, y, r, ring);
        Disc(canvas, x - 0.35f * r, y - 0.35f * r, r * 0.25f, SKColors.White);
    }
}
