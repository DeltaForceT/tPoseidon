using System.Globalization;
using tPoseidon.Core.Content;
using tPoseidon.Core.LibConfig;
using tPoseidon.Hosting;

namespace tPoseidon.Panel;

public sealed record RecipeFieldRow(string Table, string Name, CellColumn Column);

public sealed record RecipeSlotRow(string ItemField, string? CountField, int Position, bool IsResult, bool IsKey = false);

public sealed record RecipeItemInfo(int Id, string Name, GmArt? Icon, bool Known);

public sealed class RecipesModel
{
    public const int ShownLimit = 400;

    public const int PickLimit = 60;

    private readonly IGameDataBackend _backend;
    private readonly PackFlow _flow;
    private readonly Func<ItemEditorSession?> _items;
    private readonly CatalogFollower _follower = new();
    private RecipeEditorSession? _session;
    private bool _loaded;
    private string _loadedClient = string.Empty;
    private string _query = string.Empty;
    private string? _family;
    private int? _minLevel;
    private int? _maxLevel;
    private int? _itemFilter;
    private bool _changedOnly;
    private RecipeRef? _selected;
    private string _pickQuery = string.Empty;

    public RecipesModel(IGameDataBackend backend, PackFlow flow, Func<ItemEditorSession?>? items = null)
    {
        _backend = backend ?? throw new ArgumentNullException(nameof(backend));
        _flow = flow ?? throw new ArgumentNullException(nameof(flow));
        _items = items ?? (() => null);
        _flow.Changed += Raise;
        _flow.Restored += OnRestored;
        _flow.Written += () => _follower.Accept(_backend.CatalogStamp);
    }

    public event Action? Changed;

    public event Action<int>? OpenItemRequested;

    public PackFlow Flow => _flow;

    public bool IsLoaded => _loaded;

    private LoadTracker? _load;

    public LoadTracker Load => _load ??= new LoadTracker(() => Loc.T(Str.RecipeEdLoading), () => LoadAsync(_backend.ClientFolder, false));

    public RecipeEditorSession? Session => _session;

    public string NoteText { get; private set; } = string.Empty;

    public string IssueText { get; private set; } = string.Empty;

    public string BulkText { get; private set; } = string.Empty;

    public IReadOnlyList<RecipeListItem> Matches { get; private set; } = [];

    public IReadOnlyList<RecipeListItem> Shown { get; private set; } = [];

    public bool Truncated => Matches.Count > ShownLimit;

    public int Total => _session?.Count ?? 0;

    public IReadOnlyList<string> DiffLines { get; private set; } = [];

    public tPoseidon.Core.ClientArt.ClientArtLibrary? Art => _backend.Art;

    public RecipeRef? Selected => _selected;

    public RecipeListItem? SelectedItem => _selected is { } recipe ? _session?.Find(recipe) : null;

    public RecipeKind? SelectedKind => _selected is { } recipe ? RecipeNames.KindOf(recipe.Table) : null;

    public IReadOnlyList<string> Families => _session?.Families ?? [];

    public RecipeRef? PickTarget { get; private set; }

    public string PickField { get; private set; } = string.Empty;

    public IReadOnlyList<ItemListItem> PickResults { get; private set; } = [];

    public bool CanSave => !_flow.Busy && _session is not null;

    public bool CanUndo => !_flow.Busy && _session is { CanUndo: true };

    public bool CanRedo => !_flow.Busy && _session is { CanRedo: true };

    public bool CanRevertAll => !_flow.Busy && _session is { ChangeCount: > 0 };

    public bool CanClone => !_flow.Busy && _selected is { } recipe && _session?.IsExternal(recipe) == false;

    public bool CanDeleteClone => !_flow.Busy && _selected is { } recipe && _session?.IsClone(recipe) == true;

    public IReadOnlyList<RecipeOffer> Offers => _selected is { } recipe && _session is not null ? _session.OffersOf(recipe) : [];

    public bool CanOffer => !_flow.Busy && _selected is { } recipe && RecipeEditorSession.CanOffer(recipe) && _session?.IsExternal(recipe) == false;

    public IReadOnlyList<string> OfferChoices
    {
        get
        {
            if (_session is null || _selected is not { } recipe || RecipeNames.KindOf(recipe.Table) is not { } kind || !RecipeEditorSession.CanOffer(recipe))
            {
                return [];
            }

            var taken = Offers.Select(offer => offer.Table).ToHashSet(StringComparer.Ordinal);
            return [.. _session.ListsFor(kind.Family).Select(list => list.Table).Where(table => !taken.Contains(table))];
        }
    }

    public bool CanRevertRecipe => !_flow.Busy && _selected is { } recipe && _session?.HasChanges(recipe) == true;

    public bool SelectedIsExternal => _selected is { } recipe && _session?.IsExternal(recipe) == true;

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

    public int? MinLevel
    {
        get => _minLevel;
        set
        {
            _minLevel = value;
            Refilter();
        }
    }

    public int? MaxLevel
    {
        get => _maxLevel;
        set
        {
            _maxLevel = value;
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

    public IReadOnlyList<RecipeSlotRow> Slots
    {
        get
        {
            if (SelectedKind is not { } kind)
            {
                return [];
            }

            var rows = new List<RecipeSlotRow>();
            rows.AddRange(kind.ResultFields.Select((field, index) => new RecipeSlotRow(field, null, index + 1, true)));
            rows.AddRange(kind.Ingredients.Select(slot => new RecipeSlotRow(slot.ItemField, slot.CountField, slot.Position, false, string.Equals(slot.ItemField, kind.KeyField, StringComparison.Ordinal))));
            return rows;
        }
    }

    public IReadOnlyList<RecipeFieldRow> TermRows
    {
        get
        {
            if (_session is null || SelectedKind is not { } kind)
            {
                return [];
            }

            var slotFields = kind.ItemFields.Concat(kind.CountFields).ToHashSet(StringComparer.Ordinal);
            return [.. _session.Columns(kind.Table).Where(column => !column.IsKey && !slotFields.Contains(column.Name) && !RecipeNames.TextFields.Contains(column.Name, StringComparer.Ordinal)).Select(column => new RecipeFieldRow(kind.Table, column.Name, column))];
        }
    }

    public IReadOnlyList<string> TextFields => _session is null || SelectedKind is not { } kind ? [] : [.. RecipeNames.TextFields.Where(field => _session.Column(kind.Table, field) is { Writable: true })];

    public IReadOnlyList<string> BulkFields
    {
        get
        {
            if (_session is null)
            {
                return [];
            }

            var fields = new List<string>();
            foreach (var table in Matches.Select(item => item.Table).Distinct(StringComparer.Ordinal))
            {
                if (RecipeNames.KindOf(table) is not { } kind)
                {
                    continue;
                }

                foreach (var column in _session.Columns(table).Where(column => column.Editable && !column.IsKey && !kind.ItemFields.Contains(column.Name, StringComparer.Ordinal) && !kind.CountFields.Contains(column.Name, StringComparer.Ordinal)))
                {
                    if (!fields.Contains(column.Name, StringComparer.Ordinal))
                    {
                        fields.Add(column.Name);
                    }
                }

                if (kind.CountFields.Count > 0 && !fields.Contains(RecipeNames.AllCounts, StringComparer.Ordinal))
                {
                    fields.Insert(0, RecipeNames.AllCounts);
                }
            }

            return fields;
        }
    }

    public static string FamilyLabel(string family) => family switch
    {
        RecipeNames.CompoundFamily => Loc.T(Str.RecipeEdFamilyCompound),
        RecipeNames.ExchangeFamily => Loc.T(Str.RecipeEdFamilyExchange),
        RecipeNames.RefineSupportFamily => Loc.T(Str.RecipeEdFamilyRefineSupport),
        RecipeNames.RepairFamily => Loc.T(Str.RecipeEdFamilyRepair),
        RecipeNames.ReformFamily => Loc.T(Str.RecipeEdFamilyReform),
        RecipeNames.MeltingFamily => Loc.T(Str.RecipeEdFamilyMelting),
        RecipeNames.MaturingFamily => Loc.T(Str.RecipeEdFamilyMaturing),
        RecipeNames.FusionFamily => Loc.T(Str.RecipeEdFamilyFusion),
        _ => Loc.T(Str.RecipeEdFamilyRefineMaterial),
    };

    public static string TableLabel(string table) => table switch
    {
        RecipeNames.PotionTable => Loc.T(Str.RecipeEdTablePotion),
        RecipeNames.RareTable => Loc.T(Str.RecipeEdTableRare),
        RecipeNames.ThrowTable => Loc.T(Str.RecipeEdTableThrow),
        RecipeNames.ExchangeTable => Loc.T(Str.RecipeEdTableExchange),
        RecipeNames.SupportTable => Loc.T(Str.RecipeEdTableSupport),
        RecipeNames.RepairTable => Loc.T(Str.RecipeEdTableRepair),
        RecipeNames.ReformMaterialTable => Loc.T(Str.RecipeEdTableReformMaterial),
        RecipeNames.ReformHelpTable => Loc.T(Str.RecipeEdTableReformHelp),
        RecipeNames.MeltingDropTable => Loc.T(Str.RecipeEdTableMelting),
        RecipeNames.MaturingTable => Loc.T(Str.RecipeEdTableMaturing),
        RecipeNames.MaturingHelpTable => Loc.T(Str.RecipeEdTableMaturingHelp),
        RecipeNames.FusionTable => Loc.T(Str.RecipeEdTableFusion),
        _ => Loc.F(Str.RecipeEdTableMaterial, table.StartsWith(RecipeNames.RefineMaterialPrefix, StringComparison.Ordinal) ? table[RecipeNames.RefineMaterialPrefix.Length..] : table),
    };

    public static string FieldLabel(string field) => string.Equals(field, RecipeNames.AllCounts, StringComparison.Ordinal) ? Loc.T(Str.RecipeEdBulkCounts) : field;

    public static string ModeLabel(RecipeBulkMode mode) => mode switch
    {
        RecipeBulkMode.Percent => Loc.T(Str.MonsterEdBulkPercent),
        RecipeBulkMode.Add => Loc.T(Str.MonsterEdBulkAdd),
        _ => Loc.T(Str.MonsterEdBulkSet),
    };

    public static string Describe(CellIssue issue) => issue.Code switch
    {
        CellIssueCode.ReadOnlyRow => Loc.T(Str.RecipeEdFromPack),
        CellIssueCode.UnknownItem => Loc.F(Str.RecipeEdUnknownItem, issue.Detail),
        _ => ItemsModel.Describe(issue),
    };

    public RecipeItemInfo ItemInfo(int id)
    {
        if (id <= 0)
        {
            return new RecipeItemInfo(id, string.Empty, null, false);
        }

        if (_items()?.FindAny(id) is { } item)
        {
            return new RecipeItemInfo(id, item.Name, item.IconFile.Length > 0 ? GmArt.Icon(item.IconFile, item.IconBundle) : null, true);
        }

        return new RecipeItemInfo(id, "#" + id.ToString(CultureInfo.InvariantCulture), null, false);
    }

    public string Label(RecipeListItem item)
    {
        if (item.Name.Length > 0)
        {
            return item.Name;
        }

        if (item.Results.Count > 0)
        {
            return ItemInfo(item.Results[0]).Name;
        }

        if (item.Family == RecipeNames.RefineMaterialFamily)
        {
            return Loc.F(Str.RecipeEdMaterialLabel, item.Id);
        }

        if (item.Family == RecipeNames.RefineSupportFamily)
        {
            return Loc.F(Str.RecipeEdSupportLabel, item.Level);
        }

        if (item.Family == RecipeNames.RepairFamily)
        {
            return Loc.F(Str.RecipeEdRepairLabel, item.Level);
        }

        if (item.Table == RecipeNames.ReformMaterialTable)
        {
            return Loc.F(Str.RecipeEdReformLabel, item.Level);
        }

        if (item.Family == RecipeNames.MeltingFamily)
        {
            return Loc.F(Str.RecipeEdMeltingLabel, item.Id);
        }

        if (item.Table == RecipeNames.FusionTable && item.Id == 0)
        {
            return Loc.T(Str.RecipeEdFusionBase);
        }

        return item.Ingredients.Count > 0 ? ItemInfo(item.Ingredients[0].ItemId).Name : TableLabel(item.Table);
    }

    public string IngredientsText(RecipeListItem item) => string.Join(" + ", item.Ingredients.Take(5).Select(slot => slot.Count > 1 ? $"{ItemInfo(slot.ItemId).Name} x{slot.Count}" : ItemInfo(slot.ItemId).Name)) + (item.Ingredients.Count > 5 ? " ..." : string.Empty);

    public string ResultsText(RecipeListItem item) => string.Join(", ", item.Results.Select(id => ItemInfo(id).Name));

    public IReadOnlyList<ItemUsage> UsageOf(int itemId)
    {
        if (_session is null || itemId <= 0)
        {
            return [];
        }

        var lines = new List<ItemUsage>();
        foreach (var use in _session.Using(itemId).Take(ItemUsageIndex.PerKind * 2))
        {
            var detail = use.Role == RecipeItemRole.Result ? Loc.T(Str.RecipeEdUsageMakes) : Loc.F(Str.RecipeEdUsageNeeds, use.Count);
            lines.Add(new ItemUsage(ItemUsageKind.Recipe, Label(use.Recipe) + " (" + TableLabel(use.Recipe.Table) + " " + use.Recipe.Id.ToString(CultureInfo.InvariantCulture) + ")", detail) { RecipeTable = use.Recipe.Table, RecipeId = use.Recipe.Id });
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
            if (kept is { } recipe && _session?.Find(recipe) is not null)
            {
                Select(recipe);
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

    public void Select(RecipeRef recipe)
    {
        _selected = _session?.Find(recipe) is null ? null : recipe;
        IssueText = string.Empty;
        BulkText = string.Empty;
        PickTarget = null;
        PickField = string.Empty;
        RefreshDiff();
        Raise();
    }

    public string Value(string field) => _selected is { } recipe && _session is not null ? _session.Value(recipe.Table, recipe.Id, field) : string.Empty;

    public string Original(string field) => _selected is { } recipe && _session is not null ? _session.Original(recipe.Table, recipe.Id, field) : string.Empty;

    public bool IsChanged(string field) => _selected is { } recipe && _session?.IsChanged(recipe.Table, recipe.Id, field) == true;

    public int ItemValue(string field) => int.TryParse(Value(field).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var id) ? id : 0;

    public bool Edit(string field, string text)
    {
        if (_selected is not { } recipe || _session is null)
        {
            return false;
        }

        var result = _session.Set(recipe.Table, recipe.Id, field, text);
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
        if (_selected is not { } recipe)
        {
            return;
        }

        PickTarget = recipe;
        PickField = field;
        SearchPick();
        Raise();
    }

    public void CancelPick()
    {
        PickTarget = null;
        PickField = string.Empty;
        Raise();
    }

    public bool Choose(int itemId)
    {
        if (PickTarget is not { } target || target != _selected || PickField.Length == 0)
        {
            return false;
        }

        var field = PickField;
        if (string.Equals(field, RecipeNames.CloneKey, StringComparison.Ordinal))
        {
            return CloneAs(itemId);
        }

        var stored = Edit(field, itemId.ToString(CultureInfo.InvariantCulture));
        if (stored)
        {
            PickTarget = null;
            PickField = string.Empty;
            Raise();
        }

        return stored;
    }

    public bool Clear(string itemField, string? countField)
    {
        if (_selected is null || _session is null)
        {
            return false;
        }

        var stored = Edit(itemField, "0");
        if (stored && countField is not null)
        {
            Edit(countField, "0");
        }

        return stored;
    }

    public bool Offer(string listTable)
    {
        if (_selected is not { } recipe || _session is null || !_session.Offer(recipe, listTable))
        {
            return false;
        }

        AfterEdit();
        return true;
    }

    public bool Withdraw(string listTable)
    {
        if (_selected is not { } recipe || _session is null || !_session.Withdraw(recipe, listTable))
        {
            return false;
        }

        AfterEdit();
        return true;
    }

    public bool CloneSelected()
    {
        if (_selected is not { } recipe || _session is null)
        {
            return false;
        }

        if (SelectedKind is { KeyIsItem: true })
        {
            PickTarget = recipe;
            PickField = RecipeNames.CloneKey;
            SearchPick();
            Raise();
            return true;
        }

        var result = _session.Clone(recipe);
        if (!result.Done)
        {
            IssueText = result.Problem is { } problem ? Describe(new CellIssue(problem, true, string.Empty)) : string.Empty;
            Raise();
            return false;
        }

        IssueText = string.Empty;
        AfterEdit();
        Select(result.Ref);
        return true;
    }

    private bool CloneAs(int itemId)
    {
        if (_selected is not { } recipe || _session is null)
        {
            return false;
        }

        var result = _session.Clone(recipe, itemId);
        if (!result.Done)
        {
            IssueText = result.Problem is { } problem ? Describe(new CellIssue(problem, true, itemId.ToString(CultureInfo.InvariantCulture))) : string.Empty;
            Raise();
            return false;
        }

        IssueText = string.Empty;
        PickTarget = null;
        PickField = string.Empty;
        AfterEdit();
        Select(result.Ref);
        return true;
    }

    public bool DeleteSelectedClone()
    {
        if (_selected is not { } recipe || _session is null || !_session.DeleteClone(recipe))
        {
            return false;
        }

        _selected = null;
        AfterEdit();
        return true;
    }

    public RecipeBulkResult? Bulk(string field, RecipeBulkMode mode, string amount)
    {
        if (_session is null || field.Length == 0)
        {
            return null;
        }

        var result = _session.Bulk(Matches.Where(item => !item.IsExternal).Select(item => item.Ref), field, mode, amount ?? string.Empty);
        IssueText = string.Join('\n', result.Issues.Select(Describe).Distinct());
        BulkText = Loc.F(Str.RecipeEdBulkDone, result.Changed, result.Skipped);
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

    public void RevertCell(string field)
    {
        if (_selected is { } recipe && _session?.RevertCell(recipe.Table, recipe.Id, field) == true)
        {
            AfterEdit();
        }
    }

    public void RevertRecipe()
    {
        if (_selected is { } recipe && _session is not null && _session.RevertRecipe(recipe) > 0)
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

    private void OnRestored(OverridePack pack)
    {
        if (_session is null)
        {
            return;
        }

        _session.ReplacePack(pack);
        if (_selected is { } recipe && _session.Find(recipe) is null)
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
        Matches = _session is null ? [] : _session.Search(new RecipeFilter { Query = _query, Family = _family, MinLevel = _minLevel, MaxLevel = _maxLevel, ItemId = _itemFilter, ChangedOnly = _changedOnly });
        Shown = Truncated ? Matches.Take(ShownLimit).ToList() : Matches;
    }

    private void SearchPick()
    {
        PickResults = _items() is { } items && PickTarget is not null ? [.. items.Search(new ItemFilter { Query = _pickQuery }).Take(PickLimit)] : [];
    }

    private void RefreshDiff()
    {
        DiffLines = _session is null ? [] : [.. _session.Diff().Select(entry => Loc.F(Str.ItemEdDiffLine, entry.Table, entry.Id, entry.Field, entry.Original, entry.Changed))];
    }

    private async Task LoadAsync(string folder, bool keepDraft)
    {
        NoteText = string.Empty;
        _flow.Fail(string.Empty);
        _flow.StartBusy(Loc.T(Str.RecipeEdLoading));
        Load.Begin();
        RecipeEditorSession? session = null;
        var failed = false;
        try
        {
            var pack = keepDraft && _session is not null ? _session.Pack : _backend.LoadPack();
            if (!keepDraft)
            {
                _flow.LoadMeta(pack);
            }

            session = await _backend.LoadRecipesAsync(pack).ConfigureAwait(true);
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
            session.ItemName = id => ItemInfo(id).Name;
            session.ItemExists = id => _items() is not { } items || items.FindAny(id) is not null;
        }

        _session = session;
        _loaded = !failed;
        _loadedClient = folder;
        Load.Finish(session is not null, NoteText);
        _follower.Accept(_backend.CatalogStamp);
        _selected = null;
        PickTarget = null;
        PickField = string.Empty;
        Search();
        RefreshDiff();
        _flow.RefreshState();
        Raise();
    }

    private void Raise() => Changed?.Invoke();
}
