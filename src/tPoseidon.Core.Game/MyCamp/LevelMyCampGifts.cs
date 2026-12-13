using tPoseidon.Core.LibConfig;

namespace tPoseidon.Core.Game.MyCamp;

public static class LevelMyCampGifts
{
    public const int NoticeMaxItems = 10;

    public static IReadOnlyList<int> ItemsAt(IReadOnlyList<GiveMyCampItemEntry> rows, int level)
    {
        ArgumentNullException.ThrowIfNull(rows);
        return rows.Where(row => row.Level == level).Select(row => row.ItemId).ToList();
    }

    public static bool Announces(IReadOnlyList<int> granted)
    {
        ArgumentNullException.ThrowIfNull(granted);
        return granted.Count is >= 1 and <= NoticeMaxItems;
    }
}
