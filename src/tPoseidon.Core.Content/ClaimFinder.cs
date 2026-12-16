using System.Globalization;

namespace tPoseidon.Core.Content;

public sealed record ClaimWindow(long From, long To);

public static class ClaimFinder
{
    public const long OpenWindowTo = 2_000_000_000;

    private static readonly string[] MonsterTables = ["MonsterParamEx2", "CharacterInfo"];

    private static readonly string[] CompoundTables = ["Compound_Potion", "Compound_Rare", "Compound_Throw"];

    public static IReadOnlyList<string> Group(string table)
    {
        if (ContentIds.ItemTables.Contains(table, StringComparer.Ordinal)) return ContentIds.ItemTables;
        if (MonsterTables.Contains(table, StringComparer.Ordinal)) return MonsterTables;
        if (CompoundTables.Contains(table, StringComparer.Ordinal)) return CompoundTables;
        return [table];
    }

    public static ClaimWindow Window(string table)
    {
        if (ContentIds.ItemTables.Contains(table, StringComparer.Ordinal)) return new ClaimWindow(ContentIds.ItemRangeFrom, ContentIds.ItemRangeTo);
        if (ClientTables.LimitOf(table) is { } limit) return new ClaimWindow(1, limit.MaxKey);
        return new ClaimWindow(1, OpenWindowTo);
    }

    public static IReadOnlyList<PackIdRange> Taken(string table, IEnumerable<ContentPack> packs, PackDraft? draft = null)
    {
        ArgumentNullException.ThrowIfNull(packs);
        var group = Group(table);
        var taken = new List<PackIdRange>();
        foreach (var pack in packs)
        {
            if (draft is not null && string.Equals(pack.Id, draft.Id, StringComparison.Ordinal)) continue;
            foreach (var name in group)
            {
                if (pack.Claims.TryGetValue(name, out var ranges)) taken.AddRange(ranges);
            }
        }

        if (draft is not null)
        {
            foreach (var name in group) taken.AddRange(draft.ClaimsOf(name));
        }

        return taken;
    }

    public static bool HasSingleKey(ContentBase data, string table) => data.Table(table)?.KeyFields is { Count: 1 };

    public static IReadOnlyList<PackIdRange> FreeBlocks(ContentBase data, string table, IEnumerable<PackIdRange> taken)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentException.ThrowIfNullOrEmpty(table);
        ArgumentNullException.ThrowIfNull(taken);
        var window = Window(table);
        var used = new List<string>();
        foreach (var name in Group(table))
        {
            if (data.Table(name)?.KeyFields is { Count: 1 } keys) used.AddRange(data.KeyValues(name, keys[0].Name));
        }

        var blocked = new SortedSet<long>();
        foreach (var text in used)
        {
            if (long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value) && value >= window.From && value <= window.To) blocked.Add(value);
        }

        var spans = taken.Where(range => range.To >= window.From && range.From <= window.To).OrderBy(range => range.From).ToList();
        var blocks = new List<PackIdRange>();
        var next = window.From;
        var index = 0;
        var numbers = blocked.ToList();
        while (next <= window.To)
        {
            while (index < numbers.Count && numbers[index] < next) index++;
            var span = spans.FirstOrDefault(range => range.Contains(next));
            if (span != default)
            {
                next = span.To + 1;
                continue;
            }

            if (index < numbers.Count && numbers[index] == next)
            {
                next++;
                continue;
            }

            var end = window.To;
            if (index < numbers.Count) end = Math.Min(end, numbers[index] - 1);
            var after = spans.FirstOrDefault(range => range.From > next);
            if (after != default) end = Math.Min(end, after.From - 1);
            blocks.Add(new PackIdRange(next, end));
            next = end + 1;
        }

        return blocks;
    }

    public static PackIdRange? Find(ContentBase data, string table, long count, IEnumerable<PackIdRange> taken)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (count < 1 || !HasSingleKey(data, table)) return null;
        var blocks = FreeBlocks(data, table, taken);
        var highest = HighestKey(data, table);
        var above = blocks.Where(block => block.To > highest).Select(block => block.From > highest ? block : new PackIdRange(highest + 1, block.To));
        return ContentIds.FindFree(above.ToList(), count) ?? ContentIds.FindFree(blocks, count);
    }

    public static long HighestKey(ContentBase data, string table)
    {
        var window = Window(table);
        long highest = 0;
        foreach (var name in Group(table))
        {
            if (data.Table(name)?.KeyFields is not { Count: 1 } keys) continue;
            foreach (var text in data.KeyValues(name, keys[0].Name))
            {
                if (long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value) && value <= window.To && value > highest) highest = value;
            }
        }

        return highest;
    }
}
