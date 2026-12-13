namespace tPoseidon.Core.Data;

public readonly record struct JobChangeRefusal(string Reason, bool Closes, int Frames);

public static class OccupationRules
{
    public const byte SecondJobTier = 2;
    public const byte ThirdJobTier = 3;
    public const int FirstSecondJobType = 10;
    public const int LastSecondJobType = 18;
    public const int FirstThirdJobType = 19;
    public const int LastThirdJobType = 27;

    public const int JobLimit = 0x25;
    public const int JobChangeRefusalFrames = 2;

    public static bool MayChangeJob(int currentJob) => currentJob < JobLimit;

    public static JobChangeRefusal? JobChangeRefusalOf(int currentJob, int limitJobType, int pendingJob, int changeJob, int wornCount, int freeBagSlots, bool stateMaskSet)
    {
        if (limitJobType != 0 && limitJobType != currentJob) return new JobChangeRefusal($"job {currentJob} is not {limitJobType}", false, 1);
        if (pendingJob != 0 && pendingJob != changeJob) return new JobChangeRefusal($"pending job {pendingJob} is not {changeJob}", false, 1);
        if (wornCount > freeBagSlots) return new JobChangeRefusal("no room in the bag for the equipment", true, 1);
        if (stateMaskSet) return new JobChangeRefusal("the player state mask is set", true, JobChangeRefusalFrames);
        if (!MayChangeJob(currentJob)) return new JobChangeRefusal($"job {currentJob} is at or above {JobLimit}", true, JobChangeRefusalFrames);
        return null;
    }

    public static byte JobIndexOf(int changeJob) => changeJob switch
    {
        >= 1 and <= 9 => 1,
        >= 10 and <= LastSecondJobType => SecondJobTier,
        >= FirstThirdJobType and < JobLimit => ThirdJobTier,
        _ => 0,
    };

    public static byte HeldTierOf(Character character)
    {
        ArgumentNullException.ThrowIfNull(character);
        if (character.Job3 != 0) return ThirdJobTier;
        return character.Job2 != 0 ? SecondJobTier : (byte)1;
    }

    public const int ThirdJobTypeOffset = 9;

    public static ushort SecondJobTypeOf(Character character)
    {
        ArgumentNullException.ThrowIfNull(character);
        return character.Type2 != 0 ? character.Type2 : character.Job2;
    }

    public static ushort ThirdJobTypeOf(Character character)
    {
        ArgumentNullException.ThrowIfNull(character);
        if (character.Type3 != 0) return character.Type3;
        return character.Job3 != 0 && character.Job2 != 0 ? (ushort)(character.Job2 + ThirdJobTypeOffset) : (ushort)0;
    }

    public static byte LookStateOf(Character character)
    {
        ArgumentNullException.ThrowIfNull(character);
        var held = HeldTierOf(character);
        return character.JobState >= 1 && character.JobState <= held ? character.JobState : held;
    }

    public static int CurrentJobOf(Character character)
    {
        ArgumentNullException.ThrowIfNull(character);
        if (character.Job3 != 0) return character.Job3;
        return character.Job2 != 0 ? character.Job2 : (int)character.Species;
    }
}

public interface IOccupationStore
{
    bool ChangeOccupation(ulong characterId, byte tier, ushort type, byte job, byte hair);

    bool SetChangeJobQuestState(ulong characterId, byte state);

    bool SetJobState(ulong characterId, byte jobIndex);
}
