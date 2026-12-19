using tPoseidon.Core.Data;

namespace tPoseidon.Core.Net.Social;

public static class GuardianGiftTexts
{
    public const string ShownNow = "guardian given: it is in the guardian window of the player now";
    public const string SavedForLogin = "guardian given: it is saved and shows at the next login of the player";

    public const string RemovedShownNow = "guardian removed: it is gone from the guardian window of the player now";
    public const string RemovedSavedForLogin = "guardian removed: the player's guardian window is right at the next login";

    public static string Refusal(GuardianGiftError error) => "guardian not given: " + Reason(error);

    public static string RemovalRefusal(GuardianGiftError error) => "guardian not removed: " + Reason(error);

    public static string Removed(byte shown) => shown == GameMasterFrames.GuardianShownNow ? RemovedShownNow : RemovedSavedForLogin;

    private static string Reason(GuardianGiftError error) => error switch
    {
        GuardianGiftError.UnknownGuardian => "no such guardian in the guardian table",
        GuardianGiftError.UnknownGrade => "no such grade (use 0 or plain, or a number or title of the grade table)",
        GuardianGiftError.SkillPointRange => "the skill points must be 0 to 255",
        GuardianGiftError.UnknownSkill => "that is not a skill card skill a guardian can hold",
        GuardianGiftError.SkillLevel => "a skill level must be 1 to 10",
        GuardianGiftError.SkillRepeated => "a skill is listed twice",
        GuardianGiftError.TooManySkills => "a guardian holds at most 8 skills",
        GuardianGiftError.SkillNeedsRune => "a skill needs the job rune of its type in one of the rune slots",
        GuardianGiftError.SkillNeedsPreSkill => "a skill needs its earlier skill on the same guardian at the level it asks for",
        GuardianGiftError.UnknownRune => "no such rune",
        GuardianGiftError.RuneSlot => "a rune slot must be 1 to 5 and used once",
        GuardianGiftError.RuneColour => "that rune does not fit the colour of the rune slot of this guardian",
        GuardianGiftError.BadArguments => "the arguments were not understood",
        GuardianGiftError.NoCharacter => "no such character",
        GuardianGiftError.SlotsFull => "the character has no free guardian slot",
        GuardianGiftError.NoGuardianInSlot => "the character has no guardian in that slot (slots count from 1)",
        GuardianGiftError.NoMaster => "the master server is not connected",
        GuardianGiftError.NoGameData => "the game data file is not available",
        _ => "it could not be saved",
    };

    public static string Done(byte shown) => shown == GameMasterFrames.GuardianShownNow ? ShownNow : SavedForLogin;
}
