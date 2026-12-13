namespace tPoseidon.Ui;

public enum DrillMood
{
    Bored,
    Nod,
    Shake,
    Topple,
    Dizzy,
    Bubble,
}

public readonly record struct DrillRound(DrillMood Mood, float Start, float Speed, int Turns, float Depth)
{
    public float Length => DrillShow.ReactAt + DrillShow.ReactionOf(Mood) + DrillShow.Rest;
}

public readonly record struct DrillEye(float Size, float Lid, float LookX, float LookY, float Pupil, float Spiral, float SpiralTurn, float Smile, float Shut, float Blush)
{
    public static DrillEye Calm { get; } = new(1, 0, 0, 0, 1, 0, 0, 0, 0, 0);
}

public readonly record struct DrillFrame(DrillMood Mood, float Since, float Drilling, IntroPose Pose, DrillEye Eye);

public sealed class DrillShow
{
    public const float DownAt = 0.4f;
    public const float ContactAt = 0.5f;
    public const float UpAt = 2.0f;
    public const float ReactAt = 2.5f;
    public const float Rest = 0.35f;
    public const float Size = 170;
    public const float Ground = 250;
    public const float Middle = 170;
    public const float Width = 340;
    public const float Height = 300;
    private const float Foot = 0.46f;
    private const float Tip = 0.442f;
    private const float Center = 128;
    private const float Shaft = 89;
    private const int BubbleAtLeastEvery = 8;

    private readonly Random _random;
    private readonly Queue<DrillMood> _order;
    private readonly List<DrillRound> _rounds = [];
    private int _sinceBubble;

    public DrillShow(int seed, IEnumerable<DrillMood>? order = null)
    {
        _random = new Random(seed);
        _order = new Queue<DrillMood>(order ?? []);
    }

    public static float ReactionOf(DrillMood mood) => mood switch
    {
        DrillMood.Bored => 2.1f,
        DrillMood.Nod => 1.6f,
        DrillMood.Shake => 1.6f,
        DrillMood.Topple => 2.5f,
        DrillMood.Dizzy => 3.6f,
        _ => 5.2f,
    };

    public static (float Low, float High) SpeedOf(DrillMood mood) => mood switch
    {
        DrillMood.Bored => (0.9f, 1.3f),
        DrillMood.Nod => (2.2f, 3f),
        DrillMood.Bubble => (2.6f, 3.6f),
        DrillMood.Shake => (4f, 5f),
        DrillMood.Topple => (6f, 7f),
        _ => (9f, 11f),
    };

    public DrillRound RoundAt(float time)
    {
        if (_rounds.Count == 0) _rounds.Add(Next(0, null));
        while (_rounds[^1].Start + _rounds[^1].Length <= time) _rounds.Add(Next(_rounds[^1].Start + _rounds[^1].Length, _rounds[^1].Mood));
        return _rounds.FindLast(round => round.Start <= time);
    }

    private DrillRound Next(float start, DrillMood? last)
    {
        if (!_order.TryDequeue(out var mood))
        {
            do mood = Pick();
            while (mood == last);
        }

        _sinceBubble = mood == DrillMood.Bubble ? 0 : _sinceBubble + 1;
        var (low, high) = SpeedOf(mood);
        var speed = low + (high - low) * _random.NextSingle();
        var turns = Math.Max(1, (int)MathF.Round(speed * (UpAt - DownAt)));
        return new DrillRound(mood, start, turns / (UpAt - DownAt), turns, 0.2f + 0.028f * speed);
    }

    private DrillMood Pick()
    {
        if (_sinceBubble >= BubbleAtLeastEvery) return DrillMood.Bubble;
        return _random.Next(15) switch
        {
            < 3 => DrillMood.Bored,
            < 7 => DrillMood.Nod,
            < 10 => DrillMood.Shake,
            < 12 => DrillMood.Topple,
            < 14 => DrillMood.Dizzy,
            _ => DrillMood.Bubble,
        };
    }

    public DrillFrame At(float time)
    {
        var round = RoundAt(time);
        var t = time - round.Start;
        if (t < ReactAt) return Drill(round, t);
        var since = t - ReactAt;
        var length = ReactionOf(round.Mood);
        if (since >= length) return new DrillFrame(round.Mood, since, 0, Stand(0, 0.02f * MathF.Sin((since - length) / Rest * MathF.PI)), DrillEye.Calm);
        var frame = round.Mood switch
        {
            DrillMood.Bored => Bored(since),
            DrillMood.Nod => Nod(since),
            DrillMood.Shake => Shake(since),
            DrillMood.Topple => Topple(since),
            DrillMood.Dizzy => Dizzy(since),
            _ => Bubble(since),
        };
        var awake = Smooth(Span(since, 0, 0.16f) * (1 - Span(since, length - 0.14f, length)));
        return frame with { Eye = frame.Eye with { Size = Mix(1, frame.Eye.Size, awake) } };
    }

    private static DrillFrame Drill(DrillRound round, float t)
    {
        var flip = Smooth(Span(t, 0.12f, DownAt)) - Smooth(Span(t, UpAt, ReactAt - 0.1f));
        var crouch = MathF.Sin(MathF.PI * Span(t, 0, 0.14f));
        var hop = MathF.Sin(MathF.PI * Span(t, 0.1f, ContactAt)) * 34 + MathF.Sin(MathF.PI * Span(t, UpAt, ReactAt - 0.06f)) * 46;
        var land = MathF.Sin(MathF.PI * Span(t, ReactAt - 0.1f, ReactAt));
        var sink = Smooth(Span(t, ContactAt, UpAt - 0.25f)) * (1 - Span(t, UpAt - 0.05f, UpAt + 0.12f));
        var drilling = Span(t, ContactAt - 0.02f, ContactAt + 0.1f) * (1 - Span(t, UpAt - 0.12f, UpAt));
        var force = round.Speed / 11;
        var shake = MathF.Sin(t * 88) * (0.6f + 2.2f * force) * drilling;
        var whirl = Span(t, DownAt - 0.1f, ContactAt) * (1 - Span(t, UpAt - 0.12f, UpAt + 0.06f)) * Math.Clamp(round.Speed / 4, 0.25f, 1);
        var phase = Span(t, DownAt, UpAt) * round.Turns * MathF.Tau;
        var reach = Mix(Foot, Tip, flip) * Size;
        var pose = new IntroPose(Middle + shake, Ground - reach - hop + sink * round.Depth * Size, Size, 180 * flip, phase, whirl, 0.12f * crouch + 0.1f * land, Mix(Center, Shaft, flip));
        return new DrillFrame(round.Mood, t - ReactAt, drilling, pose, DrillEye.Calm with { Shut = whirl > 0.5f ? 1 : 0 });
    }

    private static DrillFrame Bored(float s)
    {
        var lid = 0.55f * Span(s, 0, 0.25f) * (1 - Span(s, 1.9f, 2.1f));
        var look = s < 0.9f ? Smooth(Span(s, 0.2f, 0.45f)) : 1 - 2 * Smooth(Span(s, 0.9f, 1.2f)) + Smooth(Span(s, 1.75f, 2));
        var sigh = 0.07f * MathF.Sin(MathF.PI * Span(s, 1.15f, 1.75f));
        return new DrillFrame(DrillMood.Bored, s, 0, Stand(-3 * Smooth(Span(s, 0.2f, 0.5f)) * (1 - Span(s, 1.7f, 2)), sigh), DrillEye.Calm with { Size = 1.35f, Lid = lid, LookX = 6 * look, LookY = 2 });
    }

    private static DrillFrame Nod(float s)
    {
        var nod = MathF.Max(0, MathF.Sin(Span(s, 0.15f, 1.15f) * MathF.PI * 4)) * 0.13f;
        var proud = MathF.Sin(MathF.PI * Span(s, 1.1f, 1.6f));
        return new DrillFrame(DrillMood.Nod, s, 0, Stand(5 * proud, nod - 0.05f * proud), DrillEye.Calm with { Size = 1.4f, Smile = s > 0.12f && s < 1.5f ? 1 : 0 });
    }

    private static DrillFrame Shake(float s)
    {
        var power = Span(s, 0.15f, 0.3f) * (1 - Span(s, 0.8f, 1));
        var after = s > 1 && s < 1.5f ? 1 : 0;
        return new DrillFrame(DrillMood.Shake, s, 0, Stand(MathF.Sin(s * 42) * 11 * power, 0, MathF.Sin(s * 42 + 0.6f) * 5 * power), DrillEye.Calm with { Size = 1.4f, Shut = s is > 0.1f and < 0.98f || s is > 1.18f and < 1.26f ? 1 : 0, LookY = after * -2 });
    }

    private static DrillFrame Topple(float s)
    {
        var sway = MathF.Sin(s * 11) * 9 * Span(s, 0, 0.5f) * (1 - Span(s, 0.55f, 0.65f));
        var fall = Span(s, 0.6f, 0.92f);
        var bounce = s > 0.92f ? MathF.Abs(MathF.Sin((s - 0.92f) * 13)) * 9 * MathF.Max(0, 1 - (s - 0.92f) / 0.5f) : 0;
        var rise = Back(Span(s, 1.75f, 2.15f));
        var angle = sway + (84 * fall * fall - bounce) * (1 - rise);
        var blink = s is > 1.15f and < 1.23f || s is > 1.38f and < 1.46f ? 1 : 0;
        var eye = DrillEye.Calm with { Size = 1 + 0.8f * Span(s, 0.45f, 0.7f) * (1 - Span(s, 2.2f, 2.5f)), Shut = blink, LookX = 5 * MathF.Sin(s * 9) * (1 - Span(s, 0.5f, 0.7f)), Pupil = s < 1.75f ? 0.7f : 1 };
        return new DrillFrame(DrillMood.Topple, s, 0, Stand(angle, 0, 0, MathF.Sin(MathF.PI * Span(s, 1.75f, 2.15f)) * 26), eye);
    }

    private static DrillFrame Dizzy(float s)
    {
        var power = Span(s, 0, 0.2f) * (1 - Span(s, 2.75f, 3));
        var recover = Span(s, 2.95f, 3.02f) * (1 - Span(s, 3.3f, 3.4f));
        var angle = MathF.Sin(s * 4.6f) * 16 * power + MathF.Sin(s * 46) * 8 * recover;
        var squash = 0.05f * MathF.Sin(s * 9.2f) * power;
        var eye = DrillEye.Calm with
        {
            Size = 1 + 1.45f * Back(Span(s, 0, 0.3f)) * (1 - Span(s, 2.85f, 3.05f)) * (1 + 0.07f * MathF.Sin(s * 13)),
            Spiral = s < 2.95f ? 1 : 0,
            SpiralTurn = s * 620,
            Shut = recover > 0.2f ? 1 : 0,
        };
        return new DrillFrame(DrillMood.Dizzy, s, 0, Stand(angle, squash, MathF.Cos(s * 4.6f) * 17 * power), eye);
    }

    public const float PushAt = 0.55f;
    public const float PuffAt = 0.95f;
    public const float FloatAt = 1.5f;
    public const float BurstAt = 2.85f;
    public const float ShyAt = 3.2f;
    public const float PeekAt = 4.7f;

    public static (float X, float Y, float Radius) BubbleAt(float s)
    {
        var grow = Back(Span(s, PuffAt, FloatAt));
        var rise = Span(s, FloatAt, BurstAt);
        return (
            Middle + 62 + 14 * grow + 12 * MathF.Sin(rise * 7) + 10 * rise,
            Ground - 16 - 6 * grow - 152 * Smooth(rise * 0.5f + rise * 0.5f * rise),
            (5 + 15 * grow) * (1 + 0.05f * MathF.Sin(s * 14)) * (s < PuffAt ? 0 : 1));
    }

    private static DrillFrame Bubble(float s)
    {
        var push = Span(s, PushAt, PuffAt);
        var tremble = MathF.Sin(s * 70) * 1.6f * push * (1 - Span(s, PuffAt, PuffAt + 0.1f));
        var relief = MathF.Sin(MathF.PI * Span(s, PuffAt, PuffAt + 0.3f));
        var startle = MathF.Sin(MathF.PI * Span(s, BurstAt, BurstAt + 0.28f));
        var shy = Smooth(Span(s, ShyAt, ShyAt + 0.45f)) * (1 - Back(Span(s, PeekAt, PeekAt + 0.35f)));
        var squash = 0.12f * push * (1 - Span(s, PuffAt, PuffAt + 0.08f)) - 0.1f * relief;
        var watching = Span(s, FloatAt - 0.2f, FloatAt) * (1 - Span(s, ShyAt, ShyAt + 0.2f));
        var (bubbleX, bubbleY, _) = BubbleAt(MathF.Min(s, BurstAt));
        var dx = bubbleX - (Middle + 11);
        var dy = bubbleY - (Ground - Foot * Size);
        var far = MathF.Max(1, MathF.Sqrt(dx * dx + dy * dy));
        var wide = Span(s, PushAt, PushAt + 0.15f);
        var blink = s is > 1.28f and < 1.36f || s is > 3.95f and < 4.03f || s is > 4.2f and < 4.28f ? 1 : 0;
        var eye = DrillEye.Calm with
        {
            Size = 1.3f + 0.5f * wide * (1 - Span(s, ShyAt, ShyAt + 0.3f)),
            LookX = 7 * dx / far * watching - 7 * shy,
            LookY = 7 * dy / far * watching + 2 * shy,
            Pupil = 1 - 0.45f * wide * (1 - watching) - 0.5f * startle,
            Blush = Span(s, ShyAt - 0.15f, ShyAt + 0.2f) * (1 - Span(s, 5, 5.2f)),
            Shut = blink,
            Lid = 0.3f * shy,
        };
        return new DrillFrame(DrillMood.Bubble, s, 0, Stand(-7 * shy + 3 * relief, squash, tremble - 5 * shy, 16 * startle - 46 * shy), eye);
    }

    private static IntroPose Stand(float angle, float squash, float dx = 0, float lift = 0)
    {
        var radians = angle * MathF.PI / 180;
        var foot = Foot * Size;
        var lean = MathF.Min(1, MathF.Abs(angle) / 84);
        return new IntroPose(Middle + dx + MathF.Sin(radians) * foot, Ground - MathF.Cos(radians) * foot - 0.3f * Size * lean * lean - lift, Size, angle, 0, 0, squash, Center);
    }

    public static float Span(float t, float from, float to) => Math.Clamp((t - from) / (to - from), 0, 1);

    public static float Mix(float a, float b, float p) => a + (b - a) * p;

    public static float Smooth(float x) => x * x * (3 - 2 * x);

    public static float Back(float x)
    {
        var y = x - 1;
        return x <= 0 ? 0 : 1 + 2.7f * y * y * y + 1.7f * y * y;
    }
}
