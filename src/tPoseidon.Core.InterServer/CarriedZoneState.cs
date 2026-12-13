using tPoseidon.Core.Common;
using tPoseidon.Core.Net;

namespace tPoseidon.Core.InterServer;

public sealed record CarriedActionRow(string Table, int Level, IReadOnlyList<(string Column, string Value)> Columns);

public sealed record CarriedEffect(
    int ActionId,
    int SkillId,
    sbyte EsClass,
    ushort CasterEntityId,
    float Amount,
    float Flat,
    float Extra,
    float SecondAmount,
    float ThirdAmount,
    float TailFloat,
    IReadOnlyList<byte[]> TailStrings,
    long Charges,
    float Slow,
    float SetSpeed,
    double Threshold,
    long Magnitude,
    int TickMs,
    int RemainingMs,
    byte Mode,
    IReadOnlyList<(byte Kind, int Delta)> ResistDeltas,
    IReadOnlyList<(int Stat, int Delta)> FixedDeltas,
    CarriedActionRow? Action);

public sealed record CarriedSurpriseSpot(int ItemId, ushort Zone, short X, short Y, long EndsAtUnixMs, bool Treasure, bool CreviceFound);

public sealed record CarriedCrazyGauge(bool Active, int DrillId, int RemainingMs, int HalfMs, int QuarterMs, bool HalfPending, bool QuarterPending, bool LastPending, float Gauge);

public sealed record CarriedMissionRun(
    int MissionId,
    ushort ReturnMap,
    ushort ReturnX,
    ushort ReturnY,
    byte Phase,
    int WaveIndex,
    long EndsAtUnixMs,
    long ExitAtUnixMs,
    byte? Result,
    IReadOnlyList<ushort> WaveMonsters);

public sealed record CarriedFollowResume(ulong LeaderCharacterId, long UntilUnixMs);

public sealed record CarriedCooldown(int SkillId, int ElapsedMs, int TotalMs);

public sealed record CarriedSoulSeed(
    IReadOnlyList<short> Counters,
    int BuffGroup,
    int BuffMillisecondsLeft,
    int BuffStacks,
    IReadOnlyList<int> BuffValues);

public sealed class CarriedZoneState
{
    public const int MaxEffects = 64;
    public const int MaxColumns = 256;
    public const int MaxListed = 256;

    public static CarriedZoneState Empty { get; } = new();

    public long LeftAtUnixMs { get; init; }
    public ushort SourceEntityId { get; init; }
    public IReadOnlyList<CarriedEffect> Effects { get; init; } = Array.Empty<CarriedEffect>();
    public int? DisguiseShownType { get; init; }
    public CarriedSurpriseSpot? SurpriseSpot { get; init; }
    public CarriedCrazyGauge? Crazy { get; init; }
    public ushort FiestaReturnZone { get; init; }
    public CarriedMissionRun? Mission { get; init; }
    public CarriedFollowResume? FollowResume { get; init; }
    public IReadOnlyList<CarriedCooldown> Cooldowns { get; init; } = Array.Empty<CarriedCooldown>();
    public CarriedSoulSeed? SoulSeed { get; init; }

    public bool IsEmpty =>
        Effects.Count == 0 && DisguiseShownType is null && SurpriseSpot is null && Crazy is null
        && FiestaReturnZone == 0 && Mission is null && FollowResume is null && Cooldowns.Count == 0 && SoulSeed is null;

    public byte[] Encode()
    {
        var writer = new PacketWriter(256);
        writer.WriteInt64(LeftAtUnixMs);
        writer.WriteUInt16(SourceEntityId);
        writer.WriteUInt16(Checked(Effects.Count, MaxEffects));
        foreach (var effect in Effects) WriteEffect(writer, effect);
        WritePresence(writer, DisguiseShownType is not null);
        if (DisguiseShownType is { } shown) writer.WriteInt32(shown);
        WritePresence(writer, SurpriseSpot is not null);
        if (SurpriseSpot is { } spot) WriteSpot(writer, spot);
        WritePresence(writer, Crazy is not null);
        if (Crazy is { } crazy) WriteCrazy(writer, crazy);
        writer.WriteUInt16(FiestaReturnZone);
        WritePresence(writer, Mission is not null);
        if (Mission is { } mission) WriteMission(writer, mission);
        WritePresence(writer, FollowResume is not null);
        if (FollowResume is { } resume)
        {
            writer.WriteUInt64(resume.LeaderCharacterId);
            writer.WriteInt64(resume.UntilUnixMs);
        }
        writer.WriteUInt16(Checked(Cooldowns.Count, MaxListed));
        foreach (var cooldown in Cooldowns)
        {
            writer.WriteInt32(cooldown.SkillId);
            writer.WriteInt32(cooldown.ElapsedMs);
            writer.WriteInt32(cooldown.TotalMs);
        }
        WritePresence(writer, SoulSeed is not null);
        if (SoulSeed is { } seed) WriteSoulSeed(writer, seed);
        return writer.ToArray();
    }

    public static CarriedZoneState Decode(ReadOnlySpan<byte> body)
    {
        if (body.IsEmpty) return Empty;
        var reader = new PacketReader(body);
        var leftAt = reader.ReadInt64();
        var entity = reader.ReadUInt16();
        var effectCount = reader.ReadUInt16();
        if (effectCount > MaxEffects) throw new InvalidPacketException($"carried state lists {effectCount} effects (limit {MaxEffects})");
        var effects = new List<CarriedEffect>(effectCount);
        for (var i = 0; i < effectCount; i++) effects.Add(ReadEffect(ref reader));
        int? disguise = ReadPresence(ref reader) ? reader.ReadInt32() : null;
        var spot = ReadPresence(ref reader) ? ReadSpot(ref reader) : null;
        var crazy = ReadPresence(ref reader) ? ReadCrazy(ref reader) : null;
        var fiesta = reader.ReadUInt16();
        var mission = ReadPresence(ref reader) ? ReadMission(ref reader) : null;
        var resume = ReadPresence(ref reader) ? new CarriedFollowResume(reader.ReadUInt64(), reader.ReadInt64()) : null;
        var cooldownCount = reader.ReadUInt16();
        if (cooldownCount > MaxListed) throw new InvalidPacketException($"carried state lists {cooldownCount} cooldowns (limit {MaxListed})");
        var cooldowns = new List<CarriedCooldown>(cooldownCount);
        for (var i = 0; i < cooldownCount; i++) cooldowns.Add(new CarriedCooldown(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32()));
        var soulSeed = reader.Remaining > 0 && ReadPresence(ref reader) ? ReadSoulSeed(ref reader) : null;
        return new CarriedZoneState
        {
            LeftAtUnixMs = leftAt,
            SourceEntityId = entity,
            Effects = effects,
            DisguiseShownType = disguise,
            SurpriseSpot = spot,
            Crazy = crazy,
            FiestaReturnZone = fiesta,
            Mission = mission,
            FollowResume = resume,
            Cooldowns = cooldowns,
            SoulSeed = soulSeed,
        };
    }

    private static ushort Checked(int count, int limit) =>
        count <= limit ? (ushort)count : throw new InvalidPacketException($"carried state lists {count} entries (limit {limit})");

    private static void WritePresence(PacketWriter writer, bool present) => writer.WriteByte(present ? (byte)1 : (byte)0);

    private static bool ReadPresence(ref PacketReader reader) => reader.ReadByte() != 0;

    private static void WriteFloat(PacketWriter writer, float value) => writer.WriteInt32(BitConverter.SingleToInt32Bits(value));

    private static float ReadFloat(ref PacketReader reader) => BitConverter.Int32BitsToSingle(reader.ReadInt32());

    private static void WriteEffect(PacketWriter writer, CarriedEffect effect)
    {
        writer.WriteInt32(effect.ActionId);
        writer.WriteInt32(effect.SkillId);
        writer.WriteByte((byte)effect.EsClass);
        writer.WriteUInt16(effect.CasterEntityId);
        WriteFloat(writer, effect.Amount);
        WriteFloat(writer, effect.Flat);
        WriteFloat(writer, effect.Extra);
        WriteFloat(writer, effect.SecondAmount);
        WriteFloat(writer, effect.ThirdAmount);
        WriteFloat(writer, effect.TailFloat);
        writer.WriteUInt16(Checked(effect.TailStrings.Count, MaxListed));
        foreach (var text in effect.TailStrings)
        {
            writer.WriteUInt16(Checked(text.Length, ushort.MaxValue));
            writer.WriteBytes(text);
        }
        writer.WriteInt64(effect.Charges);
        WriteFloat(writer, effect.Slow);
        WriteFloat(writer, effect.SetSpeed);
        writer.WriteInt64(BitConverter.DoubleToInt64Bits(effect.Threshold));
        writer.WriteInt64(effect.Magnitude);
        writer.WriteInt32(effect.TickMs);
        writer.WriteInt32(effect.RemainingMs);
        writer.WriteByte(effect.Mode);
        writer.WriteUInt16(Checked(effect.ResistDeltas.Count, MaxListed));
        foreach (var (kind, delta) in effect.ResistDeltas)
        {
            writer.WriteByte(kind);
            writer.WriteInt32(delta);
        }
        writer.WriteUInt16(Checked(effect.FixedDeltas.Count, MaxListed));
        foreach (var (stat, delta) in effect.FixedDeltas)
        {
            writer.WriteInt32(stat);
            writer.WriteInt32(delta);
        }
        WritePresence(writer, effect.Action is not null);
        if (effect.Action is { } action)
        {
            writer.WriteString(action.Table);
            writer.WriteInt32(action.Level);
            writer.WriteUInt16(Checked(action.Columns.Count, MaxColumns));
            foreach (var (column, value) in action.Columns)
            {
                writer.WriteString(column);
                writer.WriteString(value);
            }
        }
    }

    private static CarriedEffect ReadEffect(ref PacketReader reader)
    {
        var actionId = reader.ReadInt32();
        var skillId = reader.ReadInt32();
        var esClass = (sbyte)reader.ReadByte();
        var caster = reader.ReadUInt16();
        var amount = ReadFloat(ref reader);
        var flat = ReadFloat(ref reader);
        var extra = ReadFloat(ref reader);
        var second = ReadFloat(ref reader);
        var third = ReadFloat(ref reader);
        var tailFloat = ReadFloat(ref reader);
        var tailCount = ReadBounded(ref reader, MaxListed);
        var tails = new List<byte[]>(tailCount);
        for (var i = 0; i < tailCount; i++) tails.Add(reader.ReadBytes(reader.ReadUInt16()));
        var charges = reader.ReadInt64();
        var slow = ReadFloat(ref reader);
        var setSpeed = ReadFloat(ref reader);
        var threshold = BitConverter.Int64BitsToDouble(reader.ReadInt64());
        var magnitude = reader.ReadInt64();
        var tick = reader.ReadInt32();
        var remaining = reader.ReadInt32();
        var mode = reader.ReadByte();
        var resistCount = ReadBounded(ref reader, MaxListed);
        var resists = new List<(byte Kind, int Delta)>(resistCount);
        for (var i = 0; i < resistCount; i++) resists.Add((reader.ReadByte(), reader.ReadInt32()));
        var fixedCount = ReadBounded(ref reader, MaxListed);
        var fixedDeltas = new List<(int Stat, int Delta)>(fixedCount);
        for (var i = 0; i < fixedCount; i++) fixedDeltas.Add((reader.ReadInt32(), reader.ReadInt32()));
        CarriedActionRow? action = null;
        if (ReadPresence(ref reader))
        {
            var table = reader.ReadString();
            var level = reader.ReadInt32();
            var columnCount = ReadBounded(ref reader, MaxColumns);
            var columns = new List<(string Column, string Value)>(columnCount);
            for (var i = 0; i < columnCount; i++) columns.Add((reader.ReadString(), reader.ReadString()));
            action = new CarriedActionRow(table, level, columns);
        }
        return new CarriedEffect(
            actionId, skillId, esClass, caster, amount, flat, extra, second, third, tailFloat, tails, charges, slow, setSpeed,
            threshold, magnitude, tick, remaining, mode, resists, fixedDeltas, action);
    }

    private static int ReadBounded(ref PacketReader reader, int limit)
    {
        int count = reader.ReadUInt16();
        return count <= limit ? count : throw new InvalidPacketException($"carried state lists {count} entries (limit {limit})");
    }

    private static void WriteSoulSeed(PacketWriter writer, CarriedSoulSeed seed)
    {
        writer.WriteUInt16(Checked(seed.Counters.Count, MaxListed));
        foreach (var counter in seed.Counters) writer.WriteInt16(counter);
        writer.WriteInt32(seed.BuffGroup);
        writer.WriteInt32(seed.BuffMillisecondsLeft);
        writer.WriteInt32(seed.BuffStacks);
        writer.WriteUInt16(Checked(seed.BuffValues.Count, MaxListed));
        foreach (var value in seed.BuffValues) writer.WriteInt32(value);
    }

    private static CarriedSoulSeed ReadSoulSeed(ref PacketReader reader)
    {
        var counterCount = ReadBounded(ref reader, MaxListed);
        var counters = new List<short>(counterCount);
        for (var i = 0; i < counterCount; i++) counters.Add(reader.ReadInt16());
        var group = reader.ReadInt32();
        var left = reader.ReadInt32();
        var stacks = reader.ReadInt32();
        var valueCount = ReadBounded(ref reader, MaxListed);
        var values = new List<int>(valueCount);
        for (var i = 0; i < valueCount; i++) values.Add(reader.ReadInt32());
        return new CarriedSoulSeed(counters, group, left, stacks, values);
    }

    private static void WriteSpot(PacketWriter writer, CarriedSurpriseSpot spot)
    {
        writer.WriteInt32(spot.ItemId);
        writer.WriteUInt16(spot.Zone);
        writer.WriteInt16(spot.X);
        writer.WriteInt16(spot.Y);
        writer.WriteInt64(spot.EndsAtUnixMs);
        writer.WriteByte(spot.Treasure ? (byte)1 : (byte)0);
        writer.WriteByte(spot.CreviceFound ? (byte)1 : (byte)0);
    }

    private static CarriedSurpriseSpot ReadSpot(ref PacketReader reader) =>
        new(reader.ReadInt32(), reader.ReadUInt16(), reader.ReadInt16(), reader.ReadInt16(), reader.ReadInt64(), reader.ReadByte() != 0, reader.ReadByte() != 0);

    private static void WriteCrazy(PacketWriter writer, CarriedCrazyGauge crazy)
    {
        writer.WriteByte(crazy.Active ? (byte)1 : (byte)0);
        writer.WriteInt32(crazy.DrillId);
        writer.WriteInt32(crazy.RemainingMs);
        writer.WriteInt32(crazy.HalfMs);
        writer.WriteInt32(crazy.QuarterMs);
        writer.WriteByte(crazy.HalfPending ? (byte)1 : (byte)0);
        writer.WriteByte(crazy.QuarterPending ? (byte)1 : (byte)0);
        writer.WriteByte(crazy.LastPending ? (byte)1 : (byte)0);
        WriteFloat(writer, crazy.Gauge);
    }

    private static CarriedCrazyGauge ReadCrazy(ref PacketReader reader) =>
        new(reader.ReadByte() != 0, reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(),
            reader.ReadByte() != 0, reader.ReadByte() != 0, reader.ReadByte() != 0, ReadFloat(ref reader));

    private static void WriteMission(PacketWriter writer, CarriedMissionRun mission)
    {
        writer.WriteInt32(mission.MissionId);
        writer.WriteUInt16(mission.ReturnMap);
        writer.WriteUInt16(mission.ReturnX);
        writer.WriteUInt16(mission.ReturnY);
        writer.WriteByte(mission.Phase);
        writer.WriteInt32(mission.WaveIndex);
        writer.WriteInt64(mission.EndsAtUnixMs);
        writer.WriteInt64(mission.ExitAtUnixMs);
        WritePresence(writer, mission.Result is not null);
        if (mission.Result is { } result) writer.WriteByte(result);
        writer.WriteUInt16(Checked(mission.WaveMonsters.Count, MaxListed));
        foreach (var monster in mission.WaveMonsters) writer.WriteUInt16(monster);
    }

    private static CarriedMissionRun ReadMission(ref PacketReader reader)
    {
        var id = reader.ReadInt32();
        var map = reader.ReadUInt16();
        var x = reader.ReadUInt16();
        var y = reader.ReadUInt16();
        var phase = reader.ReadByte();
        var wave = reader.ReadInt32();
        var endsAt = reader.ReadInt64();
        var exitAt = reader.ReadInt64();
        byte? result = ReadPresence(ref reader) ? reader.ReadByte() : null;
        var count = ReadBounded(ref reader, MaxListed);
        var monsters = new List<ushort>(count);
        for (var i = 0; i < count; i++) monsters.Add(reader.ReadUInt16());
        return new CarriedMissionRun(id, map, x, y, phase, wave, endsAt, exitAt, result, monsters);
    }
}
