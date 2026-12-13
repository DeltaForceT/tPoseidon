using tPoseidon.Core.Data;
using tPoseidon.Core.LibConfig;

namespace tPoseidon.Core.Game.Guardian;

public static class GuardianRuneRules
{
    public const short DefaultLevel = 1;
    public const int RuneItemSubType = 77;
    public const int SlotLimit = 6;
    public const int AbilityScanSlots = 5;

    public const int MultiMarkAbility = 0x10;
    public const int AutoDefenseAbility = 0x20;

    public static bool SlotInRange(uint slot) => slot < SlotLimit;

    public static bool AllowsMultiMark(GuardianState? guardian, IReadOnlyDictionary<int, RuneSkillInfoEntry> runes) =>
        HoldsAbility(guardian, runes, MultiMarkAbility);

    public static bool AllowsAutoDefense(GuardianState? guardian, IReadOnlyDictionary<int, RuneSkillInfoEntry> runes) =>
        HoldsAbility(guardian, runes, AutoDefenseAbility);

    private static bool HoldsAbility(GuardianState? guardian, IReadOnlyDictionary<int, RuneSkillInfoEntry> runes, int ability)
    {
        ArgumentNullException.ThrowIfNull(runes);
        if (guardian is null) return false;
        foreach (var skill in guardian.Skills)
        {
            if (skill.Type != GuardianSkillType.Special || skill.Slot >= AbilityScanSlots) continue;
            foreach (var rune in runes.Values)
            {
                if (rune.RuneSkillId == skill.SkillId && (rune.RuneAbility & ability) != 0) return true;
            }
        }
        return false;
    }

    public static GuardianSkill Equipped(RuneSkillInfoEntry rune, int slot)
    {
        ArgumentNullException.ThrowIfNull(rune);
        return new GuardianSkill(rune.RuneSkillId, GuardianSkillType.Special, TypeOf(rune.RuneSkillId), (short)rune.Level, (byte)slot);
    }

    public static GuardianState Replace(GuardianState guardian, GuardianSkill rune)
    {
        ArgumentNullException.ThrowIfNull(guardian);
        ArgumentNullException.ThrowIfNull(rune);
        var kept = guardian.Skills.Where(skill => skill.Type != GuardianSkillType.Special || skill.Slot != rune.Slot).Append(rune).ToArray();
        return guardian with { Skills = kept };
    }

    private static readonly (int First, int Last, byte Type)[] TypeRanges =
    [
        (9000, 9004, 1),
        (10000, 10004, 2),
        (11000, 11000, 6),
        (12000, 12000, 7),
        (13000, 13001, 3),
        (14000, 14000, 4),
        (15000, 15003, 5),
        (16000, 16000, 4),
        (17000, 17000, 9),
        (18000, 18000, 10),
    ];

    public static byte TypeOf(int runeSkillId)
    {
        foreach (var (first, last, type) in TypeRanges)
        {
            if (runeSkillId >= first && runeSkillId <= last) return type;
        }
        return 0;
    }

    public static IReadOnlyList<GuardianSkill> Defaults(GuardianParamEntry? param)
    {
        if (param is null) return [];
        var runes = new List<GuardianSkill>();
        foreach (var skillId in param.DefaultRuneSkills)
        {
            if (skillId == 0) continue;
            runes.Add(new GuardianSkill(skillId, GuardianSkillType.Special, TypeOf(skillId), DefaultLevel, (byte)runes.Count));
        }
        return runes;
    }
}
