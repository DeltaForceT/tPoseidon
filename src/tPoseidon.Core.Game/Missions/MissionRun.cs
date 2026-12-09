using tPoseidon.Core.Common;
using tPoseidon.Core.Data;
using tPoseidon.Core.Game.Quests;
using tPoseidon.Core.LibConfig;

namespace tPoseidon.Core.Game.Missions;

public enum MissionPhase
{
    Travelling,
    Running,
    Exiting,
}

public readonly record struct MissionFrame(Opcode Opcode, byte[] Payload);

public static class MissionRules
{
    public const int DailyLimitType = 2;
    public const int LevelBlockArg = 2;
    public const int LimitBlockArg = 3;
    public const byte CannotProceed = 1;
    public const byte Succeeded = 1;
    public const byte Failed = 0;
    public static readonly TimeSpan ExitDelay = TimeSpan.FromSeconds(0x14);

    public static bool InBand(MissionInfoEntry mission, int level)
    {
        ArgumentNullException.ThrowIfNull(mission);
        return level >= mission.MinLevel && level <= mission.MaxLevel;
    }

    public static bool HasDailyLimit(MissionInfoEntry mission)
    {
        ArgumentNullException.ThrowIfNull(mission);
        return mission.MissionType == DailyLimitType && mission.TypeLimitValue > 0;
    }

    public static int CheckBlock(IReadOnlyList<ushort> args, bool inBand, bool limitReached)
    {
        ArgumentNullException.ThrowIfNull(args);
        if (!inBand) return args.Count > LevelBlockArg ? args[LevelBlockArg] : NpcScript.Refused;
        if (limitReached) return args.Count > LimitBlockArg ? args[LimitBlockArg] : NpcScript.Refused;
        return NpcScript.Silent;
    }

    public static IReadOnlyList<MissionFrame> EarlyLeaveFrames(MissionRun run)
    {
        ArgumentNullException.ThrowIfNull(run);
        var frames = new List<MissionFrame>(2);
        if (run.Result is null) frames.Add(new MissionFrame(Opcode.S2C_MISSION_RESULT, new[] { Failed }));
        frames.Add(new MissionFrame(Opcode.S2C_MISSION_UI_OFF, Array.Empty<byte>()));
        return frames;
    }
}

public static class MissionDailyLimit
{
    private const int CountCap = 99;

    public static bool Reached(IQuestHistoryStore history, ulong characterId, MissionInfoEntry mission, DateTime nowUtc)
    {
        ArgumentNullException.ThrowIfNull(history);
        ArgumentNullException.ThrowIfNull(mission);
        if (!MissionRules.HasDailyLimit(mission)) return false;
        if (!history.CompletedToday(characterId, QuestTypes.Mission, mission.Id, 0, nowUtc)) return false;
        var row = history.Find(characterId, QuestTypes.Mission, mission.Id, 0);
        return row is not null && row.CompletionCount >= mission.TypeLimitValue;
    }

    public static void Record(IQuestHistoryStore history, ulong characterId, MissionInfoEntry mission, DateTime nowUtc)
    {
        ArgumentNullException.ThrowIfNull(history);
        ArgumentNullException.ThrowIfNull(mission);
        if (!MissionRules.HasDailyLimit(mission)) return;
        var sameDay = history.CompletedToday(characterId, QuestTypes.Mission, mission.Id, 0, nowUtc);
        var existing = history.Find(characterId, QuestTypes.Mission, mission.Id, 0);
        var count = sameDay && existing is not null ? Math.Min(existing.CompletionCount + 1, CountCap) : 1;
        var row = new QuestHistory
        {
            CharacterId = characterId,
            QuestType = QuestTypes.Mission,
            QuestId = mission.Id,
            CompletionCount = (byte)count,
            MonsterId = 0,
            CompletedAt = new DateTimeOffset(DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc)),
        };
        if (existing is null) history.Insert(row);
        else history.Update(row);
    }
}

public sealed class MissionRun
{
    private readonly List<ushort> _waveMonsters = new();

    public MissionRun(MissionInfoEntry mission, IReadOnlyList<MissionWave> waves, ushort returnMap, ushort returnX, ushort returnY)
    {
        Mission = mission ?? throw new ArgumentNullException(nameof(mission));
        Waves = waves ?? throw new ArgumentNullException(nameof(waves));
        ReturnMap = returnMap;
        ReturnX = returnX;
        ReturnY = returnY;
    }

    public static MissionRun Restore(
        MissionInfoEntry mission, IReadOnlyList<MissionWave> waves, ushort returnMap, ushort returnX, ushort returnY,
        MissionPhase phase, int waveIndex, DateTimeOffset endsAt, DateTimeOffset exitAt, byte? result, IEnumerable<ushort> waveMonsters)
    {
        ArgumentNullException.ThrowIfNull(waveMonsters);
        var run = new MissionRun(mission, waves, returnMap, returnX, returnY)
        {
            Phase = phase,
            WaveIndex = waveIndex,
            EndsAt = endsAt,
            ExitAt = exitAt,
            Result = result,
        };
        run._waveMonsters.AddRange(waveMonsters);
        return run;
    }

    public MissionInfoEntry Mission { get; }
    public IReadOnlyList<MissionWave> Waves { get; }
    public ushort ReturnMap { get; }
    public ushort ReturnX { get; }
    public ushort ReturnY { get; }
    public ushort SceneKey { get; set; }
    public MissionPhase Phase { get; private set; } = MissionPhase.Travelling;
    public int WaveIndex { get; private set; } = -1;
    public DateTimeOffset EndsAt { get; private set; }
    public DateTimeOffset ExitAt { get; private set; }
    public byte? Result { get; private set; }
    public IReadOnlyList<ushort> WaveMonsters => _waveMonsters;

    public MissionWave? Start(DateTimeOffset now)
    {
        if (Phase != MissionPhase.Travelling) return null;
        Phase = MissionPhase.Running;
        EndsAt = now + TimeSpan.FromMinutes(Mission.MissionMinutes);
        return NextWave();
    }

    public void Spawned(IEnumerable<ushort> monsters)
    {
        ArgumentNullException.ThrowIfNull(monsters);
        _waveMonsters.AddRange(monsters);
    }

    public MissionWave? WaveCleared(DateTimeOffset now)
    {
        if (Phase != MissionPhase.Running) return null;
        _waveMonsters.Clear();
        var next = NextWave();
        if (next is null) Finish(MissionRules.Succeeded, now);
        return next;
    }

    public bool TimedOut(DateTimeOffset now)
    {
        if (Phase != MissionPhase.Running || now < EndsAt) return false;
        Finish(MissionRules.Failed, now);
        return true;
    }

    public bool ReadyToLeave(DateTimeOffset now) => Phase == MissionPhase.Exiting && now >= ExitAt;

    private MissionWave? NextWave()
    {
        WaveIndex++;
        return WaveIndex < Waves.Count ? Waves[WaveIndex] : null;
    }

    private void Finish(byte result, DateTimeOffset now)
    {
        Result = result;
        Phase = MissionPhase.Exiting;
        ExitAt = now + MissionRules.ExitDelay;
    }
}
