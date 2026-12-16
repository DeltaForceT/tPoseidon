using System.Globalization;
using tPoseidon.Core.LibConfig;

namespace tPoseidon.Panel;

public enum PetPick
{
    None,
    Field,
    CloneFor,
}

public sealed class PetsModel : RowSessionModel
{
    public const int ShownLimit = 400;

    public const int PickLimit = 60;

    private string _query = string.Empty;
    private string? _family;
    private int? _itemFilter;
    private bool _changedOnly;
    private RowRef? _selected;
    private string _pickQuery = string.Empty;

    public PetsModel(IGameDataBackend backend, PackFlow flow, Func<ItemEditorSession?>? items = null)
        : base(backend, flow, items)
    {
    }

    public IReadOnlyList<RowListItem> Matches { get; private set; } = [];

    public IReadOnlyList<RowListItem> Shown { get; private set; } = [];

    public bool Truncated => Matches.Count > ShownLimit;

    public RowRef? Selected => _selected;

    public RowListItem? SelectedItem => _selected is { } row ? Session?.Find(row) : null;

    public RowKind? SelectedKind => _selected is { } row ? Session?.KindOf(row.Table) : null;

    public IReadOnlyList<string> Families => Session?.Families ?? [];

    public PetPick Picking { get; private set; }

    public string PickField { get; private set; } = string.Empty;

    public IReadOnlyList<ItemListItem> PickResults { get; private set; } = [];

    public bool CanClone => !Flow.Busy && _selected is { } row && Session?.IsExternal(row) == false;

    public bool CanDeleteClone => !Flow.Busy && _selected is { } row && Session?.IsClone(row) == true;

    public bool CanRevertRow => !Flow.Busy && _selected is { } row && Session?.HasChanges(row) == true;

    public bool SelectedIsExternal => _selected is { } row && Session?.IsExternal(row) == true;

    protected override string LoadingText => Loc.T(Str.PetEdLoading);

    public string Query
    {
        get => _query;
        set
        {
            _query = value ?? string.Empty;
            Refilter();
        }
    }

    public string? FamilyFilter
    {
        get => _family;
        set
        {
            _family = value;
            Refilter();
        }
    }

    public int? ItemFilter
    {
        get => _itemFilter;
        set
        {
            _itemFilter = value;
            Refilter();
        }
    }

    public bool ChangedOnly
    {
        get => _changedOnly;
        set
        {
            _changedOnly = value;
            Refilter();
        }
    }

    public string PickQuery
    {
        get => _pickQuery;
        set
        {
            _pickQuery = value ?? string.Empty;
            SearchPick();
            Raise();
        }
    }

    public IReadOnlyList<CellColumn> ItemColumns
    {
        get
        {
            if (Session is null || SelectedKind is not { } kind)
            {
                return [];
            }

            return [.. kind.ItemFields.Select(field => Session.Column(kind.Table, field)).OfType<CellColumn>()];
        }
    }

    public IReadOnlyList<CellColumn> PlainColumns
    {
        get
        {
            if (Session is null || SelectedKind is not { } kind)
            {
                return [];
            }

            return [.. Session.Columns(kind.Table).Where(column => !column.IsKey && !kind.ItemFields.Contains(column.Name, StringComparer.Ordinal))];
        }
    }

    public IReadOnlyList<RowListItem> OtherRows => _selected is { } row && Session is not null && SelectedKind is { KeyIsItem: true } ? [.. Session.RowsOfKey(row.Id).Where(other => other.Ref != row)] : [];

    public IReadOnlyList<string> BulkFields => Session is null ? [] : Session.BulkFields(Matches.Select(item => item.Ref));

    public IReadOnlyList<string> PreviewLines
    {
        get
        {
            if (Session is null || SelectedKind is not { } kind || _selected is not { } row)
            {
                return [];
            }

            var lines = new List<string>();
            foreach (var column in Session.Columns(kind.Table).Where(column => !column.IsKey).Take(8))
            {
                var value = Session.Value(row.Table, row.Id, column.Name).Trim();
                if (value.Length == 0 || value == "0")
                {
                    continue;
                }

                if (kind.ItemFields.Contains(column.Name, StringComparer.Ordinal) && int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var item))
                {
                    value = ItemInfo(item).Name + " (" + value + ")";
                }

                lines.Add(column.Name + ": " + value);
            }

            return lines;
        }
    }

    public static string FamilyLabel(string family) => family switch
    {
        PetNames.PropertyFamily => Loc.T(Str.PetEdFamilyProperty),
        PetNames.EvolutionFamily => Loc.T(Str.PetEdFamilyEvolution),
        PetNames.FeedFamily => Loc.T(Str.PetEdFamilyFeed),
        PetNames.RetrainFamily => Loc.T(Str.PetEdFamilyRetrain),
        PetNames.ReinforceFamily => Loc.T(Str.PetEdFamilyReinforce),
        PetNames.AutoDrillFamily => Loc.T(Str.PetEdFamilyAutoDrill),
        PetNames.DigFamily => Loc.T(Str.PetEdFamilyDig),
        _ => Loc.T(Str.PetEdFamilySpeech),
    };

    public static string FieldLabel(string field) => field;

    public string Label(RowListItem item)
    {
        if (item.Name.Length > 0)
        {
            return item.Name;
        }

        var kind = Session?.KindOf(item.Table);
        return kind is { KeyIsItem: true } ? ItemInfo(item.Id).Name : item.Table + " " + item.Id.ToString(CultureInfo.InvariantCulture);
    }

    public string ItemsText(RowListItem item) => string.Join(", ", item.Items.Take(4).Select(id => ItemInfo(id).Name)) + (item.Items.Count > 4 ? " ..." : string.Empty);

    public IReadOnlyList<ItemUsage> UsageOf(int itemId)
    {
        if (Session is null || itemId <= 0)
        {
            return [];
        }

        var lines = new List<ItemUsage>();
        foreach (var use in Session.Using(itemId).Take(ItemUsageIndex.PerKind * 2))
        {
            lines.Add(new ItemUsage(ItemUsageKind.Pet, Label(use.Row) + " (" + use.Row.Table + " " + use.Row.Id.ToString(CultureInfo.InvariantCulture) + ")", use.Field) { Section = GameDataModel.PetsKey, SectionTable = use.Row.Table, SectionId = use.Row.Id });
        }

        return lines;
    }

    public void Select(RowRef row)
    {
        _selected = Session?.Find(row) is null ? null : row;
        IssueText = string.Empty;
        BulkText = string.Empty;
        Picking = PetPick.None;
        PickField = string.Empty;
        RefreshDiff();
        Raise();
    }

    public string Value(string field) => _selected is { } row && Session is not null ? Session.Value(row.Table, row.Id, field) : string.Empty;

    public string Original(string field) => _selected is { } row && Session is not null ? Session.Original(row.Table, row.Id, field) : string.Empty;

    public bool IsChanged(string field) => _selected is { } row && Session?.IsChanged(row.Table, row.Id, field) == true;

    public int ItemValue(string field) => int.TryParse(Value(field).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var id) ? id : 0;

    public bool Edit(string field, string text)
    {
        if (_selected is not { } row || Session is null)
        {
            return false;
        }

        var result = Session.Set(row.Table, row.Id, field, text);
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

    public void BeginPick(string field)
    {
        if (_selected is null)
        {
            return;
        }

        Picking = PetPick.Field;
        PickField = field;
        SearchPick();
        Raise();
    }

    public void BeginCloneFor()
    {
        if (!CanClone)
        {
            return;
        }

        Picking = PetPick.CloneFor;
        PickField = string.Empty;
        SearchPick();
        Raise();
    }

    public void CancelPick()
    {
        Picking = PetPick.None;
        PickField = string.Empty;
        Raise();
    }

    public bool Choose(int itemId)
    {
        if (Picking == PetPick.None || _selected is null)
        {
            return false;
        }

        var stored = Picking == PetPick.CloneFor ? CloneFor(itemId) : Edit(PickField, itemId.ToString(CultureInfo.InvariantCulture));
        if (stored)
        {
            Picking = PetPick.None;
            PickField = string.Empty;
            Raise();
        }

        return stored;
    }

    public bool Clear(string field) => Edit(field, "0");

    public bool DeleteSelectedClone()
    {
        if (_selected is not { } row || Session is null || !Session.DeleteClone(row))
        {
            return false;
        }

        _selected = null;
        AfterEdit();
        return true;
    }

    public BulkResult? Bulk(string field, BulkMode mode, string amount)
    {
        if (Session is null || field.Length == 0)
        {
            return null;
        }

        var result = Session.Bulk(Matches.Where(item => !item.IsExternal).Select(item => item.Ref), field, mode, amount ?? string.Empty);
        IssueText = string.Join('\n', result.Issues.Select(Describe).Distinct());
        BulkText = Loc.F(Str.PetEdBulkDone, result.Changed, result.Skipped);
        AfterEdit();
        return result;
    }

    public void RevertCell(string field)
    {
        if (_selected is { } row && Session?.RevertCell(row.Table, row.Id, field) == true)
        {
            AfterEdit();
        }
    }

    public void RevertRow()
    {
        if (_selected is { } row && Session is not null && Session.RevertRow(row) > 0)
        {
            AfterEdit();
        }
    }

    protected override Task<TableRowSession?> OpenAsync(OverridePack pack) => Backend.LoadPetsAsync(pack);

    protected override void SessionReady(TableRowSession session)
    {
        session.Rules = PetNames.Rule;
    }

    protected override void Refresh()
    {
        if (_selected is { } row && Session?.Find(row) is null)
        {
            _selected = null;
        }

        Search();
        SearchPick();
    }

    protected override void ResetSelection()
    {
        _selected = null;
        Picking = PetPick.None;
        PickField = string.Empty;
    }

    private bool CloneFor(int itemId)
    {
        if (_selected is not { } row || Session is null)
        {
            return false;
        }

        var result = Session.Clone(row, itemId);
        if (!result.Done)
        {
            IssueText = result.Problem is { } problem ? Describe(new CellIssue(problem, true, itemId.ToString(CultureInfo.InvariantCulture))) : string.Empty;
            Raise();
            return false;
        }

        IssueText = string.Empty;
        AfterEdit();
        Select(result.Ref);
        return true;
    }

    private void Refilter()
    {
        Search();
        Raise();
    }

    private void Search()
    {
        Matches = Session is null ? [] : Session.Search(new RowFilter { Query = _query, Family = _family, ItemId = _itemFilter, ChangedOnly = _changedOnly });
        Shown = Truncated ? Matches.Take(ShownLimit).ToList() : Matches;
    }

    private void SearchPick()
    {
        PickResults = Picking != PetPick.None ? SearchItems(_pickQuery, PickLimit) : [];
    }
}
