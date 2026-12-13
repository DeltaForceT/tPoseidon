namespace tPoseidon.Core.LibConfig;

public sealed record BossAreaInfoEntry(int Id, int MoveToZoneId, int MoveToDestId, IReadOnlyList<int> SourceZoneSlots)
{
    public const string TableName = "BossMonsterAreaInfo";
    public const int SlotCount = 10;

    public int SourceZoneCount => SourceZoneSlots.Count(zone => zone != 0);

    public IReadOnlyList<int> SourceZones => SourceZoneSlots.Take(SourceZoneCount).ToArray();
}

public sealed record BossAreaNotifyEntry(int Id, IReadOnlyList<int> SourceZoneSlots)
{
    public const string TableName = "BossMonsterAreaNotify";
    public const int SlotCount = 10;

    public int SourceZoneCount => SourceZoneSlots.Count(zone => zone != 0);

    public IReadOnlyList<int> SourceZones => SourceZoneSlots.Take(SourceZoneCount).ToArray();
}
