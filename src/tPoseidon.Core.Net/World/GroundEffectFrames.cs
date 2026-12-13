using tPoseidon.Core.Game.Skills;
using tPoseidon.Core.Game.Skills.Effects;

namespace tPoseidon.Core.Net.World;

public static class GroundEffectFrames
{
    public const int WhirlWind = 1186;
    public const int Mine = 1192;
    public const int MonsterWarp = 1295;
    public const int MineMaster = 1267;
    public const int ElectricField = 1316;
    public const int FireField = 1353;
    public const int GaleBreak = 1357;
    public const int BreakdownGround = 1358;
    public const int WaterArea = 1369;
    public const int ThunderArea = 1371;
    public const int FireArea = 1373;
    public const int EarthArea = 1375;
    public const int WindArea = 1377;

    private const int MillisecondsPerSecond = 1000;
    private const int HeaderSize = 4;
    private const int BodyCapacity = 12;

    private static readonly HashSet<int> Shown = new()
    {
        WhirlWind, Mine, MineMaster, MonsterWarp, ElectricField, FireField, GaleBreak, BreakdownGround,
        WaterArea, ThunderArea, FireArea, EarthArea, WindArea,
    };

    public static bool IsShown(SkillEffect effect)
    {
        ArgumentNullException.ThrowIfNull(effect);
        return Shown.Contains(effect.Kind.ActionId)
            && effect.IsApplied && !effect.EndRequested && !effect.Pending
            && effect.ObjectId != SkillFrames.NoEffectObject;
    }

    public static byte[]? Appear(SkillEffect effect, (ushort X, ushort Y) position)
    {
        ArgumentNullException.ThrowIfNull(effect);
        var actionId = effect.Kind.ActionId;
        if (!Shown.Contains(actionId)) return null;
        var w = new PacketWriter(HeaderSize + BodyCapacity);
        w.WriteUInt16(effect.ObjectId);
        w.WriteUInt16((ushort)actionId);
        switch (actionId)
        {
            case ElectricField:
            case FireField:
            case BreakdownGround:
                if (!EffectBodies.TryWrite(effect, out var fieldBody)) return null;
                w.WriteBytes(fieldBody);
                break;
            case WaterArea:
            case ThunderArea:
            case FireArea:
            case EarthArea:
            case WindArea:
                w.WriteUInt16Field(effect.Magnitude);
                w.WriteUInt16(position.X);
                w.WriteUInt16(position.Y);
                break;
            case Mine:
            case MineMaster:
                w.WriteUInt16(effect.CasterEntityId);
                w.WriteUInt16(position.X);
                w.WriteUInt16(position.Y);
                break;
            case GaleBreak:
                if (effect.Action is not { } galeRow) return null;
                w.WriteUInt16(position.X);
                w.WriteUInt16(position.Y);
                w.WriteUInt16Field(galeRow.Amount(ObjectHits.RadiusColumn) ?? 0);
                w.WriteInt32((galeRow.Amount(ObjectHits.SecondsColumn) ?? 0) * MillisecondsPerSecond);
                break;
            case MonsterWarp:
                w.WriteUInt16(position.X);
                w.WriteUInt16(position.Y);
                w.WriteUInt16Field(effect.Magnitude);
                break;
            case WhirlWind:
                w.WriteUInt16(position.X);
                w.WriteUInt16(position.Y);
                w.WriteInt32Field(effect.Magnitude);
                break;
        }
        return w.ToArray();
    }
}
