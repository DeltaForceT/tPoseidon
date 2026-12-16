using System.Globalization;
using tPoseidon.Core.LibConfig;

namespace tPoseidon.Panel;

public sealed record GrowthRow(int Id, string Original, string Value, bool Changed);

public sealed class GrowthModel : RowSessionModel
{
    private string _table = GrowthCharts.LevelExpTable;
    private string _field = GrowthCharts.ExpField;
    private int? _from;
    private int? _to;

    public GrowthModel(IGameDataBackend backend, PackFlow flow)
        : base(backend, flow, null)
    {
    }

    public string Table => _table;

    public string Field => _field;

    public int? From => _from;

    public int? To => _to;

    public IReadOnlyList<GrowthRow> Rows { get; private set; } = [];

    public GrowthCurve? Curve { get; private set; }

    public IReadOnlyList<RowKind> Tables => Session?.Kinds ?? [];

    public bool IsJob => string.Equals(_table, GrowthCharts.JobTable, StringComparison.Ordinal);

    public IReadOnlyList<string> FieldChoices => _table switch
    {
        GrowthCharts.StatusTable => GrowthCharts.StatFields,
        GrowthCharts.JobTable => JobGrowthWeights.GroupFields,
        _ => GrowthNames.ValueField(_table) is { Length: > 0 } field ? [field] : [],
    };

    public bool CanRevertRange => !Flow.Busy && Rows.Any(row => row.Changed);

    protected override string LoadingText => Loc.T(Str.GrowthEdLoading);

    public static string TableLabel(string table) => table switch
    {
        GrowthCharts.LevelExpTable => Loc.T(Str.GrowthEdTableLevel),
        GrowthNames.TmTable => Loc.T(Str.GrowthEdTableTm),
        GrowthNames.SoulTable => Loc.T(Str.GrowthEdTableSoul),
        GrowthCharts.StatusTable => Loc.T(Str.GrowthEdTableStatus),
        _ => Loc.T(Str.GrowthEdTableJob),
    };

    public static string KeyLabel(string table, int id) => table switch
    {
        GrowthCharts.LevelExpTable or GrowthNames.SoulTable => Loc.F(Str.GrowthEdLevelLine, id),
        GrowthNames.TmTable => Loc.F(Str.GrowthEdTmLevelLine, id),
        GrowthCharts.StatusTable => Loc.F(Str.GrowthEdStatLevelLine, id),
        _ => id < JobGrowthWeights.OthersRow ? Loc.F(Str.GrowthEdJobLine, id + 1) : Loc.T(Str.GrowthEdJobOthers),
    };

    public string LimitText => _table switch
    {
        GrowthCharts.LevelExpTable => Loc.F(Str.GrowthEdLimitLevel, GrowthCharts.FirstLevel, GrowthCharts.LastLevel, GrowthCharts.ExpLimit),
        GrowthNames.TmTable => Loc.F(Str.GrowthEdLimitTm, 0, GrowthNames.TmLastLevel),
        GrowthNames.SoulTable => Loc.F(Str.GrowthEdLimitSoul, 0, GrowthNames.SoulLastLevel),
        GrowthCharts.StatusTable => Loc.F(Str.GrowthEdLimitStatus, GrowthCharts.FirstStatLevel, GrowthCharts.LastStatLevel),
        _ => Loc.F(Str.GrowthEdLimitJob, JobGrowthWeights.Total),
    };

    public void SelectTable(string table)
    {
        if (Session is null || Session.KindOf(table) is null || string.Equals(table, _table, StringComparison.Ordinal))
        {
            return;
        }

        _table = table;
        _field = FieldChoices.Count > 0 ? FieldChoices[0] : string.Empty;
        _from = null;
        _to = null;
        IssueText = string.Empty;
        BulkText = string.Empty;
        Refresh();
        Raise();
    }

    public void SelectField(string field)
    {
        if (FieldChoices.Contains(field, StringComparer.Ordinal) && !string.Equals(field, _field, StringComparison.Ordinal))
        {
            _field = field;
            Refresh();
            Raise();
        }
    }

    public void SetRange(int? from, int? to)
    {
        _from = from;
        _to = to;
        Refresh();
        Raise();
    }

    public string Value(int id, string field) => Session?.Value(_table, id, field) ?? string.Empty;

    public string Original(int id, string field) => Session?.Original(_table, id, field) ?? string.Empty;

    public bool IsChanged(int id, string field) => Session?.IsChanged(_table, id, field) == true;

    public bool Edit(int id, string field, string text)
    {
        if (Session is null)
        {
            return false;
        }

        var result = Session.Set(_table, id, field, text);
        IssueText = string.Join('\n', result.Issues.Select(Describe));
        if (result.Stored)
        {
            AfterEdit();
        }
        else
        {
            Raise();
        }

        return result.Stored;
    }

    public bool Edit(int id, string text) => Edit(id, _field, text);

    public void RevertCell(int id, string field)
    {
        if (Session?.RevertCell(_table, id, field) == true)
        {
            AfterEdit();
        }
    }

    public void RevertRange()
    {
        if (Session is not null && Session.RevertRows(RowsInRange()) > 0)
        {
            AfterEdit();
        }
    }

    public BulkResult? Bulk(BulkMode mode, string amount)
    {
        if (Session is null || _field.Length == 0)
        {
            return null;
        }

        var result = Session.Bulk(RowsInRange(), _field, mode, amount ?? string.Empty);
        IssueText = string.Join('\n', result.Issues.Select(Describe).Distinct());
        BulkText = Loc.F(Str.GrowthEdBulkDone, result.Changed, result.Skipped);
        AfterEdit();
        return result;
    }

    public IReadOnlyList<RowRef> RowsInRange() =>
        Session is null ? [] : [.. Session.Ids(_table).Order().Where(id => (_from is not { } low || id >= low) && (_to is not { } high || id <= high)).Select(id => new RowRef(_table, id))];

    protected override Task<TableRowSession?> OpenAsync(OverridePack pack) => Backend.LoadGrowthAsync(pack);

    protected override void SessionReady(TableRowSession session)
    {
        session.Rules = GrowthNames.Rule;
        if (session.KindOf(_table) is null && session.Kinds.Count > 0)
        {
            _table = session.Kinds[0].Table;
            _field = FieldChoices.Count > 0 ? FieldChoices[0] : string.Empty;
        }
    }

    protected override void Refresh()
    {
        if (Session is null)
        {
            Rows = [];
            Curve = null;
            return;
        }

        if (Session.KindOf(_table) is null && Session.Kinds.Count > 0)
        {
            _table = Session.Kinds[0].Table;
            _field = FieldChoices.Count > 0 ? FieldChoices[0] : string.Empty;
        }

        var rows = new List<GrowthRow>();
        if (!IsJob && _field.Length > 0)
        {
            foreach (var row in RowsInRange())
            {
                rows.Add(new GrowthRow(row.Id, Session.Original(row.Table, row.Id, _field), Session.Value(row.Table, row.Id, _field), Session.IsChanged(row.Table, row.Id, _field)));
            }
        }

        Rows = rows;
        Curve = IsJob || _field.Length == 0 ? null : GrowthNames.Curve(Session, _table, _field, _from, _to);
    }

    public static string Number(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);
}
