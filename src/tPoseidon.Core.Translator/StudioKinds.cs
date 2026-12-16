using System.Text.RegularExpressions;

namespace tPoseidon.Core.Translator;

public enum StudioKind
{
    NpcNames,
    NpcDialogue,
    MonsterNames,
    ItemNames,
    ItemDescriptions,
    SkillNames,
    SkillDescriptions,
    Quests,
    Maps,
    Ui,
    System,
    Other,
}

public static class StudioKinds
{
    private sealed record Rule(Regex Table, Regex? Column, StudioKind Kind);

    private static readonly Rule[] Rules =
    [
        Of("^(NpcMsg_|S_NpcMsg_|NpcEventMsg_|NpcEvent_Msg_|NpcMag_|NpcTalk_|NpcEventTalk_|NpcEventScene_|eZoneID_|SkillShopTalk_|Shop_|EscortNpcTalk$|PartyZoneBossInfo$|NPCMotionInfo$|ShopNPCMotionInfo$|SkillShopNPCMotionInfo$|PetSpeech|MonSpeech_|Tactics_s?Mon|Mon_TacticsTest|Monster_TacticsEX$)", "^(?!Skill_Name$|Abillity$|Property$|Comment$)", StudioKind.NpcDialogue),
        Of("^BossMonsterparamEx$", "^Speech", StudioKind.NpcDialogue),
        Of("^(Tactics_s?Mon|ScMon_)", "^(Comment|SkillComment)$", StudioKind.MonsterNames),
        Of("^(CharacterInfo|TutoCourse_Npc|SoulGuardianParam|SourceInfo|NpcMarkInfo|GuardianRareTitle|NpcSummonMonsterTable|Npc_TimeTable|JobTypeInfo|ChrTypeInfo|InvitationCardInfo)", null, StudioKind.NpcNames),
        Of("^(MonsterParamEx|BossMonsterparamEx|MonsterDebuffResist|MonsterMatchParam|Monster_TacticsEX|MonsterParam)", null, StudioKind.MonsterNames),
        Of("^(SkillParam|RuneStoneSkillParam|SkillParam_Item|SkillShopItem_|ImprintSkillInfo|SkillMasterInfo|RuneSkill_Info|MagicElementExplanation)", "^(Name|Skill_Name)$", StudioKind.SkillNames),
        Of("^(SkillParam|RuneStoneSkillParam|ImprintSkillInfo|SkillMasterInfo|RuneSkill_Info|MagicElementExplanation)", null, StudioKind.SkillDescriptions),
        Of("^(QuestInfo|QuestRef_|QuestResult_|QuestResuit_|S_QuestResult|MonsterQuest|PMonQuestResult|PartyMonQuestInfo|ScenarioQuest|ToolTip_|MissionInfo|QuestStrings$)", null, StudioKind.Quests),
        Of("^(MapInfoEx|WorldMap_RegionInfo|RegionType|Mapboard|GuildGameTypeInfo|PuzzleMapParam|TeleportAdv|ExpmapHelper|MapStrings|LevelPortParam|RandomPortParam|SpotGroupInfo|TeleportStrings|MapsignUIParams|MiniMapUIParams)", null, StudioKind.Maps),
        Of("^(ItemParam|ItemParamCM|ItemParamEx|MCItemParam|MCItemParamBase|SetItemParam|CMSetItemParam|CampSetItemParamCM|Item_SkillCardParam|Card_SpecialSet|CardIdentify_|TodayCardParam|ShopItem_|R_ShopItem_|Spot_ShopItem_|GuildShopGoodsTable|ExchangeShopContents|Compound_|ExchangeMarriage|PostBoxLevelUpGiftInfo|VIPShop|SoulSeedParam|SoulEquipmentCraftInfo|PetDigItemParam)", "^(Name|Name_Eng|Job|GoodsName|ItemName_\\d+|Word|Title|Message|Sender|SpeedText)$", StudioKind.ItemNames),
        Of("^(ItemParam|ItemParamCM|ItemParamEx|MCItemParam|CampSetItemParamCM|DecompoundDummyItem|GeneralTimerItem|ExchangeShopContents|Compound_|MapItem_|RecycleExceptItem|RecyExceptMCItem|VIPShop|GuildShopGoodsTable|ExchangeMarriage|KeyItemRateInfo|RefineLevelTable|Item(Refine|Maturing)|ItemRefineCostDiscount|EquipReform|EquipFusionSupportItemTable|Maturing_Compound|TodayCardParam|CardIdentify_|PostBoxLevelUpGiftInfo|PetLevelUpInfo)", "^(Comment|Comment_Eng|Use|Desc|Description|GoodsComment|desc)$", StudioKind.ItemDescriptions),
        Of("(UIParams|UIParam|UIStrings|UIDefine|UITooltip|UIParams\\d+)$", null, StudioKind.Ui),
        Of("^(DetailedViewParams|MCButtonTooltip|MCHelpText|MCUIParams|OptionUITooltip|SystemHelp|InfoViewStrings|PurShopUIDefine|CommonMBParams|ChatMacroStrings|GuardianUIParams\\d*|RShopString|ProfileStrings)$", null, StudioKind.Ui),
        Of("(Strings?|Msgs?|ErrorMsg|ReturnMsg|ErrorString|StringInfo|StringTbl|Str|string)$", null, StudioKind.System),
        Of("^(StringTable|WordStrings|GMStrings|GMKeywordStrings|SleepUserReward_Strings|PKStrings|HarconAlarmUI|CardBattleStrings|ChatStrings|FLServerReturnMsg|JumpingChrInfo|HeadNoticeUIParams|GuildHistoryItem|GuildSetupInfo|PostSetupInfo|PartyTypeComment|MarriageOfficiateMessage|MarriageTitleInfo|CoupleTitleInfo|WeddingHallInfo)$", null, StudioKind.System),
    ];

    public static StudioKind Of(string table, string column)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(column);
        foreach (var rule in Rules)
        {
            if (rule.Table.IsMatch(table) && (rule.Column is null || rule.Column.IsMatch(column)))
            {
                return rule.Kind;
            }
        }

        return StudioKind.Other;
    }

    public static StudioKind Of(IEnumerable<StudioLocation> where)
    {
        ArgumentNullException.ThrowIfNull(where);
        foreach (var location in where)
        {
            var kind = Of(location.Table, location.Column);
            if (kind != StudioKind.Other)
            {
                return kind;
            }
        }

        return StudioKind.Other;
    }

    private static Rule Of(string table, string? column, StudioKind kind) => new(new Regex(table, RegexOptions.CultureInvariant), column is null ? null : new Regex(column, RegexOptions.CultureInvariant), kind);
}
