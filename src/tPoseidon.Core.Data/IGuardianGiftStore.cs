namespace tPoseidon.Core.Data;

public enum GuardianGiftError : byte
{
    None = 0,
    UnknownGuardian = 1,
    UnknownGrade = 2,
    SkillPointRange = 3,
    UnknownSkill = 4,
    SkillLevel = 5,
    SkillRepeated = 7,
    TooManySkills = 8,
    SkillNeedsRune = 9,
    SkillNeedsPreSkill = 10,
    UnknownRune = 11,
    RuneSlot = 12,
    RuneColour = 13,
    BadArguments = 14,
    NoCharacter = 20,
    SlotsFull = 21,
    NoMaster = 22,
    StoreFailed = 23,
    NoGameData = 24,
    NoGuardianInSlot = 25,
}

public sealed record GuardianGift(
    ulong CharacterId,
    string Name,
    short GuardianType,
    byte FType,
    byte RareType,
    byte PtsP,
    byte PtsM,
    byte PtsS,
    byte PtsC,
    int SkillPoint,
    int SummonSkillId,
    IReadOnlyList<GuardianSkill> Skills);

public sealed record GuardianGiftResult(GuardianGiftError Error, ulong GuardianUid, byte SlotNum, bool First)
{
    public bool Succeeded => Error == GuardianGiftError.None;

    public static GuardianGiftResult Refused(GuardianGiftError error) => new(error, 0, 0, false);
}

public sealed record GuardianRemoval(GuardianGiftError Error, ulong GuardianUid, byte SlotNum, bool NoneLeft, ulong EquippedUid)
{
    public bool Succeeded => Error == GuardianGiftError.None;

    public static GuardianRemoval Refused(GuardianGiftError error) => new(error, 0, 0, false, 0);
}

public interface IGuardianGiftStore
{
    GuardianGiftResult Give(GuardianGift gift);

    GuardianRemoval Remove(ulong characterId, byte slotNum, int summonSkillId);
}
