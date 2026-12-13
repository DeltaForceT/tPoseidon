using tPoseidon.Core.LibConfig;

namespace tPoseidon.Core.Game.Items;

public readonly record struct PresentGrant(int ItemId, int Count);

public static class PresentRolls
{
    public const int WeightedType = 0;
    public const int DistinctType = 1;
    public const int InOrderType = 2;
    public const int DistinctTries = 32;
    public const int GiftBoxEffect = 22;
    public const int RandomBoxEffect = 47;

    public static bool IsGiftBox(int effect) => effect == GiftBoxEffect;
    public const int SmallestCount = 1;

    public static IReadOnlyList<PresentGrant> Roll(PresentItemEntry entry, Func<int, int> randomBelow)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(randomBelow);
        var drops = entry.Drops.Where(drop => drop.ItemId > 0).ToList();
        if (drops.Count == 0 || entry.DropCount <= 0) return [];
        var picked = new List<PresentDrop>(entry.DropCount);
        switch (entry.Type)
        {
            case InOrderType:
                picked.AddRange(drops.Take(entry.DropCount));
                break;
            case DistinctType:
                for (var i = 0; i < entry.DropCount; i++)
                {
                    for (var attempt = 0; attempt < DistinctTries; attempt++)
                    {
                        var candidate = Pick(drops, randomBelow);
                        if (candidate is { } drop && picked.All(held => held.ItemId != drop.ItemId))
                        {
                            picked.Add(drop);
                            break;
                        }
                    }
                }
                break;
            default:
                for (var i = 0; i < entry.DropCount; i++)
                {
                    if (Pick(drops, randomBelow) is { } drop) picked.Add(drop);
                }
                break;
        }
        return picked.Select(drop => new PresentGrant(drop.ItemId, Math.Max(SmallestCount, drop.Count))).ToList();
    }

    public static bool Generate(
        PresentItemEntry entry,
        List<PresentGrant> entries,
        Func<int, bool> isStackable,
        Func<int, int> weightOf,
        Func<int, int> randomBelow,
        ref int created,
        ref long weight)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(isStackable);
        ArgumentNullException.ThrowIfNull(weightOf);
        ArgumentNullException.ThrowIfNull(randomBelow);
        var drops = entry.Drops.Where(drop => drop.ItemId > 0).ToList();
        if (drops.Count == 0 || entry.DropCount <= 0) return false;
        for (var draw = 0; draw < entry.DropCount; draw++)
        {
            PresentDrop? chosen = null;
            switch (entry.Type)
            {
                case WeightedType:
                    chosen = Pick(drops, randomBelow);
                    break;
                case DistinctType:
                    for (var attempt = 0; attempt < DistinctTries; attempt++)
                    {
                        chosen = Pick(drops, randomBelow);
                        if (chosen is not { } candidate || IndexOf(entries, draw, candidate.ItemId) < 0) break;
                    }
                    break;
                case InOrderType:
                    if (draw < drops.Count) chosen = drops[draw];
                    break;
                default:
                    chosen = drops[0];
                    break;
            }
            if (chosen is not { } drop) return false;
            var count = Math.Max(SmallestCount, drop.Count);
            var joined = isStackable(drop.ItemId) ? IndexOf(entries, draw, drop.ItemId) : -1;
            if (joined >= 0)
            {
                entries[joined] = entries[joined] with { Count = entries[joined].Count + count };
                continue;
            }
            entries.Add(new PresentGrant(drop.ItemId, count));
            created++;
            weight += (long)weightOf(drop.ItemId) * count;
        }
        return true;
    }

    private static int IndexOf(List<PresentGrant> entries, int searched, int itemId)
    {
        var limit = Math.Min(searched, entries.Count);
        for (var i = 0; i < limit; i++)
        {
            if (entries[i].ItemId == itemId) return i;
        }
        return -1;
    }

    public static IReadOnlyList<PresentGrant> Merge(IEnumerable<PresentGrant> grants, Func<int, bool> isStackable)
    {
        ArgumentNullException.ThrowIfNull(grants);
        ArgumentNullException.ThrowIfNull(isStackable);
        var merged = new List<PresentGrant>();
        foreach (var grant in grants)
        {
            var index = isStackable(grant.ItemId) ? merged.FindIndex(held => held.ItemId == grant.ItemId) : -1;
            if (index >= 0) merged[index] = merged[index] with { Count = merged[index].Count + grant.Count };
            else merged.Add(grant);
        }
        return merged;
    }

    private static PresentDrop? Pick(List<PresentDrop> drops, Func<int, int> randomBelow)
    {
        var total = drops.Sum(drop => Math.Max(0, drop.Rate));
        if (total <= 0) return null;
        var roll = randomBelow(total);
        foreach (var drop in drops)
        {
            var rate = Math.Max(0, drop.Rate);
            if (roll < rate) return drop;
            roll -= rate;
        }
        return null;
    }
}
