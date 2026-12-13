namespace tPoseidon.Panel;

public sealed record IntroTiming(float Duration, float HandoffAt, float PopAt, bool Digs)
{
    public static IntroTiming Full { get; } = new(IntroPlan.Duration, IntroPlan.HandoffAt, IntroPlan.PopAt, true);

    public static IntroTiming Fade { get; } = new(0.9f, 0.5f, 0.5f, false);
}

public readonly record struct IntroTarget(float X, float Y, float Size, float Center, float Ceiling, float Floor);

public static class IntroPlan
{
    public const float IconIn = 0.02f;
    public const float CrouchAt = 0.4f;
    public const float JumpAt = 0.5f;
    public const float SpinAt = 0.62f;
    public const float ContactAt = 0.9f;
    public const float SunkAt = 1.42f;
    public const float ClosedAt = 1.54f;
    public const float HandoffAt = 1.48f;
    public const float CrackAt = 1.66f;
    public const float BreakAt = 2.02f;
    public const float FloorAt = 2.34f;
    public const float HopAt = 2.44f;
    public const float PopAt = 2.94f;
    public const float PopLength = 0.36f;
    public const float Duration = 3.3f;
    public const float FrameRate = 60f;
    public const float RestSize = 240f;
    public const float RoomSize = 170f;
    public const float TipReach = 0.442f;
    public const float FootReach = 0.46f;
    public const float GroundDrop = 90f;
    public const int Turns = 9;

    public static float Clamp01(float x) => Math.Clamp(x, 0, 1);

    public static float Span(float t, float from, float to) => Clamp01((t - from) / (to - from));

    public static float Mix(float a, float b, float p) => a + (b - a) * p;

    public static float OutCubic(float x) => 1 - MathF.Pow(1 - Clamp01(x), 3);

    public static float InOut(float x)
    {
        x = Clamp01(x);
        return x < 0.5f ? 4 * x * x * x : 1 - MathF.Pow(-2 * x + 2, 3) / 2;
    }

    public static float OutBack(float x)
    {
        x = Clamp01(x);
        const float c1 = 2.0f;
        const float c3 = c1 + 1;
        return 1 + c3 * MathF.Pow(x - 1, 3) + c1 * MathF.Pow(x - 1, 2);
    }

    public static float Shake(float t)
    {
        var ground = Span(t, ContactAt, ContactAt + 0.08f) * (1 - Span(t, SunkAt, ClosedAt));
        var ceiling = Span(t, CrackAt, CrackAt + 0.08f) * (1 - Span(t, BreakAt, BreakAt + 0.12f));
        return MathF.Sin(t * 92f) * 2.6f * MathF.Max(ground, ceiling);
    }

    public static float Whirl(float t) => Span(t, SpinAt, ContactAt) * (1 - Span(t, BreakAt, FloorAt));

    public static float Phase(float t)
    {
        const float up = ContactAt - SpinAt;
        const float steady = BreakAt - ContactAt;
        const float down = FloorAt - BreakAt;
        const float speed = Turns / (up / 2 + steady + down / 2);
        var a = Math.Clamp(t - SpinAt, 0, up);
        var b = Math.Clamp(t - ContactAt, 0, steady);
        var c = Math.Clamp(t - BreakAt, 0, down);
        return speed * (a * a / (2 * up) + b + c - c * c / (2 * down)) * MathF.Tau;
    }

    public static float Surface(IntroStage stage) => stage.Y + GroundDrop * stage.Scale;

    public static IntroPose Pose(float t, IntroStage stage, IntroTarget target)
    {
        var room = RoomSize * stage.Scale;
        if (t < CrackAt)
        {
            return Above(t, stage);
        }

        if (t < BreakAt)
        {
            var push = Span(t, CrackAt, BreakAt);
            var outward = push * (0.35f + 0.65f * push * push);
            return new IntroPose(target.Center + Shake(t) * stage.Scale, target.Ceiling + room * (0.8f * outward - TipReach), room, 180, Phase(t), Whirl(t), 0, 89);
        }

        var bottom = target.Floor - room * TipReach;
        if (t < HopAt)
        {
            var fall = Span(t, BreakAt, FloorAt);
            var squash = t < FloorAt ? -0.08f * fall : 0.26f * MathF.Sin(MathF.PI * Span(t, FloorAt, HopAt));
            return new IntroPose(target.Center, Mix(target.Ceiling + room * (0.8f - TipReach), bottom, fall * (0.35f + 0.65f * fall)), room, 180, Phase(t), Whirl(t), squash, 89);
        }

        var hop = Span(t, HopAt, PopAt);
        return new IntroPose(
            Mix(target.Center, target.X, InOut(hop) * 0.55f + hop * 0.45f),
            Mix(bottom, target.Y, 1 - MathF.Pow(1 - hop, 2.2f)) - MathF.Sin(MathF.PI * hop) * 46 * stage.Scale * hop,
            Mix(room, target.Size, MathF.Pow(hop, 1.6f)),
            180 + 180 * InOut(Span(hop, 0, 0.8f)),
            0,
            0,
            -0.1f * MathF.Sin(MathF.PI * Clamp01(hop * 2)),
            Mix(89, 128, hop));
    }

    private static IntroPose Above(float t, IntroStage stage)
    {
        var size = RestSize * stage.Scale;
        var jump = Span(t, JumpAt, ContactAt);
        var turn = InOut(Span(t, JumpAt, ContactAt - 0.08f));
        var crouch = Span(t, CrouchAt, JumpAt) * (1 - Span(t, JumpAt, JumpAt + 0.06f));
        var dig = Span(t, ContactAt, SunkAt);
        var hover = MathF.Sin(t * 7) * 5 * stage.Scale * Span(t, IconIn, CrouchAt) * (1 - Span(t, CrouchAt, JumpAt));
        var lift = 480 * jump * (1 - jump) * stage.Scale;
        var reach = Mix(FootReach, TipReach, turn) * size;
        return new IntroPose(
            stage.X + Shake(t) * stage.Scale,
            Surface(stage) - reach - lift - hover + size * 0.98f * dig * (0.3f + 0.7f * dig),
            size * OutBack(Span(t, IconIn, CrouchAt - 0.04f)),
            180 * turn,
            Phase(t),
            Whirl(t),
            0.16f * crouch,
            Mix(128, 89, turn));
    }
}
