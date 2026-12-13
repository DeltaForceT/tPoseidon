namespace tPoseidon.Core.LibConfig;

public sealed record NpcTalkEntry
{
        public required int Type { get; init; }

        public required int PosId { get; init; }

        public required string MapName { get; init; }

        public string MsgTable { get; init; } = string.Empty;

    public string EventMsgTable { get; init; } = string.Empty;

    public int TutorialId { get; init; }

    public string TutorialTable { get; init; } = string.Empty;

    public int TeleportId { get; init; }
    public int TimerId { get; init; }

    public int BossPartyZone { get; init; }

    public int NpcMoveId { get; init; }

    public IReadOnlyList<int> ItemStatIds { get; init; } = Array.Empty<int>();

    public int JobTypeFlag1 { get; init; }

    public int JobTypeFlag2 { get; init; }

    public IReadOnlyList<int> SkillCheckIds { get; init; } = Array.Empty<int>();

    public string CompounderTable { get; init; } = string.Empty;

    public string ExchangeShopTable { get; init; } = string.Empty;

    public string VipShopTable { get; init; } = string.Empty;

        public int QuestId0 { get; init; }
    public int QuestId1 { get; init; }
    public int QuestId2 { get; init; }
    public int QuestId3 { get; init; }
    public int QuestId4 { get; init; }

        public int HeadMarkType { get; init; }

    public int PreCheckType { get; init; }
    public int PreCheckArg { get; init; }
    public int PreCheckYes { get; init; }
    public int PreCheckNo { get; init; }

    public int CheckQuestId0 { get; init; }
    public int CheckQuestId1 { get; init; }
    public int CheckQuestId2 { get; init; }
    public int CheckQuestNum0 { get; init; }
    public int CheckQuestNum1 { get; init; }
    public int CheckQuestNum2 { get; init; }
    public int CheckMonQuestId { get; init; }
    public int CheckMonQuestNum { get; init; }

    public int CheckItemId0 { get; init; }
    public int CheckItemCnt0 { get; init; }
    public int CheckItemId1 { get; init; }
    public int CheckItemCnt1 { get; init; }

    public int ActiveQuestId0 { get; init; }
    public int ActiveQuestId1 { get; init; }
    public int ActiveQuestId2 { get; init; }

    public int GiveItemId { get; init; }
    public int TakeItemId { get; init; }
    public int GiveGelder { get; init; }
    public int TakeGelder { get; init; }

    public bool Equals(NpcTalkEntry? other)
    {
        if (ReferenceEquals(this, other)) return true;
        if (other is null) return false;
        return Type == other.Type && PosId == other.PosId && MapName == other.MapName && MsgTable == other.MsgTable
            && TeleportId == other.TeleportId && TimerId == other.TimerId && BossPartyZone == other.BossPartyZone && NpcMoveId == other.NpcMoveId
            && ItemStatIds.SequenceEqual(other.ItemStatIds) && JobTypeFlag1 == other.JobTypeFlag1 && JobTypeFlag2 == other.JobTypeFlag2
            && SkillCheckIds.SequenceEqual(other.SkillCheckIds) && CompounderTable == other.CompounderTable && ExchangeShopTable == other.ExchangeShopTable && VipShopTable == other.VipShopTable
            && QuestId0 == other.QuestId0 && QuestId1 == other.QuestId1 && QuestId2 == other.QuestId2 && QuestId3 == other.QuestId3 && QuestId4 == other.QuestId4
            && HeadMarkType == other.HeadMarkType && PreCheckType == other.PreCheckType && PreCheckArg == other.PreCheckArg && PreCheckYes == other.PreCheckYes && PreCheckNo == other.PreCheckNo
            && CheckQuestId0 == other.CheckQuestId0 && CheckQuestId1 == other.CheckQuestId1 && CheckQuestId2 == other.CheckQuestId2
            && CheckQuestNum0 == other.CheckQuestNum0 && CheckQuestNum1 == other.CheckQuestNum1 && CheckQuestNum2 == other.CheckQuestNum2
            && CheckMonQuestId == other.CheckMonQuestId && CheckMonQuestNum == other.CheckMonQuestNum
            && CheckItemId0 == other.CheckItemId0 && CheckItemCnt0 == other.CheckItemCnt0 && CheckItemId1 == other.CheckItemId1 && CheckItemCnt1 == other.CheckItemCnt1
            && ActiveQuestId0 == other.ActiveQuestId0 && ActiveQuestId1 == other.ActiveQuestId1 && ActiveQuestId2 == other.ActiveQuestId2
            && GiveItemId == other.GiveItemId && TakeItemId == other.TakeItemId && GiveGelder == other.GiveGelder && TakeGelder == other.TakeGelder
            && TutorialId == other.TutorialId && TutorialTable == other.TutorialTable;
    }

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Type);
        hash.Add(PosId);
        hash.Add(MapName);
        hash.Add(MsgTable);
        hash.Add(TimerId);
        hash.Add(HeadMarkType);
        foreach (var id in ItemStatIds) hash.Add(id);
        foreach (var id in SkillCheckIds) hash.Add(id);
        return hash.ToHashCode();
    }
}
