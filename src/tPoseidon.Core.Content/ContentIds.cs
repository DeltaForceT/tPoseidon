using System.Globalization;

namespace tPoseidon.Core.Content;

public static class ContentIds
{
    public const long ItemRangeFrom = 100_000;
    public const long ItemRangeTo = 399_999;

    public static readonly string[] ItemTables = ["ItemParam2", "ItemParamCM2", "ItemParamEx", "ItemParamEx2"];

    public static IReadOnlyList<PackIdRange> FreeBlocks(IEnumerable<string> used, long from, long to)
    {
        ArgumentNullException.ThrowIfNull(used);
        var numbers = new SortedSet<long>();
        foreach (var text in used)
        {
            if (long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value) && value >= from && value <= to) numbers.Add(value);
        }

        var blocks = new List<PackIdRange>();
        var next = from;
        foreach (var value in numbers)
        {
            if (value > next) blocks.Add(new PackIdRange(next, value - 1));
            next = value + 1;
        }

        if (next <= to) blocks.Add(new PackIdRange(next, to));
        return blocks;
    }

    public static IReadOnlyList<PackIdRange> FreeBlocks(ContentBase data, string table, long from, long to)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(table);
        var info = data.Table(table);
        var key = info?.KeyFields.Count == 1 ? info.KeyFields[0].Name : null;
        if (key is null) return [new PackIdRange(from, to)];
        return FreeBlocks(data.KeyValues(table, key), from, to);
    }

    public static IReadOnlyList<PackIdRange> FreeItemBlocks(ContentBase data, long from = ItemRangeFrom, long to = ItemRangeTo)
    {
        ArgumentNullException.ThrowIfNull(data);
        var used = new List<string>();
        foreach (var table in ItemTables)
        {
            if (data.Table(table)?.KeyFields is { Count: 1 } keys) used.AddRange(data.KeyValues(table, keys[0].Name));
        }

        return FreeBlocks(used, from, to);
    }

    public static PackIdRange? FindFree(IReadOnlyList<PackIdRange> blocks, long count)
    {
        ArgumentNullException.ThrowIfNull(blocks);
        foreach (var block in blocks)
        {
            if (block.To - block.From + 1 >= count) return new PackIdRange(block.From, block.From + count - 1);
        }

        return null;
    }
}
