namespace tPoseidon.Core.Data;

public static class TimeCapsuleCodes
{
    public const int NotFound = 1072;
    public const int GuildMember = 1073;
    public const int UniqueItem = 1074;
    public const int CouponFailed = 1075;
    public const int InsertFailed = 1076;
    public const int SleepNotFound = 1077;
    public const int NameTaken = 1078;
    public const int NameInvalid = 1079;
    public const int SlotTaken = 1080;
    public const int UpdateFailed = 1081;
    public const int MaxNameBytes = 17;
    public const short WorldIndex = 0;
}

public sealed record SleepingCharacter(ulong CharacterId, ushort Job, string Name, int Level, string SleepDate);

public sealed record WakeupOutcome(int Error, Character? Character);

public interface ITimeCapsuleStore
{
    int CouponsRemaining(uint accountId);

    IReadOnlyList<SleepingCharacter> ListSleeping(uint accountId);

    int Sleep(uint accountId, ulong characterId);

    WakeupOutcome Wake(uint accountId, ulong characterId, string name, byte slot);
}
