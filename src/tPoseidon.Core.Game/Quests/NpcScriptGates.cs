namespace tPoseidon.Core.Game.Quests;

public readonly record struct NpcScriptGate(uint Mask, int HitResult);

public static class NpcScriptGates
{
    public const uint ItemsRefused = 4;
    public const uint SkillsRefused = 8;
    public const uint QuestCompleteMask = 0xC0000004;
    public const uint MoneyItemMask = 0xC0080000;
    public const uint AnyCondition = 0xFFFFFFFF;
    public const int Refused = -1;
    public const int Silent = 0;
    public const int FirstMessage = 1;

    public static NpcScriptGate? Of(uint functionId) => functionId switch
    {
        2 or (>= 90 and <= 95) => new(ItemsRefused, Refused),
        44 or 45 or 47 or 48 => new(ItemsRefused, Refused),
        46 or 49 or 50 => new(QuestCompleteMask, Silent),
        3 or (>= 96 and <= 99) => new(ItemsRefused, Refused),
        4 or (>= 100 and <= 103) or 181 => new(QuestCompleteMask, Refused),
        7 or (>= 238 and <= 241) => new(ItemsRefused, Refused),
        8 or (>= 242 and <= 245) => new(ItemsRefused, Refused),
        9 or 149 or (>= 246 and <= 249) => new(QuestCompleteMask, Silent),
        184 or (>= 202 and <= 205) => new(ItemsRefused, Refused),
        185 => new(ItemsRefused, Refused),
        15 => new(SkillsRefused, Refused),
        88 or 110 or 227 => new(SkillsRefused, Refused),
        117 => new(SkillsRefused, FirstMessage),
        119 or 120 or 182 or 183 => new(MoneyItemMask, Refused),
        121 or 151 => new(AnyCondition, Refused),
        >= 122 and <= 131 => new(ItemsRefused, Refused),
        >= 132 and <= 136 => new(QuestCompleteMask, Refused),
        >= 163 and <= 167 => new(QuestCompleteMask, Silent),
        _ => null,
    };

    public static NpcScriptGate? ForParameterScript(byte functionId) => functionId == SkillQuestRules.CheckFunction ? new(ItemsRefused, Refused) : null;

    public static bool Holds(NpcScriptGate gate, int condition) => ((uint)condition & gate.Mask) != 0;
}
