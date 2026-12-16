using System.Globalization;
using tPoseidon.Core.LibConfig;

namespace tPoseidon.Panel;

public sealed record SetMemberRow(string Field, int ItemId);

public sealed class SetsModel
{
    public const int ShownLimit = 400;

    public const int PickLimit = 60;

    private readonly PackFlow _flow;
    private readonly IGameDataBackend _backend;
    private readonly Func<ItemEditorSession?> _items;
    private string _query = string.Empty;
    private string? _table;
    private int? _itemFilter;
    private bool _changedOnly;
    private SetRef? _selected;
    private string _pickQuery = string.Empty;

    public SetsModel(IGameDataBackend backend, PackFlow flow, Func<ItemEditorSession?> items)
    {
        _backend = backend ?? throw new ArgumentNullException(nameof(backend));
        _flow = flow ?? throw new ArgumentNullException(nameof(flow));
        _items = items ?? throw new ArgumentNullException(nameof(items));
        _flow.Changed += Raise;
    }

    public event Action? Changed;

    public event Action<int>? OpenItemRequested;

    public PackFlow Flow => _flow;

    public ItemEditorSession? Session => _items();

    public bool IsLoaded => Session is not null;

    public string IssueText { get; private set; } = string.Empty;

    public string BulkText { get; private set; } = string.Empty;

    public IReadOnlyList<SetListItem> Matches { get; private set; } = [];

    public IReadOnlyList<SetListItem> Shown { get; private set; } = [];

    public bool Truncated => Matches.Count > ShownLimit;

    public int Total => Session?.SetCount ?? 0;

    public IReadOnlyList<string> DiffLines { get; private set; } = [];

    public tPoseidon.Core.ClientArt.ClientArtLibrary? Art => _backend.Art;

    public SetRef? Selected => _selected;

    public SetListItem? SelectedItem => _selected is { } set ? Session?.FindSet(set) : null;

    public bool Picking { get; private set; }

    public string PickField { get; private set; } = string.Empty;

    public IReadOnlyList<ItemListItem> PickResults { get; private set; } = [];

    public bool CanClone => !_flow.Busy && _selected is { } set && Session?.IsSetExternal(set) == false;

    public bool CanDeleteClone => !_flow.Busy && _selected is { } set && Session?.IsSetClone(set) == true;

    public bool CanRevertSet => !_flow.Busy && _selected is { } set && Session?.SetHasChanges(set) == true;

    public bool CanUndo => !_flow.Busy && Session is { CanUndo: true };

    public bool CanRedo => !_flow.Busy && Session is { CanRedo: true };

    public bool CanRevertAll => !_flow.Busy && Session is { ChangeCount: > 0 };

    public bool SelectedIsExternal => _selected is { } set && Session?.IsSetExternal(set) == true;

    public string Query
    {
        get => _query;
        set
        {
            _query = value ?? string.Empty;
            Refilter();
        }
    }

    public string? TableFilter
    {
        get => _table;
        set
        {
            _table = value;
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

    public IReadOnlyList<SetMemberRow> Members
    {
        get
        {
            if (Session is null || _selected is not { } set)
            {
                return [];
            }

            return [.. Session.SetMemberFieldsOf(set.Table).Select(field => new SetMemberRow(field, ItemValue(field)))];
        }
    }

    public IReadOnlyList<string> BonusFields => Session is null || _selected is not { } set ? [] : Session.SetBonusFieldsOf(set.Table);

    public IReadOnlyList<string> TextFields
    {
        get
        {
            if (Session is null || _selected is not { } set)
            {
                return [];
            }

            return [.. new[] { ItemEditorSession.NameField, ItemEditorSession.SetEffectField }.Where(field => Session.Column(set.Table, field) is { Writable: true })];
        }
    }

    public IReadOnlyList<string> BulkFields => Session is null ? [] : Session.BulkSetFields(Matches.Select(item => item.Ref));

    public static string TableLabel(string table) => string.Equals(table, ItemNames.SetTable, StringComparison.Ordinal) ? Loc.T(Str.SetEdTableBonus) : Loc.T(Str.SetEdTableFashion);

    public static string BonusLabel(string field) => field.EndsWith("Plus", StringComparison.Ordinal) ? field[..^4] : field;

    public RecipeItemInfo ItemInfo(int id)
    {
        if (id <= 0)
        {
            return new RecipeItemInfo(id, string.Empty, null, false);
        }

        if (Session?.FindAny(id) is { } item)
        {
            return new RecipeItemInfo(id, item.Name, item.IconFile.Length > 0 ? GmArt.Icon(item.IconFile, item.IconBundle) : null, true);
        }

        return new RecipeItemInfo(id, "#" + id.ToString(CultureInfo.InvariantCulture), null, false);
    }

    public string MembersText(SetListItem item) => string.Join(", ", item.Members.Take(4).Select(id => ItemInfo(id).Name)) + (item.Members.Count > 4 ? " ..." : string.Empty);

    public static string BonusText(SetListItem item) => string.Join("  ", item.Bonuses.Take(4).Select(bonus => BonusLabel(bonus.Field) + " " + bonus.Value)) + (item.Bonuses.Count > 4 ? " ..." : string.Empty);

    public IReadOnlyList<ItemUsage> UsageOf(int itemId)
    {
        if (Session is null || itemId <= 0)
        {
            return [];
        }

        return [.. Session.SetsOf(itemId).Select(set => new ItemUsage(ItemUsageKind.Set, set.Name.Length > 0 ? set.Name : set.Id.ToString(CultureInfo.InvariantCulture), TableLabel(set.Table) + " " + set.Id.ToString(CultureInfo.InvariantCulture)) { Section = GameDataModel.SetsKey, SectionTable = set.Table, SectionId = set.Id })];
    }

    public void Refresh()
    {
        if (_selected is { } set && Session?.FindSet(set) is null)
        {
            _selected = null;
        }

        Search();
        SearchPick();
        RefreshDiff();
        Raise();
    }

    public void Select(SetRef set)
    {
        _selected = Session?.FindSet(set) is null ? null : set;
        IssueText = string.Empty;
        BulkText = string.Empty;
        Picking = false;
        PickField = string.Empty;
        RefreshDiff();
        Raise();
    }

    public string Value(string field) => _selected is { } set && Session is not null ? Session.Value(set.Table, set.Id, field) : string.Empty;

    public string Original(string field) => _selected is { } set && Session is not null ? Session.Original(set.Table, set.Id, field) : string.Empty;

    public bool IsChanged(string field) => _selected is { } set && Session?.IsChanged(set.Table, set.Id, field) == true;

    public int ItemValue(string field) => int.TryParse(Value(field).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var id) ? id : 0;

    public bool Edit(string field, string text)
    {
        if (_selected is not { } set || Session is null)
        {
            return false;
        }

        var result = Session.SetSetField(set, field, text);
        IssueText = string.Join('\n', result.Issues.Select(RowSessionModel.Describe));
        return Finish(result.Stored);
    }

    public void BeginPick(string field)
    {
        if (_selected is null)
        {
            return;
        }

        Picking = true;
        PickField = field;
        SearchPick();
        Raise();
    }

    public void CancelPick()
    {
        Picking = false;
        PickField = string.Empty;
        Raise();
    }

    public bool Choose(int itemId)
    {
        if (!Picking || _selected is not { } set || Session is null)
        {
            return false;
        }

        SetMemberResult result;
        if (PickField.Length == 0)
        {
            result = Session.AddMember(set, itemId);
        }
        else
        {
            var single = Session.SetSetField(set, PickField, itemId.ToString(CultureInfo.InvariantCulture));
            result = new SetMemberResult(single.Stored, single.Issues);
        }

        IssueText = string.Join('\n', result.Issues.Select(RowSessionModel.Describe));
        var stored = Finish(result.Stored);
        if (stored)
        {
            Picking = false;
            PickField = string.Empty;
            Raise();
        }

        return stored;
    }

    public bool Remove(string field)
    {
        if (_selected is not { } set || Session is null)
        {
            return false;
        }

        var item = ItemValue(field);
        if (item <= 0)
        {
            return false;
        }

        var result = Session.RemoveMember(set, item);
        IssueText = string.Join('\n', result.Issues.Select(RowSessionModel.Describe));
        return Finish(result.Stored);
    }

    public bool CloneSelected()
    {
        if (_selected is not { } set || Session is null)
        {
            return false;
        }

        var result = Session.CloneSet(set);
        if (!result.Done)
        {
            IssueText = result.Problem is { } problem ? RowSessionModel.Describe(new CellIssue(problem, true, string.Empty)) : string.Empty;
            Raise();
            return false;
        }

        IssueText = string.Empty;
        Finish(true);
        Select(result.Ref);
        return true;
    }

    public bool DeleteSelectedClone()
    {
        if (_selected is not { } set || Session is null || !Session.DeleteSetClone(set))
        {
            return false;
        }

        _selected = null;
        return Finish(true);
    }

    public BulkResult? Bulk(string field, BulkMode mode, string amount)
    {
        if (Session is null || field.Length == 0)
        {
            return null;
        }

        var result = Session.BulkSets(Matches.Where(item => !item.IsExternal).Select(item => item.Ref), field, mode, amount ?? string.Empty);
        IssueText = string.Join('\n', result.Issues.Select(RowSessionModel.Describe).Distinct());
        BulkText = Loc.F(Str.SetEdBulkDone, result.Changed, result.Skipped);
        Finish(true);
        return result;
    }

    public void RevertCell(string field)
    {
        if (_selected is { } set && Session?.RevertCell(set.Table, set.Id, field) == true)
        {
            Finish(true);
        }
    }

    public void RevertSet()
    {
        if (_selected is { } set && Session is not null && Session.RevertSet(set) > 0)
        {
            Finish(true);
        }
    }

    public void Undo()
    {
        if (Session?.Undo() == true)
        {
            Finish(true);
        }
    }

    public void Redo()
    {
        if (Session?.Redo() == true)
        {
            Finish(true);
        }
    }

    public void RevertAll()
    {
        if (Session?.RevertAll() > 0)
        {
            Finish(true);
        }
    }

    public void OpenItem(int itemId) => OpenItemRequested?.Invoke(itemId);

    public Task SaveAsync() => _flow.SaveAsync();

    private bool Finish(bool stored)
    {
        if (stored)
        {
            _flow.ClearMessages();
            Search();
            RefreshDiff();
            _flow.RefreshState();
            ItemsChanged?.Invoke();
        }

        Raise();
        return stored;
    }

    public event Action? ItemsChanged;

    private void Refilter()
    {
        Search();
        Raise();
    }

    private void Search()
    {
        Matches = Session is null ? [] : Session.SearchSets(new SetFilter { Query = _query, Table = _table, ItemId = _itemFilter, ChangedOnly = _changedOnly });
        Shown = Truncated ? Matches.Take(ShownLimit).ToList() : Matches;
    }

    private void SearchPick()
    {
        PickResults = Picking && Session is { } items ? [.. items.Search(new ItemFilter { Query = _pickQuery }).Take(PickLimit)] : [];
    }

    private void RefreshDiff()
    {
        DiffLines = Session is null ? [] : [.. Session.Diff().Where(entry => ItemEditorSession.SetTables.Contains(entry.Table, StringComparer.Ordinal) || entry.Field == EquipmentFields.SetField).Select(entry => Loc.F(Str.ItemEdDiffLine, entry.Table, entry.Id, entry.Field, entry.Original, entry.Changed))];
    }

    private void Raise() => Changed?.Invoke();
}
