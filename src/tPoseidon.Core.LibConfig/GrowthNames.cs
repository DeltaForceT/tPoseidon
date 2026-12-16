using System.Globalization;

namespace tPoseidon.Core.LibConfig;

public sealed record GrowthCurve(string Table, string Field, IReadOnlyList<int> Ids, IReadOnlyList<double> Original, IReadOnlyList<double> Current);

public static class GrowthNames
{
    public const string TmTable = "TM_LEVEL2";

    public const string SoulTable = "SoulGuardianLV";

    public const string LevelFamily = "level";

    public const string TmFamily = "tm";

    public const string SoulFamily = "soul";

    public const string StatFamily = "stat";

    public const string JobFamily = "job";

    public const int TmLastLevel = 500;

    public const int SoulLastLevel = 400;

    public static IReadOnlyList<RowKind> Kinds { get; } =
    [
        new(GrowthCharts.LevelExpTable, LevelFamily, GrowthCharts.LevelField, null, [], false, false, GrowthCharts.FirstLevel, GrowthCharts.LastLevel),
        new(TmTable, TmFamily, "Level", null, [], false, false, 0, TmLastLevel),
        new(SoulTable, SoulFamily, "SoulLV", null, [], false, false, 0, SoulLastLevel),
        new(GrowthCharts.StatusTable, StatFamily, GrowthCharts.StatLevelField, null, [], false, false, GrowthCharts.FirstStatLevel, GrowthCharts.LastStatLevel),
        new(GrowthCharts.JobTable, JobFamily, GrowthCharts.TypeField, null, [], false, false, 0, JobGrowthWeights.OthersRow),
    ];

    public static IReadOnlyList<string> LibConfigTables { get; } = [TmTable, SoulTable];

    public static IReadOnlyList<string> LibConfigKeys { get; } = ["Level", "SoulLV"];

    public static IReadOnlyList<string> VirtualTables { get; } = [GrowthCharts.LevelExpTable, GrowthCharts.StatusTable, GrowthCharts.JobTable];

    public static IReadOnlyList<string> OwnedTables { get; } = [.. Kinds.Select(kind => kind.Table)];

    public static IReadOnlyList<string> Families { get; } = [LevelFamily, TmFamily, SoulFamily, StatFamily, JobFamily];

    public static IReadOnlyDictionary<string, string> KeyFields { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [TmTable] = "Level",
        [SoulTable] = "SoulLV",
    };

    public static RowKind? KindOf(string table) => Kinds.FirstOrDefault(kind => string.Equals(kind.Table, table, StringComparison.Ordinal));

    public static string ValueField(string table) => table switch
    {
        GrowthCharts.LevelExpTable => GrowthCharts.ExpField,
        TmTable => "NextTmxp",
        SoulTable => "NextSoulExp",
        _ => string.Empty,
    };

    public static bool IsCurve(string table) => table is GrowthCharts.LevelExpTable or TmTable or SoulTable;

    public static RowLimit? LimitOf(RowKind kind, string field)
    {
        ArgumentNullException.ThrowIfNull(kind);
        return kind.Table switch
        {
            GrowthCharts.LevelExpTable => new RowLimit(1, GrowthCharts.ExpLimit),
            TmTable or SoulTable => new RowLimit(1, int.MaxValue),
            GrowthCharts.StatusTable => new RowLimit(0, int.MaxValue),
            GrowthCharts.JobTable => new RowLimit(0, JobGrowthWeights.Total),
            _ => null,
        };
    }

    public static IEnumerable<CellIssue> Rule(TableRowSession session, RowRef row, string field, double value)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (IsCurve(row.Table) && row.Id > (session.KindOf(row.Table)?.KeyMin ?? 0) && CellValidator.TryNumber(session.Value(row.Table, row.Id - 1, field), out var previous) && value < previous)
        {
            yield return new CellIssue(CellIssueCode.CurveDrop, false, (row.Id - 1).ToString(CultureInfo.InvariantCulture));
        }

        if (IsCurve(row.Table) && CellValidator.TryNumber(session.Value(row.Table, row.Id + 1, field), out var next) && value > next && session.Exists(new RowRef(row.Table, row.Id + 1)))
        {
            yield return new CellIssue(CellIssueCode.CurveDrop, false, (row.Id + 1).ToString(CultureInfo.InvariantCulture));
        }

        if (row.Table == GrowthCharts.JobTable)
        {
            var total = JobGrowthWeights.GroupFields.Sum(group => string.Equals(group, field, StringComparison.Ordinal) ? value : CellValidator.TryNumber(session.Value(row.Table, row.Id, group), out var weight) ? weight : 0);
            if (Math.Abs(total - JobGrowthWeights.Total) > 0.0001)
            {
                yield return new CellIssue(CellIssueCode.WeightTotal, false, total.ToString(CultureInfo.InvariantCulture));
            }
        }
    }

    public static TableRowSession Open(LibConfigXmlReader baseline, string levelExpText, string statusText, OverridePack? pack = null, LibConfigXmlReader? extended = null)
    {
        ArgumentNullException.ThrowIfNull(baseline);
        var data = new List<RowTableData>();
        var libconfig = RowTableLoader.FromLibConfig(Kinds.Where(kind => LibConfigTables.Contains(kind.Table, StringComparer.Ordinal)), baseline, extended);
        var levelExp = GrowthCharts.ParseLevelExp(levelExpText ?? string.Empty);
        if (levelExp.Count > 0)
        {
            data.Add(Virtual(KindOf(GrowthCharts.LevelExpTable)!, [GrowthCharts.ExpField], levelExp.Select(row => (row.Level, (IReadOnlyList<string>)[row.Exp.ToString(CultureInfo.InvariantCulture)]))));
        }

        data.AddRange(libconfig.Where(table => table.Kind.Table == TmTable).Select(table => table with { Rows = [.. table.Rows.Where(row => !row.TryGetValue(table.Kind.KeyField, out var key) || !int.TryParse(key.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var level) || level <= TmLastLevel)] }));
        data.AddRange(libconfig.Where(table => table.Kind.Table == SoulTable));
        var status = GrowthCharts.ParseStatus(statusText ?? string.Empty);
        if (status.Count > 0)
        {
            data.Add(Virtual(KindOf(GrowthCharts.StatusTable)!, GrowthCharts.StatFields, status.Select(row => (row.Level, row.Values))));
        }

        data.Add(Virtual(KindOf(GrowthCharts.JobTable)!, JobGrowthWeights.GroupFields, Enumerable.Range(0, JobGrowthWeights.OthersRow + 1).Select(type => (type, (IReadOnlyList<string>)[.. (type < JobGrowthWeights.Defaults.Count ? JobGrowthWeights.Defaults[type] : [.. JobGrowthWeights.Others]).Select(weight => weight.ToString(CultureInfo.InvariantCulture))]))));
        var session = new TableRowSession(data, baseline.Overrides, pack, LimitOf) { Rules = Rule };
        return session;
    }

    public static GrowthCurve Curve(TableRowSession session, string table, string field, int? from = null, int? to = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        var ids = new List<int>();
        var original = new List<double>();
        var current = new List<double>();
        foreach (var id in session.Ids(table).Order())
        {
            if (from is { } low && id < low || to is { } high && id > high)
            {
                continue;
            }

            ids.Add(id);
            original.Add(CellValidator.TryNumber(session.Original(table, id, field), out var before) ? before : 0);
            current.Add(CellValidator.TryNumber(session.Value(table, id, field), out var after) ? after : 0);
        }

        return new GrowthCurve(table, field, ids, original, current);
    }

    private static RowTableData Virtual(RowKind kind, IReadOnlyList<string> fields, IEnumerable<(int Id, IReadOnlyList<string> Values)> rows)
    {
        var columns = new List<CellColumn> { new(kind.KeyField, "INT", true) };
        columns.AddRange(fields.Select(field => new CellColumn(field, "INT", false)));
        var list = new List<IReadOnlyDictionary<string, string>>();
        foreach (var (id, values) in rows)
        {
            var row = new Dictionary<string, string>(StringComparer.Ordinal) { [kind.KeyField] = id.ToString(CultureInfo.InvariantCulture) };
            for (var index = 0; index < fields.Count && index < values.Count; index++)
            {
                row[fields[index]] = values[index];
            }

            list.Add(row);
        }

        return new RowTableData(kind, columns, list, new HashSet<int>());
    }
}
