namespace tPoseidon.Core.Data;

public enum ProfileOp : byte
{
    LearnSkill = 1,
    ForgetSkill = 2,
    Unequip = 3,
    DeleteWorn = 4,
    Equip = 5,
    GiveWorn = 6,
    TakeCard = 7,
    SortCards = 8,
    GuardianLevel = 9,
    GuardianPoints = 10,
    GuardianRune = 11,
    GuardianSkill = 12,
    LowerLevel = 13,
    LowerTmLevel = 14,
}

public enum ProfileError : byte
{
    None = 0,
    NoCharacter = 1,
    NoItem = 2,
    NoSkill = 3,
    BadLevel = 4,
    BadSlot = 5,
    NoRoom = 6,
    StoreFailed = 7,
    NoMaster = 8,
    BadArguments = 9,
    NotHere = 10,
    NoGuardian = 11,
    UnknownRune = 12,
    UnknownCard = 13,
    TooMany = 14,
    Busy = 15,
    NotHigher = 16,
    NotLower = 17,
}

public readonly record struct ProfileRequest(ProfileOp Op, ulong Uid, int Id, byte ItemClass, int Value, int Extra, ushort Count, IReadOnlyList<ulong>? Uids = null);

public readonly record struct ProfileResult(ProfileError Error, long Value, ushort Count)
{
    public bool Ok => Error == ProfileError.None;

    public static ProfileResult Done(long value = 0, ushort count = 0) => new(ProfileError.None, value, count);

    public static ProfileResult Refused(ProfileError error) => new(error, 0, 0);
}

public static class ProfileRules
{
    public const int SkillHighestLevel = 11;
    public const int GuardianHighestLevel = 200;
    public const int GuardianPointsMost = 255;
    public const int GuardianRuneSlots = 5;
    public const int GuardianCardLimit = 8;
    public const int GuardianCardLevelMost = 10;
    public const int CardGroupSize = 8;
    public const int CardTypeCard = 11;
    public const int CardTypeSkillCard = 28;
    public const int CardTypeStarCard = 35;

    public static bool IsCardType(int itemType) => itemType is CardTypeCard or CardTypeSkillCard or CardTypeStarCard;

    public static string Word(ProfileOp op) => op switch
    {
        ProfileOp.LearnSkill => "learn-skill",
        ProfileOp.ForgetSkill => "forget-skill",
        ProfileOp.Unequip => "unequip",
        ProfileOp.DeleteWorn => "delete-worn",
        ProfileOp.Equip => "equip",
        ProfileOp.GiveWorn => "give-worn",
        ProfileOp.TakeCard => "take-card",
        ProfileOp.SortCards => "sort-cards",
        ProfileOp.GuardianLevel => "guardian-level",
        ProfileOp.GuardianPoints => "guardian-points",
        ProfileOp.GuardianRune => "guardian-rune",
        ProfileOp.LowerLevel => "lower-level",
        ProfileOp.LowerTmLevel => "lower-tm-level",
        _ => "guardian-skill",
    };

    public static bool TryParseWord(string text, out ProfileOp op)
    {
        ArgumentNullException.ThrowIfNull(text);
        foreach (var candidate in Enum.GetValues<ProfileOp>())
        {
            if (string.Equals(Word(candidate), text, StringComparison.Ordinal))
            {
                op = candidate;
                return true;
            }
        }

        op = default;
        return false;
    }
}

public interface IGuardianEditStore
{
    bool SetRune(ulong guardianUid, byte slot, int skillId, byte fType, short level);
}
