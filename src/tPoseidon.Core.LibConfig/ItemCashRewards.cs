using System.Runtime.CompilerServices;

namespace tPoseidon.Core.LibConfig;

public static class ItemCashRewards
{
    public const string Field = "MyShopCash";

    public const long MaxAmount = 1_000_000_000;

    private static readonly ConditionalWeakTable<PackOverrides, IReadOnlyDictionary<int, long>> Known = new();

    public static long Of(PackOverrides pack, int itemId)
    {
        ArgumentNullException.ThrowIfNull(pack);
        return Known.GetValue(pack, Read).GetValueOrDefault(itemId);
    }

    public static IReadOnlyDictionary<int, long> All(PackOverrides pack)
    {
        ArgumentNullException.ThrowIfNull(pack);
        return Known.GetValue(pack, Read);
    }

    private static IReadOnlyDictionary<int, long> Read(PackOverrides pack) =>
        pack.LongCells(ItemNames.Tables, Field).Where(pair => pair.Value is > 0 and <= MaxAmount).ToDictionary(pair => pair.Key, pair => pair.Value);
}
