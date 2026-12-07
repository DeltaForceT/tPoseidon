namespace tPoseidon.Core.Game.Monsters;

public static class BossSealRules
{
    public const int TopDealerCount = 10;

    private static readonly HashSet<int> SealBossIds = new()
    {
        2029, 2072, 2097, 2123, 2138, 2152, 2213, 2216, 2295, 3030, 3231, 3244, 3310,
    };

    public static bool IsSealBoss(int monsterId) => SealBossIds.Contains(monsterId);

    public static bool GetsKillNotice(int monsterId, IReadOnlyCollection<ushort> topDealers, ushort killerEntityId)
    {
        ArgumentNullException.ThrowIfNull(topDealers);
        return IsSealBoss(monsterId) && topDealers.Contains(killerEntityId);
    }
}
