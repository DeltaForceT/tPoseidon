using tPoseidon.Core.Game.Characters;

namespace tPoseidon.Core.Game.Quests;

public enum NpcScriptOperation
{
    Unhandled,
    Exit,
    QuestCheck,
    QuestAccept,
    QuestAcceptOncePerDay,
    QuestComplete,
    QuestCompleteWithoutHistory,
    QuestContinue,
    QuestQuit,
    MonsterQuestCheck,
    PartyQuestCheck,
    PartyQuestAccept,
    PartyQuestComplete,
    PartyQuestSuccess,
    MonsterQuestAccept,
    MonsterQuestAcceptOncePerDay,
    MonsterQuestComplete,
    MonsterQuestCompleteWithoutHistory,
    MonsterQuestContinue,
    MonsterQuestQuit,
    MonsterQuestState,
    ScenarioQuestCheck,
    ScenarioQuestAccept,
    ScenarioQuestComplete,
    ScenarioQuestContinue,
    ScenarioQuestActive,
    ScenarioQuestState,
    QuestActive,
    QuestState,
    HasItem,
    ItemCount,
    SecondItemCount,
    GiveItem,
    TakeItem,
    TakeGelder,
    GiveGelder,
    OpenBank,
    OpenWarehouse,
    OpenCashBox,
    TeleportCheck,
    TeleportStart,
    ImageTeleportStart,
    OpenCompound,
    OpenExchangeShop,
    OpenVipShop,
    OpenRefine,
    OpenGrowth,
    MoveCheck,
    CheckJob,
    CheckDailyValue,
    ItemStatCheck,
    SkillCheckSlot,
    SkillCheckAll,
    RandomMove,
    MoveComplete,
    OpenResetMix,
    RandomMessage,
    CheckGender,
    FTypeOnly,
    AwakenComplete,
    CheckAwaken,
    EnterFortuneHouse,
    OpenLookChange,
    AwakenReset,
    OpenItemRecycle,
    TakeIssuedItem,
    OpenMyCampRecycle,
    OpenCouponExchange,
    OpenSlotExtend,
    OpenMelting,
    OpenGhostExchange,
    OpenEquipComposing,
    OpenSoulWindow,
    OpenEquipReform,
    OpenPetRetrain,
    OpenPetMerge,
    OpenPetLevelUp,
    OpenPetReinforce,
    OpenPetReinforceReset,
    Couple,
    MonsterQuestZoneRank,
    MonsterQuestAllRank,
    MissionCheck,
    HarconDefEnter,
    HarconPlay,
    NotifyCardBattleRank,
    GuildSetupCheck,
    GuildWindow,
    CheckSympathizing,
    EventTalk,
    OpenChargeTimer,
    OpenHarconShop,
    WarpGate,
    MonsterSummon,
    CheckEnterPartyZone,
    LimitTeleport,
    OpenPhantomRefine,
    OpenPetComposing,
    OpenDecompose,
    OpenEquipMerge,
    NpcSkillStart,
    SkillListCheck,
    NotifySkillRank,
    NotifyStatusRank,
    JumpCheck,
    JumpDo,
    TutorialCourseCheck,
    TutorialCourseComplete,
    TutorialQuestCheck,
    TutorialQuestAccept,
    TutorialQuestComplete,
    TutorialMonsterQuestCheck,
    TutorialMonsterQuestAccept,
    TutorialMonsterQuestComplete,
    TutorialClear,
    EndTutorial,
    TutorialTeleport,
}

public readonly record struct NpcTmQuestInfo(int Id, short MinTmLevel, short MaxTmLevel)
{
    public static readonly NpcTmQuestInfo AsLoaded = new(-1, 0, 0);
}

public readonly record struct NpcScriptCall(NpcScriptOperation Operation, int Slot);

public static class NpcScript
{
    public const int MaxFunctionId = 256;

    public const int Refused = -1;
    public const int Pending = -2;
    public const int Silent = 0;

    public static bool ClosesDialogWhenSilent(NpcScriptOperation operation) => operation == NpcScriptOperation.HarconPlay;

    public static NpcScriptCall Classify(uint functionId) => functionId switch
    {
        1 => new(NpcScriptOperation.Exit, 0),
        >= 40 and <= 42 => new(NpcScriptOperation.TutorialCourseCheck, 0),
        43 => new(NpcScriptOperation.TutorialCourseComplete, 0),
        44 => new(NpcScriptOperation.TutorialQuestCheck, 0),
        45 => new(NpcScriptOperation.TutorialQuestAccept, 0),
        46 => new(NpcScriptOperation.TutorialQuestComplete, 0),
        47 => new(NpcScriptOperation.TutorialMonsterQuestCheck, 0),
        48 => new(NpcScriptOperation.TutorialMonsterQuestAccept, 0),
        49 => new(NpcScriptOperation.TutorialMonsterQuestComplete, 0),
        50 => new(NpcScriptOperation.TutorialClear, 0),
        51 => new(NpcScriptOperation.EndTutorial, 0),
        52 => new(NpcScriptOperation.TutorialTeleport, 0),
        2 => new(NpcScriptOperation.QuestCheck, 0),
        >= 90 and <= 95 => new(NpcScriptOperation.QuestCheck, (int)functionId - 89),
        3 => new(NpcScriptOperation.QuestAccept, 0),
        >= 96 and <= 99 => new(NpcScriptOperation.QuestAccept, (int)functionId - 95),
        184 => new(NpcScriptOperation.QuestAcceptOncePerDay, 0),
        >= 202 and <= 205 => new(NpcScriptOperation.QuestAcceptOncePerDay, (int)functionId - 201),
        4 => new(NpcScriptOperation.QuestComplete, 0),
        >= 100 and <= 103 => new(NpcScriptOperation.QuestComplete, (int)functionId - 99),
        181 => new(NpcScriptOperation.QuestCompleteWithoutHistory, 0),
        5 => new(NpcScriptOperation.QuestContinue, 0),
        >= 106 and <= 109 => new(NpcScriptOperation.QuestContinue, (int)functionId - 105),
        6 => new(NpcScriptOperation.QuestQuit, 0),
        7 => new(NpcScriptOperation.MonsterQuestCheck, 0),
        >= 238 and <= 241 => new(NpcScriptOperation.MonsterQuestCheck, (int)functionId - 237),
        8 => new(NpcScriptOperation.MonsterQuestAccept, 0),
        >= 242 and <= 245 => new(NpcScriptOperation.MonsterQuestAccept, (int)functionId - 241),
        185 => new(NpcScriptOperation.MonsterQuestAcceptOncePerDay, 0),
        9 => new(NpcScriptOperation.MonsterQuestComplete, 0),
        >= 246 and <= 249 => new(NpcScriptOperation.MonsterQuestComplete, (int)functionId - 245),
        149 => new(NpcScriptOperation.MonsterQuestCompleteWithoutHistory, 0),
        10 => new(NpcScriptOperation.MonsterQuestContinue, 0),
        >= 250 and <= 253 => new(NpcScriptOperation.MonsterQuestContinue, (int)functionId - 249),
        11 => new(NpcScriptOperation.MonsterQuestQuit, 0),
        83 => new(NpcScriptOperation.MonsterQuestState, 0),
        12 => new(NpcScriptOperation.MonsterQuestAllRank, 0),
        13 => new(NpcScriptOperation.MonsterQuestZoneRank, 0),
        >= 122 and <= 126 => new(NpcScriptOperation.ScenarioQuestCheck, (int)functionId - 122),
        >= 127 and <= 131 => new(NpcScriptOperation.ScenarioQuestAccept, (int)functionId - 127),
        >= 132 and <= 136 => new(NpcScriptOperation.ScenarioQuestComplete, (int)functionId - 132),
        >= 137 and <= 141 => new(NpcScriptOperation.ScenarioQuestContinue, (int)functionId - 137),
        >= 142 and <= 144 => new(NpcScriptOperation.ScenarioQuestActive, (int)functionId - 142),
        >= 145 and <= 147 => new(NpcScriptOperation.ScenarioQuestState, (int)functionId - 145),
        >= 114 and <= 116 => new(NpcScriptOperation.QuestActive, (int)functionId - 114),
        82 => new(NpcScriptOperation.QuestState, 0),
        104 or 105 => new(NpcScriptOperation.QuestState, (int)functionId - 103),
        65 => new(NpcScriptOperation.TakeIssuedItem, 0),
        84 => new(NpcScriptOperation.HasItem, 0),
        197 => new(NpcScriptOperation.ItemCount, 0),
        198 => new(NpcScriptOperation.SecondItemCount, 0),
        119 => new(NpcScriptOperation.GiveItem, 0),
        120 => new(NpcScriptOperation.TakeItem, 0),
        182 => new(NpcScriptOperation.TakeGelder, 0),
        183 => new(NpcScriptOperation.GiveGelder, 0),
        17 => new(NpcScriptOperation.OpenBank, 0),
        16 => new(NpcScriptOperation.OpenWarehouse, 0),
        35 => new(NpcScriptOperation.OpenCashBox, 0),
        18 => new(NpcScriptOperation.TeleportCheck, 0),
        19 => new(NpcScriptOperation.TeleportStart, 0),
        148 => new(NpcScriptOperation.ImageTeleportStart, 0),
        20 => new(NpcScriptOperation.OpenCompound, 0),
        22 => new(NpcScriptOperation.OpenExchangeShop, 0),
        175 => new(NpcScriptOperation.OpenVipShop, 0),
        71 => new(NpcScriptOperation.OpenRefine, 0),
        270 => new(NpcScriptOperation.OpenPhantomRefine, 0),
        72 => new(NpcScriptOperation.OpenGrowth, 0),
        14 => new(NpcScriptOperation.MoveCheck, 0),
        118 => new(NpcScriptOperation.CheckJob, 0),
        87 => new(NpcScriptOperation.CheckDailyValue, 0),
        179 or 180 => new(NpcScriptOperation.ItemStatCheck, (int)functionId - 179),
        >= 186 and <= 195 => new(NpcScriptOperation.SkillCheckSlot, (int)functionId - 186),
        196 => new(NpcScriptOperation.SkillCheckAll, 0),
        210 or 211 => new(NpcScriptOperation.SkillCheckAll, (int)functionId - 209),
        121 => new(NpcScriptOperation.RandomMove, 0),
        15 => new(NpcScriptOperation.MoveComplete, 0),
        73 => new(NpcScriptOperation.OpenResetMix, 0),
        151 => new(NpcScriptOperation.RandomMessage, 0),
        86 => new(NpcScriptOperation.CheckGender, 0),
        >= 74 and <= 77 => new(NpcScriptOperation.FTypeOnly, (int)functionId - 74),
        >= 153 and <= 157 => new(NpcScriptOperation.PartyQuestCheck, (int)functionId - 153),
        >= 158 and <= 162 => new(NpcScriptOperation.PartyQuestAccept, (int)functionId - 158),
        >= 163 and <= 167 => new(NpcScriptOperation.PartyQuestComplete, (int)functionId - 163),
        >= 168 and <= 172 => new(NpcScriptOperation.PartyQuestSuccess, (int)functionId - 168),
        150 => new(NpcScriptOperation.OpenLookChange, 0),
        152 => new(NpcScriptOperation.OpenEquipComposing, 0),
        212 => new(NpcScriptOperation.OpenPetComposing, 0),
        255 => new(NpcScriptOperation.OpenDecompose, 0),
        256 => new(NpcScriptOperation.OpenEquipMerge, 0),
        176 => new(NpcScriptOperation.OpenEquipReform, 0),
        173 => new(NpcScriptOperation.OpenPetLevelUp, 0),
        177 => new(NpcScriptOperation.OpenPetRetrain, 0),
        237 => new(NpcScriptOperation.OpenPetMerge, 0),
        199 => new(NpcScriptOperation.OpenPetReinforce, 0),
        200 => new(NpcScriptOperation.OpenPetReinforceReset, 0),
        201 => new(NpcScriptOperation.EnterFortuneHouse, 0),
        206 => new(NpcScriptOperation.OpenItemRecycle, 0),
        207 => new(NpcScriptOperation.OpenMyCampRecycle, 0),
        208 => new(NpcScriptOperation.OpenCouponExchange, 0),
        209 => new(NpcScriptOperation.OpenEquipReform, 1),
        >= 225 and <= 235 when Wedding.CoupleRules.IsCoupleFunction(functionId) => new(NpcScriptOperation.Couple, (int)functionId),
        221 => new(NpcScriptOperation.AwakenComplete, 0),
        222 => new(NpcScriptOperation.AwakenReset, 0),
        236 => new(NpcScriptOperation.CheckAwaken, 0),
        266 => new(NpcScriptOperation.OpenMelting, 0),
        271 => new(NpcScriptOperation.MissionCheck, 0),
        HarconDefence.HarconRules.EnterFunction => new(NpcScriptOperation.HarconDefEnter, 0),
        HarconDefence.HarconRules.ShopFunction => new(NpcScriptOperation.OpenHarconShop, 0),
        HarconDefence.HarconRules.CannonFunction or HarconDefence.HarconRules.SkillFunction or HarconDefence.HarconRules.CannonCheckFunction => new(NpcScriptOperation.HarconPlay, (int)functionId),
        JumpUp.JumpUpRules.FunctionCheck => new(NpcScriptOperation.JumpCheck, 0),
        JumpUp.JumpUpRules.FunctionJump => new(NpcScriptOperation.JumpDo, 0),
        267 => new(NpcScriptOperation.OpenSlotExtend, 0),
        21 => new(NpcScriptOperation.NotifyCardBattleRank, 0),
        117 => new(NpcScriptOperation.WarpGate, 0),
        219 => new(NpcScriptOperation.MonsterSummon, 0),
        NpcSkillRules.Function => new(NpcScriptOperation.NpcSkillStart, 0),
        23 => new(NpcScriptOperation.SkillListCheck, 0),
        33 => new(NpcScriptOperation.NotifySkillRank, 0),
        34 => new(NpcScriptOperation.NotifyStatusRank, 0),
        218 => new(NpcScriptOperation.CheckEnterPartyZone, 0),
        88 or 110 or 227 => new(NpcScriptOperation.LimitTeleport, LimitTeleportRules.UserLimit(functionId) ?? 0),
        257 => new(NpcScriptOperation.WarpGate, 1),
        78 => new(NpcScriptOperation.OpenChargeTimer, 0),
        53 => new(NpcScriptOperation.GuildSetupCheck, 0),
        >= 54 and <= 58 or 67 or 68 or 70 or 85 or >= 79 and <= 81 or 174 => new(NpcScriptOperation.GuildWindow, (int)functionId),
        224 => new(NpcScriptOperation.CheckSympathizing, 0),
        223 => new(NpcScriptOperation.EventTalk, NpcEventTalk.Talk),
        254 => new(NpcScriptOperation.EventTalk, NpcEventTalk.Scene),
        268 or 269 => new(NpcScriptOperation.OpenGhostExchange, (int)functionId - 268),
        >= 273 and <= 275 => new(NpcScriptOperation.OpenSoulWindow, (int)functionId - 273),
        _ => new(NpcScriptOperation.Unhandled, 0),
    };

    public const int RandomMessageArgs = 5;
    public const int GenderCheckArgs = 2;
    public const int HighestGenderedCharacterType = 27;

    public static int GenderResult(int characterType, int argCount)
    {
        if (argCount != GenderCheckArgs || characterType < 1 || characterType > HighestGenderedCharacterType) return Refused;
        return CharacterTypeTable.IsMaleClass(characterType) ? 1 : 2;
    }

    public const int SkillListAboveRange = 2;
    public const int SkillListBelowRange = 3;
    public const int SkillListInRange = 4;

    public static int SkillListCheck(NpcTmQuestInfo info, int tmLevel)
    {
        if (info.Id == -1) return Refused;
        if (tmLevel < info.MinTmLevel) return SkillListBelowRange;
        if (info.MaxTmLevel < tmLevel) return SkillListAboveRange;
        return SkillListInRange;
    }

    public static ushort? RankKind(IReadOnlyList<ushort> args)
    {
        ArgumentNullException.ThrowIfNull(args);
        return args.Count > 0 ? args[0] : null;
    }

    public static int FTypeResult(int typeIndex, int wanted) => typeIndex == wanted ? 1 : 2;

    public static int? MessageFor(int result, IReadOnlyList<ushort> args)
    {
        ArgumentNullException.ThrowIfNull(args);
        if (result < 1) return null;
        return result <= args.Count ? args[result - 1] : Refused;
    }
}
