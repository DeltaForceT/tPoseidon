using System.Globalization;
using tPoseidon.Core.Content;
using tPoseidon.Core.LibConfig;
using tPoseidon.Hosting;

namespace tPoseidon.Panel;

public sealed record BoxFieldRow(string Table, int RowId, string Name, CellColumn Column);

public sealed record BoxPick(string Table, int RowId, string Field, bool Adding);

public sealed record BoxLinkRow(string Field, int PresentId, BoxListItem? Target);

public enum BoxesView
{
    Boxes,
    LevelGifts,
}

public sealed class BoxesModel
{
    public const int ShownLimit = 400;

    public const int PickLimit = 60;

    private readonly IGameDataBackend _backend;
    private readonly PackFlow _flow;
    private readonly ItemsModel _itemsModel;
    private readonly CatalogFollower _follower = new();
    private BoxEditorSession? _session;
    private bool _loaded;
    private string _loadedClient = string.Empty;
    private string _query = string.Empty;
    private BoxKind? _kind;
    private int? _itemFilter;
    private bool _changedOnly;
    private int? _selected;
    private string _pickQuery = string.Empty;

    public BoxesModel(IGameDataBackend backend, PackFlow flow, ItemsModel items)
    {
        _backend = backend ?? throw new ArgumentNullException(nameof(backend));
        _flow = flow ?? throw new ArgumentNullException(nameof(flow));
        _itemsModel = items ?? throw new ArgumentNullException(nameof(items));
        _flow.Changed += Raise;
        _flow.Restored += OnRestored;
        _flow.Written += () => _follower.Accept(_backend.CatalogStamp);
        Gifts = new LevelGiftsModel(this, items);
        Gifts.OpenItemRequested += id => OpenItemRequested?.Invoke(id);
    }

    public event Action? Changed;

    public event Action<int>? OpenItemRequested;

    public PackFlow Flow => _flow;

    public LevelGiftsModel Gifts { get; }

    public BoxesView View { get; private set; }

    public bool IsLoaded => _loaded;

    private LoadTracker? _load;

    public LoadTracker Load => _load ??= new LoadTracker(() => Loc.T(Str.BoxEdLoading), () => LoadAsync(_backend.ClientFolder, false));

    public BoxEditorSession? Session => _session;

    public string NoteText { get; private set; } = string.Empty;

    public string IssueText { get; private set; } = string.Empty;

    public string BulkText { get; private set; } = string.Empty;

    public IReadOnlyList<BoxListItem> Matches { get; private set; } = [];

    public IReadOnlyList<BoxListItem> Shown { get; private set; } = [];

    public bool Truncated => Matches.Count > ShownLimit;

    public int Total => _session?.Count ?? 0;

    public IReadOnlyList<string> DiffLines { get; private set; } = [];

    public IGameDataBackend Backend => _backend;

    public tPoseidon.Core.ClientArt.ClientArtLibrary? Art => _backend.Art;

    public int? Selected => _selected;

    public BoxListItem? SelectedItem => _selected is { } id ? _session?.Find(id) : null;

    public BoxPick? PickTarget { get; private set; }

    public IReadOnlyList<ItemListItem> PickResults { get; private set; } = [];

    public bool CanSave => !_flow.Busy && _session is not null;

    public bool CanUndo => !_flow.Busy && _session is { CanUndo: true };

    public bool CanRedo => !_flow.Busy && _session is { CanRedo: true };

    public bool CanRevertAll => !_flow.Busy && _session is { ChangeCount: > 0 };

    public bool CanClone => !_flow.Busy && _selected is { } id && _session?.Exists(id) == true && _session.IsExternal(id) == false;

    public bool CanDeleteClone => !_flow.Busy && _selected is { } id && _session?.IsClone(id) == true;

    public bool CanRevertBox => !_flow.Busy && _selected is { } id && _session?.HasChanges(id) == true;

    public bool SelectedIsExternal => _selected is { } id && _session?.IsExternal(id) == true;

    public bool HasPresentRow => _selected is { } id && _session?.HasRow(BoxNames.PresentTable, id) == true;

    public bool CanEditEntries => !_flow.Busy && HasPresentRow && !SelectedIsExternal;

    public bool CanAddEntry => CanEditEntries && Entries.Count < BoxNames.Slots;

    public string Query
    {
        get => _query;
        set
        {
            _query = value ?? string.Empty;
            Refilter();
        }
    }

    public BoxKind? KindFilter
    {
        get => _kind;
        set
        {
            _kind = value;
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

    public IReadOnlyList<BoxEntry> Entries => _selected is { } id && _session is not null ? _session.Entries(id) : [];

    public long TotalWeight => _selected is { } id && _session is not null ? _session.TotalWeight(id) : 0;

    public IReadOnlyList<BoxLinkRow> Links => _selected is { } id && _session is not null ? [.. _session.LinksOf(id).Select(link => new BoxLinkRow(link.Field, link.PresentId, _session.Find(link.PresentId)))] : [];

    public IReadOnlyList<BoxFieldRow> TermRows
    {
        get
        {
            if (_selected is not { } id || _session is null)
            {
                return [];
            }

            var rows = new List<BoxFieldRow>();
            AddRows(rows, BoxNames.PresentTable, id, [BoxNames.TypeField, BoxNames.DrawsField]);
            AddRows(rows, BoxNames.BonusTable, id, BoxNames.BonusFields);
            AddRows(rows, BoxNames.KeyboxTable, id, BoxNames.KeyboxFields);
            foreach (var key in _session.KeyItemsOf(id))
            {
                AddRows(rows, BoxNames.KeyRateTable, key, [BoxNames.RaiseField]);
            }

            return rows;
        }
    }

    public static IReadOnlyList<string> BulkFields => [BoxNames.AllWeights, BoxNames.AllCounts, BoxNames.DrawsField];

    public static string KindLabel(BoxKind kind) => kind switch
    {
        BoxKind.Gift => Loc.T(Str.BoxEdKindGift),
        BoxKind.Random => Loc.T(Str.BoxEdKindRandom),
        BoxKind.Key => Loc.T(Str.BoxEdKindKey),
        _ => Loc.T(Str.BoxEdKindPart),
    };

    public static string TypeLabel(int type) => type switch
    {
        BoxNames.WeightedType => Loc.T(Str.BoxEdTypeWeighted),
        BoxNames.DistinctType => Loc.T(Str.BoxEdTypeDistinct),
        BoxNames.InOrderType => Loc.T(Str.BoxEdTypeInOrder),
        _ => Loc.F(Str.BoxEdTypeOther, type),
    };

    public static string FieldLabel(string field) => field switch
    {
        BoxNames.AllWeights => Loc.T(Str.BoxEdBulkWeights),
        BoxNames.AllCounts => Loc.T(Str.BoxEdBulkCounts),
        BoxNames.DrawsField => Loc.T(Str.BoxEdBulkDraws),
        BoxNames.TypeField => Loc.T(Str.BoxEdFieldType),
        BoxNames.SelectField => Loc.T(Str.BoxEdFieldSelect),
        BoxNames.PickField => Loc.T(Str.BoxEdFieldPick),
        BoxNames.UnpickField => Loc.T(Str.BoxEdFieldUnpick),
        BoxNames.KeysField => Loc.T(Str.BoxEdFieldKeys),
        BoxNames.OnlyKeyField => Loc.T(Str.BoxEdFieldOnlyKey),
        BoxNames.NormalField => Loc.T(Str.BoxEdFieldNormal),
        BoxNames.RareAField => Loc.T(Str.BoxEdFieldRareA),
        BoxNames.RareBField => Loc.T(Str.BoxEdFieldRareB),
        BoxNames.RareBRateField => Loc.T(Str.BoxEdFieldRareBRate),
        BoxNames.RaiseField => Loc.T(Str.BoxEdFieldRaise),
        _ => field,
    };

    public static string ModeLabel(BoxBulkMode mode) => mode switch
    {
        BoxBulkMode.Percent => Loc.T(Str.MonsterEdBulkPercent),
        BoxBulkMode.Add => Loc.T(Str.MonsterEdBulkAdd),
        _ => Loc.T(Str.MonsterEdBulkSet),
    };

    public static string Describe(CellIssue issue) => issue.Code switch
    {
        CellIssueCode.ReadOnlyRow => Loc.T(Str.BoxEdFromPack),
        CellIssueCode.UnknownItem => Loc.F(Str.BoxEdUnknownItem, issue.Detail),
        _ => ItemsModel.Describe(issue),
    };

    public RecipeItemInfo ItemInfo(int id)
    {
        if (id <= 0)
        {
            return new RecipeItemInfo(id, string.Empty, null, false);
        }

        if (_itemsModel.Session?.FindAny(id) is { } item)
        {
            return new RecipeItemInfo(id, item.Name, item.IconFile.Length > 0 ? GmArt.Icon(item.IconFile, item.IconBundle) : null, true);
        }

        return new RecipeItemInfo(id, "#" + id.ToString(CultureInfo.InvariantCulture), null, false);
    }

    public static string Label(BoxListItem item) => item.Name.Length > 0 ? item.Name : "#" + item.Id.ToString(CultureInfo.InvariantCulture);

    public string LabelOf(int id) => ItemInfo(id) is { Known: true } info ? info.Name : "#" + id.ToString(CultureInfo.InvariantCulture);

    public string ChanceText(BoxEntry entry)
    {
        if (_selected is not { } id || _session is null)
        {
            return string.Empty;
        }

        var entries = _session.Entries(id);
        var type = _session.DrawType(id);
        var draws = _session.Draws(id);
        if (type == BoxNames.InOrderType)
        {
            return entries.ToList().FindIndex(other => other.Slot == entry.Slot) < draws ? Loc.T(Str.BoxEdChanceAlways) : Loc.T(Str.BoxEdChanceNever);
        }

        var share = _session.Percent(id, entry.Slot);
        var text = Loc.F(Str.BoxEdChanceShare, share.ToString("0.##", CultureInfo.CurrentCulture));
        if (draws > 1 && type == BoxNames.WeightedType)
        {
            var once = (1 - Math.Pow(1 - share / 100d, draws)) * 100;
            text += " " + Loc.F(Str.BoxEdChanceOnce, once.ToString("0.#", CultureInfo.CurrentCulture));
        }

        return text;
    }

    public static string RowSummary(BoxListItem item) => item.Kind == BoxKind.Key
        ? Loc.F(Str.BoxEdRowKey, item.Rewards)
        : Loc.F(Str.BoxEdRowRewards, item.Rewards, item.TotalWeight);

    public string Value(BoxFieldRow row) => _session?.Value(row.Table, row.RowId, row.Name) ?? string.Empty;

    public string Original(BoxFieldRow row) => _session?.Original(row.Table, row.RowId, row.Name) ?? string.Empty;

    public bool IsChanged(BoxFieldRow row) => _session?.IsChanged(row.Table, row.RowId, row.Name) == true;

    public string Value(string table, int rowId, string field) => _session?.Value(table, rowId, field) ?? string.Empty;

    public bool IsChanged(string table, int rowId, string field) => _session?.IsChanged(table, rowId, field) == true;

    public int ItemValue(string table, int rowId, string field) => int.TryParse(Value(table, rowId, field).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var id) ? id : 0;

    public IReadOnlyList<ItemUsage>? UsageOf(int itemId)
    {
        if (_session is null)
        {
            return null;
        }

        var lines = new List<ItemUsage>();
        if (itemId > 0 && _session.IsBox(itemId))
        {
            lines.Add(new ItemUsage(ItemUsageKind.Box, Loc.F(Str.BoxEdUsageIsBox, _session.RewardCount(itemId)), string.Empty) { BoxId = itemId });
        }

        foreach (var use in _session.Using(itemId).Take(ItemUsageIndex.PerKind * 2))
        {
            var detail = use.Role switch
            {
                BoxUseRole.Reward => Loc.F(Str.BoxEdUsageReward, use.Percent.ToString("0.##", CultureInfo.CurrentCulture), use.Count),
                BoxUseRole.Selector => Loc.T(Str.BoxEdUsageSelector),
                BoxUseRole.Key => Loc.T(Str.BoxEdUsageKey),
                _ => string.Empty,
            };
            lines.Add(new ItemUsage(ItemUsageKind.Box, Loc.F(Str.BoxEdUsageInside, Label(use.Box), use.Box.Id), detail) { BoxId = use.Box.Id });
        }

        if (Gifts.UsageOf(itemId) is { } gifts)
        {
            lines.AddRange(gifts);
        }

        return lines;
    }

    public async Task ShownAsync()
    {
        var folder = _backend.ClientFolder;
        if (!_loaded || !string.Equals(folder, _loadedClient, StringComparison.OrdinalIgnoreCase))
        {
            await LoadAsync(folder, false).ConfigureAwait(true);
        }
        else if (_session is not null && !_follower.IsCurrent(_backend.CatalogStamp))
        {
            var kept = _selected;
            await LoadAsync(folder, true).ConfigureAwait(true);
            if (kept is { } id && _session?.Find(id) is not null)
            {
                Select(id);
            }
        }
        else
        {
            SearchPick();
            Search();
            _flow.RefreshState();
            Raise();
        }
    }

    public void ShowView(BoxesView view)
    {
        View = view;
        Raise();
    }

    internal void Edited() => AfterEdit();

    public void Select(int id)
    {
        _selected = _session?.Find(id) is null ? null : id;
        IssueText = string.Empty;
        BulkText = string.Empty;
        PickTarget = null;
        RefreshDiff();
        Raise();
    }

    public bool Edit(string table, int rowId, string field, string text)
    {
        if (_session is null)
        {
            return false;
        }

        var result = _session.Set(table, rowId, field, text);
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

    public bool Edit(BoxFieldRow row, string text) => Edit(row.Table, row.RowId, row.Name, text);

    public void BeginPick(string field)
    {
        if (_selected is not { } id)
        {
            return;
        }

        PickTarget = new BoxPick(BoxNames.PresentTable, id, field, false);
        SearchPick();
        Raise();
    }

    public void BeginPick(BoxFieldRow row)
    {
        PickTarget = new BoxPick(row.Table, row.RowId, row.Name, false);
        SearchPick();
        Raise();
    }

    public void BeginAdd()
    {
        if (_selected is not { } id)
        {
            return;
        }

        PickTarget = new BoxPick(BoxNames.PresentTable, id, string.Empty, true);
        SearchPick();
        Raise();
    }

    public void CancelPick()
    {
        PickTarget = null;
        Raise();
    }

    public bool Choose(int itemId)
    {
        if (PickTarget is not { } target || _session is null)
        {
            return false;
        }

        bool stored;
        if (target.Adding)
        {
            var entries = _session.Entries(target.RowId);
            var weight = entries.Count == 0 ? 1 : Math.Max(1, (int)Math.Round(entries.Average(entry => (double)entry.Weight)));
            var result = _session.AddEntry(target.RowId, itemId, weight, 1);
            stored = result.Done;
            IssueText = result.Problem is { } problem ? Describe(new CellIssue(problem, true, string.Empty)) : string.Empty;
            if (stored)
            {
                AfterEdit();
            }
        }
        else
        {
            stored = Edit(target.Table, target.RowId, target.Field, itemId.ToString(CultureInfo.InvariantCulture));
        }

        if (stored)
        {
            PickTarget = null;
        }

        Raise();
        return stored;
    }

    public bool RemoveEntry(int slot)
    {
        if (_selected is not { } id || _session is null || !_session.RemoveEntry(id, slot))
        {
            return false;
        }

        AfterEdit();
        return true;
    }

    public bool CloneSelected()
    {
        if (_selected is not { } source || _session is null)
        {
            return false;
        }

        int? created = null;
        if (_itemsModel.Session?.FindById(source) is not null)
        {
            var made = _itemsModel.CloneById(source);
            if (made is null || !made.Done)
            {
                IssueText = made?.Problem is { } itemProblem ? Describe(new CellIssue(itemProblem, true, string.Empty)) : string.Empty;
                Raise();
                return false;
            }

            created = made.Id;
        }

        var result = _session.Clone(source, created);
        if (!result.Done)
        {
            if (created is { } rollback)
            {
                _itemsModel.DeleteCloneById(rollback);
            }

            IssueText = result.Problem is { } problem ? Describe(new CellIssue(problem, true, string.Empty)) : string.Empty;
            Raise();
            return false;
        }

        IssueText = string.Empty;
        AfterEdit();
        Select(result.Id);
        return true;
    }

    public bool DeleteSelectedClone()
    {
        if (_selected is not { } id || _session is null || !_session.DeleteClone(id))
        {
            return false;
        }

        if (_itemsModel.Session?.FindById(id) is { } item && _itemsModel.Session.IsClone(item.Table, item.Id))
        {
            _itemsModel.DeleteCloneById(id);
        }

        _selected = null;
        AfterEdit();
        return true;
    }

    public BoxBulkResult? Bulk(string field, BoxBulkMode mode, string amount)
    {
        if (_session is null || field.Length == 0)
        {
            return null;
        }

        var result = _session.Bulk(Matches.Where(item => !item.IsExternal).Select(item => item.Id), field, mode, amount ?? string.Empty);
        IssueText = string.Join('\n', result.Issues.Select(Describe).Distinct());
        BulkText = Loc.F(Str.BoxEdBulkDone, result.Changed, result.Skipped);
        AfterEdit();
        return result;
    }

    public void Undo()
    {
        if (_session?.Undo() == true)
        {
            AfterEdit();
        }
    }

    public void Redo()
    {
        if (_session?.Redo() == true)
        {
            AfterEdit();
        }
    }

    public void RevertCell(string table, int rowId, string field)
    {
        if (_session?.RevertCell(table, rowId, field) == true)
        {
            AfterEdit();
        }
    }

    public void RevertBox()
    {
        if (_selected is { } id && _session is not null && _session.RevertBox(id) > 0)
        {
            AfterEdit();
        }
    }

    public void RevertAll()
    {
        if (_session?.RevertAll() > 0)
        {
            AfterEdit();
        }
    }

    public void OpenItem(int itemId) => OpenItemRequested?.Invoke(itemId);

    public Task SaveAsync() => _flow.SaveAsync();

    public async Task RestoreBackupAsync(string id)
    {
        if (_session is null)
        {
            return;
        }

        await _flow.RestoreAsync(id).ConfigureAwait(true);
    }

    private void AddRows(List<BoxFieldRow> rows, string table, int id, IEnumerable<string> fields)
    {
        if (_session is null || !_session.HasRow(table, id))
        {
            return;
        }

        foreach (var field in fields)
        {
            if (_session.Column(table, field) is { Writable: true } column)
            {
                rows.Add(new BoxFieldRow(table, id, field, column));
            }
        }
    }

    private void OnRestored(OverridePack pack)
    {
        if (_session is null)
        {
            return;
        }

        _session.ReplacePack(pack);
        if (_selected is { } id && _session.Find(id) is null)
        {
            _selected = null;
        }

        AfterEdit();
    }

    private void AfterEdit()
    {
        _flow.ClearMessages();
        Search();
        RefreshDiff();
        _flow.RefreshState();
        Raise();
    }

    private void Refilter()
    {
        Search();
        Raise();
    }

    private void Search()
    {
        Matches = _session is null ? [] : _session.Search(new BoxFilter { Query = _query, Kind = _kind, ItemId = _itemFilter, ChangedOnly = _changedOnly });
        Shown = Truncated ? Matches.Take(ShownLimit).ToList() : Matches;
    }

    private void SearchPick()
    {
        PickResults = _itemsModel.Session is { } items && PickTarget is not null ? [.. items.Search(new ItemFilter { Query = _pickQuery }).Take(PickLimit)] : [];
    }

    private void RefreshDiff()
    {
        DiffLines = _session is null ? [] : [.. _session.Diff().Select(entry => Loc.F(Str.ItemEdDiffLine, entry.Table, entry.Id, entry.Field, entry.Original, entry.Changed))];
    }

    private async Task LoadAsync(string folder, bool keepDraft)
    {
        NoteText = string.Empty;
        _flow.Fail(string.Empty);
        _flow.StartBusy(Loc.T(Str.BoxEdLoading));
        Load.Begin();
        BoxEditorSession? session = null;
        var failed = false;
        try
        {
            var pack = keepDraft && _session is not null ? _session.Pack : _backend.LoadPack();
            if (!keepDraft)
            {
                _flow.LoadMeta(pack);
            }

            session = await _backend.LoadBoxesAsync(pack).ConfigureAwait(true);
            if (session is null)
            {
                NoteText = Loc.T(Str.SkillEdNoData);
            }
        }
        catch (Exception ex) when (PackFlow.IsLoadFailure(ex))
        {
            NoteText = PackFlow.LoadFailureText(ex);
            failed = true;
        }
        finally
        {
            _flow.EndBusy();
        }

        if (session is not null)
        {
            session.ItemName = id => ItemInfo(id) is { Known: true } info ? info.Name : string.Empty;
            session.ItemExists = id => _itemsModel.Session is not { } items || items.FindAny(id) is not null;
        }

        _session = session;
        _loaded = !failed;
        _loadedClient = folder;
        Load.Finish(session is not null, NoteText);
        _follower.Accept(_backend.CatalogStamp);
        _selected = null;
        PickTarget = null;
        Search();
        RefreshDiff();
        _flow.RefreshState();
        Raise();
    }

    private void Raise() => Changed?.Invoke();
}
