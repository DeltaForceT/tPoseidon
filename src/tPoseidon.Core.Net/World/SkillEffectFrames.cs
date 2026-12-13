using tPoseidon.Core.Game.Skills.Effects;

namespace tPoseidon.Core.Net.World;

public static class SkillEffectFrames
{
    public const byte EvictedNotice = 4;
    public const int StatChangeSize = 6;
    public const int EndingSize = 2;
    public const int EndedSize = 4;
    private const byte OneStat = 1;
    private const byte MarkerByte = 1;
    private const byte VisibleFlag = 0;
    private const byte FailedFlag = 1;
    private const int LongestTailSize = SkillFrames.ModeRadiusPointDurationTailSize;

    public static byte[] Started(SkillEffect effect, ushort targetEntityId)
    {
        ArgumentNullException.ThrowIfNull(effect);
        var header = SkillFrames.EffectHeader(
            effect.CasterEntityId, effect.OwnerEntityId, (ushort)effect.Kind.ActionId, effect.EsClass,
            (ushort)effect.SkillId, effect.Kind.HeaderState, effect.ObjectId);
        var tail = new PacketWriter(LongestTailSize);
        switch (effect.Kind.Tail)
        {
            case SkillEffectTail.Marker:
                tail.WriteByte(MarkerByte);
                break;
            case SkillEffectTail.SecondsThenMode:
                tail.WriteUInt16(unchecked((ushort)(effect.DurationMs / SkillEffect.MillisecondsPerSecond)));
                break;
            case SkillEffectTail.TargetThenMode:
                tail.WriteUInt16(targetEntityId);
                break;
            case SkillEffectTail.Duration:
                tail.WriteInt32(effect.DurationMs);
                break;
            case SkillEffectTail.FlagThenDuration:
                tail.WriteByte(effect.IsApplied ? VisibleFlag : FailedFlag);
                tail.WriteInt32(effect.DurationMs);
                break;
            case SkillEffectTail.ModeThenThreshold:
                tail.WriteByte((byte)effect.Mode);
                tail.WriteUInt64(BitConverter.DoubleToUInt64Bits(effect.Threshold));
                break;
            case SkillEffectTail.ModeRadiusPoint:
                tail.WriteByte((byte)effect.Mode);
                tail.WriteUInt16Field(effect.Magnitude);
                tail.WriteUInt16(effect.Point?.X ?? 0);
                tail.WriteUInt16(effect.Point?.Y ?? 0);
                break;
            case SkillEffectTail.ModeRadiusPointDuration:
                tail.WriteBytes(SkillFrames.ModeRadiusPointDurationTail(
                    (byte)effect.Mode, unchecked((ushort)effect.Magnitude), effect.Point?.X ?? 0, effect.Point?.Y ?? 0, effect.DurationMs));
                break;
            case SkillEffectTail.RadiusOnly:
                tail.WriteInt32Field(effect.Magnitude);
                break;
            case SkillEffectTail.RadiusThenSeconds:
                tail.WriteInt32Field(effect.Magnitude);
                tail.WriteInt32(effect.DurationMs / SkillEffect.MillisecondsPerSecond);
                break;
            case SkillEffectTail.ModeThenStrings:
                tail.WriteByte((byte)effect.Mode);
                foreach (var text in effect.TailStrings)
                {
                    tail.WriteBytes(text);
                    tail.WriteByte(0);
                }
                break;
            case SkillEffectTail.ModeThenPoint:
                tail.WriteByte((byte)effect.Mode);
                tail.WriteUInt16(effect.Point?.X ?? 0);
                tail.WriteUInt16(effect.Point?.Y ?? 0);
                break;
            case SkillEffectTail.ModeThenDuration:
                tail.WriteByte((byte)effect.Mode);
                tail.WriteInt32(effect.DurationMs);
                break;
            case SkillEffectTail.IntervalThenHeal:
                tail.WriteInt32(effect.TickMs);
                tail.WriteInt32Field(effect.Magnitude);
                break;
            case SkillEffectTail.ModeThenTarget:
                tail.WriteByte((byte)effect.Mode);
                tail.WriteUInt16(targetEntityId);
                break;
            case SkillEffectTail.CurrentThenMax:
                tail.WriteInt32Field(effect.Charges);
                tail.WriteInt32Field(effect.Magnitude);
                break;
            case SkillEffectTail.ChargeCount:
                tail.WriteUInt16Field(effect.Charges);
                break;
            case SkillEffectTail.RadiusPercent:
                tail.WriteUInt32(BitConverter.SingleToUInt32Bits(effect.TailFloat));
                break;
            case SkillEffectTail.ModeThenAmount:
                tail.WriteByte((byte)effect.Mode);
                tail.WriteInt32Field(effect.Magnitude);
                break;
        }
        if (effect.Kind.ModeLast) tail.WriteByte((byte)effect.Mode);
        return [.. header, .. tail.ToArray()];
    }

    public static byte[] WarpStarted(SkillEffect effect, byte mode)
    {
        ArgumentNullException.ThrowIfNull(effect);
        var tail = new PacketWriter(WarpTailSize);
        tail.WriteByte(mode);
        tail.WriteUInt16(effect.Point?.X ?? 0);
        tail.WriteUInt16(effect.Point?.Y ?? 0);
        tail.WriteUInt16Field(effect.Magnitude);
        return [.. Started(effect, effect.OwnerEntityId), .. tail.ToArray()];
    }

    public static byte[] FieldStarted(
        ushort casterEntityId, ushort holderEntityId, ushort actionId, sbyte effectClass, ushort skillId, ushort effectState,
        ushort objectId, SkillEffectMode mode, ushort radius, ushort pointX, ushort pointY, int durationMs)
    {
        if (objectId == SkillFrames.NoEffectObject) throw new ArgumentOutOfRangeException(nameof(objectId), "A field names an effect object.");
        return
        [
            .. SkillFrames.EffectHeader(casterEntityId, holderEntityId, actionId, effectClass, skillId, effectState, objectId),
            .. SkillFrames.ModeRadiusPointDurationTail((byte)mode, radius, pointX, pointY, durationMs),
        ];
    }

    public static bool FieldEndsAtOnce(SkillEffectMode mode) => mode != SkillEffectMode.Applied;

    public const int WarpTailSize = 7;
    public const int ShieldGaugeSize = 10;
    public const int ResistRecordSize = 3;

    public static byte[] MorphStats(IReadOnlyList<(int Stat, int Value)> stats)
    {
        ArgumentNullException.ThrowIfNull(stats);
        var w = new PacketWriter(1 + (StatChangeSize - 1) * stats.Count);
        w.WriteByte((byte)stats.Count);
        foreach (var (stat, value) in stats)
        {
            w.WriteByte((byte)stat);
            w.WriteInt32(value);
        }
        return w.ToArray();
    }

    public static byte[] StatsChanged(IReadOnlyList<(int Stat, int Delta)> changes)
    {
        ArgumentNullException.ThrowIfNull(changes);
        var w = new PacketWriter(1 + (StatChangeSize - 1) * changes.Count);
        w.WriteByte((byte)changes.Count);
        foreach (var (stat, delta) in changes)
        {
            w.WriteByte((byte)stat);
            w.WriteInt32(delta);
        }
        return w.ToArray();
    }

    public static byte[] ShieldGauge(ushort objectId, long current, long max)
    {
        var w = new PacketWriter(ShieldGaugeSize);
        w.WriteUInt16(objectId);
        w.WriteInt32Field(current);
        w.WriteInt32Field(max);
        return w.ToArray();
    }

    public static byte[] ResistChanged(IReadOnlyList<(byte Kind, short Value)> resists)
    {
        ArgumentNullException.ThrowIfNull(resists);
        var w = new PacketWriter(1 + ResistRecordSize * resists.Count);
        w.WriteByte((byte)resists.Count);
        foreach (var (kind, value) in resists)
        {
            w.WriteByte(kind);
            w.WriteInt16(value);
        }
        return w.ToArray();
    }

    public static byte[] StatChanged(int stat, int delta)
    {
        var w = new PacketWriter(StatChangeSize);
        w.WriteByte(OneStat);
        w.WriteByte((byte)stat);
        w.WriteInt32(delta);
        return w.ToArray();
    }

    public static byte[] Ending(int actionId)
    {
        var w = new PacketWriter(EndingSize);
        w.WriteUInt16((ushort)actionId);
        return w.ToArray();
    }

    public static byte[] Ended(ushort ownerEntityId, ushort objectId)
    {
        var w = new PacketWriter(EndedSize);
        w.WriteUInt16(ownerEntityId);
        w.WriteUInt16(objectId);
        return w.ToArray();
    }

    public static byte[] ObjectNotice(ushort objectId, uint amount)
    {
        var w = new PacketWriter(sizeof(ushort) + sizeof(uint));
        w.WriteUInt16(objectId);
        w.WriteUInt32(amount);
        return w.ToArray();
    }

    public static byte[] Evicted(int skillId) => SkillFrames.Notice(EvictedNotice, (ushort)skillId, 0);
}
