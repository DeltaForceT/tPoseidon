using tPoseidon.Core.Common;
namespace tPoseidon.Core.Game.Skills;

public static class KnockSkills
{
    public const int ImpellingRage = 1220;
    public const int ChargingHit = 1221;
    public const int PowerCharging = 1271;
    public const int PowerChargingDo = 1272;
    public const int MassiveAttack = 1348;

    public const string RatioColumn = "Ratio";
    public const string ApplyRatioColumn = "ApplyRatio";
    public const string RadiusColumn = "Radius";

    public const int Victims = 5;
    public const int ChargingMoveMs = 1000;
    public const int PowerChargingMoveMs = 3000;
    public const int MassiveMoveMs = 1000;
    public const int WalkStep = 16;

    private const int DistanceBase = 40;
    private const double PowerDivisor = 800.0;

    public static int HoldMsOf(int objectActionId) => objectActionId switch
    {
        ChargingHit => ChargingMoveMs,
        PowerChargingDo => PowerChargingMoveMs,
        _ => 0,
    };

    public static bool FreezesVictim(int objectActionId, bool damaged, bool holdsFreeMotion) =>
        damaged && HoldMsOf(objectActionId) > 0 && (objectActionId != PowerChargingDo || !holdsFreeMotion);

    public static bool IsSelf(int actionId) => actionId is ImpellingRage or PowerCharging;

    public static int ObjectOf(int actionId) => actionId == PowerCharging ? PowerChargingDo : ChargingHit;

    public static (int X, int Y) Destination((int X, int Y) caster, (int X, int Y) victim, int radius)
    {
        var vx = (float)(victim.X - caster.X);
        var vy = (float)(victim.Y - caster.Y);
        var length = (float)Math.Sqrt(vx * vx + vy * vy);
        if (length == 0f) return victim;
        var dx = (float)(vx / length * radius);
        var dy = (float)(vy / length * radius);
        return ((short)(int)dx + caster.X, (short)(int)dy + caster.Y);
    }

    public static (int X, int Y) Walk((int X, int Y) from, (int X, int Y) to, Func<int, int, bool> blocked)
    {
        ArgumentNullException.ThrowIfNull(blocked);
        var dx = (short)(to.X - from.X);
        var dy = (short)(to.Y - from.Y);
        var lastX = from.X;
        var lastY = from.Y;
        if (dx == 0)
        {
            var y = from.Y;
            while (y != to.Y)
            {
                y += dy < 0 ? -WalkStep : WalkStep;
                if (dy < 0 ? y < to.Y : to.Y < y) return (lastX, lastY);
                if (blocked(from.X, y)) return (lastX, lastY);
                lastY = y;
            }
            return (lastX, lastY);
        }
        if (Math.Abs((float)dy / dx) <= 1f)
        {
            var x = from.X;
            while (true)
            {
                if (dx < 0 ? x <= to.X : to.X <= x) return (lastX, lastY);
                x += dx < 0 ? -WalkStep : WalkStep;
                var y = (short)(dy * (x - from.X) / dx + from.Y);
                if (blocked(x, y)) return (lastX, lastY);
                lastX = x;
            }
        }
        var cy = from.Y;
        while (true)
        {
            if (dy < 0 ? cy <= to.Y : to.Y <= cy) return (lastX, lastY);
            cy += dy < 0 ? -WalkStep : WalkStep;
            var x = (short)(dx * (cy - from.Y) / dy + from.X);
            if (blocked(x, cy)) return (lastX, lastY);
            lastY = cy;
        }
    }

    public static T PushTarget<T>(T walked, T victimAt, bool hit, bool canMove) => hit && canMove ? walked : victimAt;

    public static int PushedDistance((int X, int Y) from, (int X, int Y) to)
    {
        double dx = to.X - from.X;
        double dy = to.Y - from.Y;
        return (short)(int)Math.Sqrt((float)(dx * dx + dy * dy));
    }

    public static long Power(long pushed, long casterHp, float ratio) => WireLimits.Saturate(unchecked((pushed + DistanceBase) * casterHp) * (double)ratio / PowerDivisor);
}
