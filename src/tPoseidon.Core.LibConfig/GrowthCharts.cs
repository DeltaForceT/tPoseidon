using System.Globalization;

namespace tPoseidon.Core.LibConfig;

public static class GrowthCharts
{
    public const string LevelExpFile = "gulim14.fnt2";

    public const string StatusFile = "gulim13.fnt2";

    public const string LevelExpTable = "LevelExp";

    public const string StatusTable = "StatusChart";

    public const string JobTable = "JobGrowth";

    public const string LevelField = "Level";

    public const string ExpField = "Exp";

    public const string StatLevelField = "StatLevel";

    public const string TypeField = "Type";

    public const int FirstLevel = 1;

    public const int LastLevel = 400;

    public const int FirstStatLevel = 1;

    public const int LastStatLevel = 999;

    public const int ExpLimit = int.MaxValue / 10;

    public const int ExpScale = 10;

    public static IReadOnlyList<string> StatFields { get; } = ["AP", "AC", "DX", "MP", "MA", "MD", "WT", "DA", "LK", "HP", "DP", "HV"];

    public static IReadOnlyList<(int Level, int Exp)> ParseLevelExp(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var rows = new List<(int, int)>();
        foreach (var line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var fields = line.Split('\t', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (fields.Length >= 3 && int.TryParse(fields[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var level) && int.TryParse(fields[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var exp))
            {
                rows.Add((level, exp));
            }
        }

        return rows;
    }

    public static int HighestLevel(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var rows = ParseLevelExp(text);
        return rows.Count == 0 ? 0 : rows.Max(row => row.Level);
    }

    public static string RenderLevelExp(string source, IReadOnlyDictionary<int, int> exp)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(exp);
        var lines = source.Split('\n');
        long total = 0;
        for (var i = 0; i < lines.Length; i++)
        {
            var terminator = lines[i].EndsWith('\r') ? "\r" : string.Empty;
            var fields = lines[i].TrimEnd('\r').Split('\t');
            if (fields.Length < 4 || !int.TryParse(fields[0].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var level) || !int.TryParse(fields[1].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var original))
            {
                continue;
            }

            var value = exp.TryGetValue(level, out var changed) ? changed : original;
            var scaled = (long)value * ExpScale;
            total += scaled;
            lines[i] = string.Join('\t', fields[0], value.ToString(CultureInfo.InvariantCulture), scaled.ToString(CultureInfo.InvariantCulture), total.ToString(CultureInfo.InvariantCulture)) + terminator;
        }

        return string.Join('\n', lines);
    }

    public static string OverlayLevelExp(string source, OverridePack? pack)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (pack is null || !pack.Enabled || !pack.HasTable(LevelExpTable))
        {
            return source;
        }

        var changes = new Dictionary<int, int>();
        foreach (var cell in pack.Cells.Where(cell => cell.Table == LevelExpTable && cell.Field == ExpField))
        {
            if (int.TryParse(cell.Row, NumberStyles.Integer, CultureInfo.InvariantCulture, out var level) && int.TryParse(cell.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) && level >= FirstLevel && value is >= 1 and <= ExpLimit)
            {
                changes[level] = value;
            }
        }

        return changes.Count == 0 ? source : RenderLevelExp(source, changes);
    }

    public static IReadOnlyList<(int Level, IReadOnlyList<string> Values)> ParseStatus(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var rows = new List<(int, IReadOnlyList<string>)>();
        foreach (var line in text.Split('\n'))
        {
            var fields = line.TrimEnd('\r').Split('\t');
            if (fields.Length < StatFields.Count * 3 || !int.TryParse(fields[0].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var level) || level < FirstStatLevel || level > LastStatLevel)
            {
                continue;
            }

            rows.Add((level, [.. Enumerable.Range(0, StatFields.Count).Select(stat => fields[stat * 3 + 2].Trim())]));
        }

        return rows;
    }

    public static string RenderStatus(string source, Func<int, int, string?> changed)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(changed);
        var lines = source.Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var terminator = lines[i].EndsWith('\r') ? "\r" : string.Empty;
            var fields = lines[i].TrimEnd('\r').Split('\t');
            if (fields.Length < StatFields.Count * 3 || !int.TryParse(fields[0].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var level) || level < FirstStatLevel || level > LastStatLevel)
            {
                continue;
            }

            var touched = false;
            for (var stat = 0; stat < StatFields.Count; stat++)
            {
                if (changed(level, stat) is { } value)
                {
                    fields[stat * 3 + 2] = value;
                    touched = true;
                }
            }

            if (touched)
            {
                lines[i] = string.Join('\t', fields) + terminator;
            }
        }

        return string.Join('\n', lines);
    }

    public static string OverlayStatus(string source, OverridePack? pack)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (pack is null || !pack.Enabled || !pack.HasTable(StatusTable))
        {
            return source;
        }

        var changes = new Dictionary<(int, int), string>();
        foreach (var cell in pack.Cells.Where(cell => cell.Table == StatusTable))
        {
            var stat = StatFields.ToList().IndexOf(cell.Field);
            if (stat >= 0 && int.TryParse(cell.Row, NumberStyles.Integer, CultureInfo.InvariantCulture, out var level) && int.TryParse(cell.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) && value >= 0)
            {
                changes[(level, stat)] = value.ToString(CultureInfo.InvariantCulture);
            }
        }

        return changes.Count == 0 ? source : RenderStatus(source, (level, stat) => changes.GetValueOrDefault((level, stat)));
    }

    public static IReadOnlyList<short[]> OverlayJobWeights(OverridePack? pack, out short[] others)
    {
        var types = JobGrowthWeights.Defaults.Select(row => (short[])row.Clone()).ToArray();
        others = [.. JobGrowthWeights.Others];
        if (pack is null || !pack.Enabled || !pack.HasTable(JobTable))
        {
            return types;
        }

        foreach (var cell in pack.Cells.Where(cell => cell.Table == JobTable))
        {
            if (!int.TryParse(cell.Row, NumberStyles.Integer, CultureInfo.InvariantCulture, out var type) || !short.TryParse(cell.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var weight) || weight is < 0 or > JobGrowthWeights.Total)
            {
                continue;
            }

            var group = JobGrowthWeights.GroupFields.ToList().IndexOf(cell.Field);
            if (group < 0)
            {
                continue;
            }

            if (type >= 0 && type < types.Length)
            {
                types[type][group] = weight;
            }
            else if (type == JobGrowthWeights.OthersRow)
            {
                others[group] = weight;
            }
        }

        return types;
    }
}
