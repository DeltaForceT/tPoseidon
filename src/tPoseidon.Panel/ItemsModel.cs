using System.Globalization;
using tPoseidon.Core.ClientArt.Import;
using tPoseidon.Core.Content;
using tPoseidon.Core.LibConfig;
using tPoseidon.Core.Translator;
using tPoseidon.Core.Translator.Preview;
using tPoseidon.Hosting;

namespace tPoseidon.Panel;

public sealed record ItemKey(string Table, int Id);

public enum ItemScope
{
    All,
    Equipment,
}

public sealed class ItemsModel
{
    public const int ShownLimit = 400;

    public const int JobCount = 32;

    public const string UseField = "Use";

    private readonly IGameDataBackend _backend;
    private readonly PackFlow _flow;
    private readonly CatalogFollower _follower = new();
    private ItemEditorSession? _session;
    private bool _loaded;
    private string _loadedClient = string.Empty;
    private string _query = string.Empty;
    private int? _type;
    private int? _job;
    private int? _minLevel;
    private int? _maxLevel;
    private bool _changedOnly;
    private ItemKey? _selected;
    private Task<ItemUsageIndex>? _usage;
    private IReadOnlyList<ItemUsage> _baseUsage = [];
    private int? _commentLimit;
    private ItemScope _scope;
    private IReadOnlyList<int> _types = [];
    private EquipmentPreviewModel? _preview;
    private EquipmentPreviewModel? _trial;
    private string _lookQuery = string.Empty;

    public ItemsModel(IGameDataBackend backend, PackFlow flow)
    {
        _backend = backend ?? throw new ArgumentNullException(nameof(backend));
        _flow = flow ?? throw new ArgumentNullException(nameof(flow));
        _flow.Changed += Raise;
        _flow.Restored += OnRestored;
        _flow.Written += () => _follower.Accept(_backend.CatalogStamp);
    }

    public event Action? Changed;

    public event Action<int>? OpenMonsterRequested;

    public event Action<string, int>? OpenRecipeRequested;

    public event Action<string, string, int>? OpenTargetRequested;
    public event Action<int>? OpenSkillRequested;

    private DescPreviewModel? _descPreview;

    public DescPreviewModel DescPreview => _descPreview ??= new DescPreviewModel(_backend);

    public Func<int, IReadOnlyList<ItemUsage>>? RecipeUsage { get; set; }

    public Func<int, IReadOnlyList<ItemUsage>>? SetUsage { get; set; }

    public Func<int, IReadOnlyList<ItemUsage>>? PetUsage { get; set; }

    public Func<int, IReadOnlyList<ItemUsage>?>? ShopUsage { get; set; }

    public Func<int, IReadOnlyList<ItemUsage>>? MyShopUsage { get; set; }

    public event Action<ShopSale>? OpenShopRequested;

    public event Action<int>? OpenMyShopRequested;
    public event Action<int>? OpenBoxRequested;

    public event Action<int>? OpenLevelGiftRequested;

    public Func<int, IReadOnlyList<ItemUsage>?>? BoxUsage { get; set; }

    public PackFlow Flow => _flow;

    public bool IsLoaded => _loaded;

    private LoadTracker? _load;

    public LoadTracker Load => _load ??= new LoadTracker(() => Loc.T(Str.ItemEdLoading), () => LoadAsync(_backend.ClientFolder, false));

    public ItemEditorSession? Session => _session;

    public string NoteText { get; private set; } = string.Empty;

    public string IssueText { get; private set; } = string.Empty;

    public IReadOnlyList<ItemListItem> Matches { get; private set; } = [];

    public IReadOnlyList<ItemListItem> Shown { get; private set; } = [];

    public bool Truncated => Matches.Count > ShownLimit;

    public int Total => _session?.Count ?? 0;

    public IReadOnlyList<string> DiffLines { get; private set; } = [];

    public IReadOnlyList<string> IconFiles { get; private set; } = [];

    public IReadOnlyList<ItemUsage> Usage { get; private set; } = [];

    public bool UsageReady { get; private set; }

    public tPoseidon.Core.ClientArt.ClientArtLibrary? Art => _backend.Art;

    public ItemKey? Selected => _selected;

    public ItemListItem? SelectedItem => _selected is { } key ? _session?.Find(key.Table, key.Id) : null;

    public IReadOnlyList<int> Types => _types;

    public ItemScope Scope
    {
        get => _scope;
        set
        {
            if (_scope == value)
            {
                return;
            }

            _scope = value;
            _type = null;
            Search();
            RefreshLook();
            Raise();
        }
    }

    public EquipmentPreviewModel Preview => _preview ??= new EquipmentPreviewModel(_backend, BodyPart);

    public EquipmentPreviewModel Trial => _trial ??= new EquipmentPreviewModel(_backend, BodyPart);

    private SelectionFacts Facts()
    {
        var stamp = _session?.Pack.Stamp ?? -1;
        if (_facts is null || _facts.Stamp != stamp || _facts.Key != _selected || !ReferenceEquals(_facts.Session, _session))
        {
            _facts = new SelectionFacts(stamp, _selected, _session);
        }

        return _facts;
    }

    public bool SelectedIsWearable => Facts().Wearable ??= _selected is { } key && _session?.IsWearable(key.Table, key.Id) == true;

    public IReadOnlyList<EquipGroup> Groups => Facts().Groups ??= _selected is { } key && _session is not null ? _session.EquipGroups(key.Table) : [];

    public EquipLook? Look
    {
        get
        {
            var facts = Facts();
            if (!facts.LookKnown)
            {
                facts.Look = SelectedIsWearable && _selected is { } key ? _session!.LookOf(key.Table, key.Id) : null;
                facts.LookKnown = true;
            }

            return facts.Look;
        }
    }

    public IReadOnlyList<EquipLookChoice> LookChoices { get; private set; } = [];

    public IReadOnlyList<EquipSetInfo> Sets => Facts().Sets ??= SelectedIsWearable && _selected is { } key && _session is not null ? _session.SetsOf(key.Id) : [];

    public IReadOnlyDictionary<string, string> Attributes => Facts().Attributes ??= _selected is { } key && _session is not null ? _session.Attributes(key.Id) : new Dictionary<string, string>();

    private sealed class SelectionFacts(long stamp, ItemKey? key, ItemEditorSession? session)
    {
        public long Stamp { get; } = stamp;

        public ItemKey? Key { get; } = key;

        public ItemEditorSession? Session { get; } = session;

        public bool? Wearable { get; set; }

        public IReadOnlyList<EquipGroup>? Groups { get; set; }

        public bool LookKnown { get; set; }

        public EquipLook? Look { get; set; }

        public IReadOnlyList<EquipSetInfo>? Sets { get; set; }

        public IReadOnlyDictionary<string, string>? Attributes { get; set; }
    }

    private SelectionFacts? _facts;

    public string LookQuery
    {
        get => _lookQuery;
        set
        {
            _lookQuery = value ?? string.Empty;
            RefreshChoices();
            Raise();
        }
    }

    public IReadOnlyList<CellColumn> Columns => _selected is { } key && _session is not null ? _session.Columns(key.Table) : [];

    public int? CommentLimit => _commentLimit;

    public bool CanSave => !_flow.Busy && _session is not null;

    public bool CanUndo => !_flow.Busy && _session is { CanUndo: true };

    public bool CanRedo => !_flow.Busy && _session is { CanRedo: true };

    public bool CanRevertAll => !_flow.Busy && _session is { ChangeCount: > 0 };

    public bool CanClone => !_flow.Busy && _selected is not null;

    public bool CanDeleteClone => !_flow.Busy && _selected is { } key && _session?.IsClone(key.Table, key.Id) == true;

    public bool CanRevertItem => !_flow.Busy && _selected is { } key && _session?.HasChanges(key.Table, key.Id) == true;

    public string Query
    {
        get => _query;
        set
        {
            _query = value ?? string.Empty;
            Refilter();
        }
    }

    public int? TypeFilter
    {
        get => _type;
        set
        {
            _type = value;
            Refilter();
        }
    }

    public int? JobFilter
    {
        get => _job;
        set
        {
            _job = value;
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

    public bool ChangedOnly
    {
        get => _changedOnly;
        set
        {
            _changedOnly = value;
            Refilter();
        }
    }

    public static string TypeLabel(int type) => Loc.F(Str.ItemEdTypeNumber, type);

    public static string JobLabel(int job) => Loc.F(Str.ItemEdJobNumber, job);

    public static string KindLabel(ItemUsageKind kind) => kind switch
    {
        ItemUsageKind.MonsterDrop => Loc.T(Str.ItemEdUsageDrop),
        ItemUsageKind.Shop => Loc.T(Str.ItemEdUsageShop),
        ItemUsageKind.QuestReward => Loc.T(Str.ItemEdUsageQuestReward),
        ItemUsageKind.QuestNeed => Loc.T(Str.ItemEdUsageQuestNeed),
        ItemUsageKind.Recipe => Loc.T(Str.ItemEdUsageRecipe),
        ItemUsageKind.Set => Loc.T(Str.ItemEdUsageSet),
        ItemUsageKind.Pet => Loc.T(Str.ItemEdUsagePet),
        ItemUsageKind.MyShop => Loc.T(Str.ShopsHubUsageMyShop),
        ItemUsageKind.SkillMaster => Loc.T(Str.SkillMasterUsageKind),
        _ => Loc.T(Str.ItemEdUsageBox),
    };

    public static string Describe(CellIssue issue) => issue.Code switch
    {
        CellIssueCode.NotANumber => Loc.F(Str.SkillEdIssueNotANumber, issue.Detail),
        CellIssueCode.NotAnInteger => Loc.F(Str.SkillEdIssueNotAnInteger, issue.Detail),
        CellIssueCode.OutOfRange => Loc.F(Str.SkillEdIssueOutOfRange, issue.Detail),
        CellIssueCode.Negative => Loc.F(Str.SkillEdIssueNegative, issue.Detail),
        CellIssueCode.NotFinite => Loc.F(Str.SkillEdIssueNotFinite, issue.Detail),
        CellIssueCode.NotEditable => Loc.T(Str.SkillEdIssueNotEditable),
        CellIssueCode.NoSuchCell => Loc.T(Str.SkillEdIssueNoSuchCell),
        CellIssueCode.BelowBaseline => Loc.F(Str.SkillEdIssueBelow, issue.Detail),
        CellIssueCode.AboveBaseline => Loc.F(Str.SkillEdIssueAbove, issue.Detail),
        CellIssueCode.NotText => Loc.T(Str.ItemEdIssueNotText),
        CellIssueCode.TooLong => Loc.F(Str.ItemEdIssueTooLong, issue.Detail),
        CellIssueCode.NotAFlag => Loc.F(Str.ItemEdIssueNotAFlag, issue.Detail),
        CellIssueCode.ReadOnlyRow => Loc.T(Str.ItemEdIssueFromPack),
        _ => Loc.F(Str.ItemEdIssueUnseen, issue.Detail),
    };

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
            if (kept is not null && _session?.Find(kept.Table, kept.Id) is not null)
            {
                Select(kept.Table, kept.Id);
            }
        }
        else
        {
            _flow.RefreshState();
            Raise();
        }
    }

    public void OpenMonster(int monsterId) => OpenMonsterRequested?.Invoke(monsterId);

    public void OpenRecipe(string table, int id) => OpenRecipeRequested?.Invoke(table, id);

    public void OpenTarget(string section, string table, int id) => OpenTargetRequested?.Invoke(section, table, id);

    public void OpenShop(ShopSale sale) => OpenShopRequested?.Invoke(sale);

    public void OpenMyShop(int goodsCode) => OpenMyShopRequested?.Invoke(goodsCode);
    public void OpenBox(int id) => OpenBoxRequested?.Invoke(id);

    public void OpenLevelGift(int id) => OpenLevelGiftRequested?.Invoke(id);

    public ItemCloneResult? CloneById(int id)
    {
        if (_session?.FindById(id) is not { } item)
        {
            return null;
        }

        var result = _session.Clone(item.Table, item.Id);
        if (result.Done)
        {
            AfterEdit();
        }

        return result;
    }

    public bool DeleteCloneById(int id)
    {
        if (_session?.FindById(id) is not { } item || !_session.DeleteClone(item.Table, item.Id))
        {
            return false;
        }

        if (_selected is { } key && key.Id == id)
        {
            _selected = null;
            Usage = [];
        }

        AfterEdit();
        return true;
    }

    public void ExternalEdit() => AfterEdit();

    public void OpenSkill(int skillId) => OpenSkillRequested?.Invoke(skillId);

    public void RefreshRecipeUsage()
    {
        if (_selected is { } key && UsageReady)
        {
            Usage = Combined(key.Id);
            Raise();
        }
    }

    public bool SelectById(int id)
    {
        if (_session?.FindById(id) is not { } item)
        {
            return false;
        }

        Select(item.Table, item.Id);
        return true;
    }

    public void Select(string table, int id)
    {
        _selected = _session?.Find(table, id) is null ? null : new ItemKey(table, id);
        IssueText = string.Empty;
        Usage = [];
        UsageReady = false;
        RefreshDiff();
        RefreshLook();
        Raise();
        if (_selected is not null)
        {
            _ = LoadUsageAsync(_selected);
        }
    }

    public string Value(string field) => _selected is { } key && _session is not null ? _session.Value(key.Table, key.Id, field) : string.Empty;

    private static readonly string[] PlusFields = ["APPlus", "ACPlus", "DXPlus", "MaxMPPlus", "MAPlus", "MDPlus", "MaxWTPlus", "DAPlus", "LKPlus", "MaxHPPlus", "DPPlus", "HVPlus"];

    public Func<PreviewAssets, WindowPreview>? DescriptionPreview(string? name = null, string? comment = null)
    {
        if (_selected is not { } key || _session is null)
        {
            return null;
        }

        var session = _session;
        var picture = session.PictureOf(key.Table, key.Id, ItemPictureSlot.Detail);
        int Number(string field) => int.TryParse(session.Value(key.Table, key.Id, field).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : 0;
        var input = new ItemInfoInput(
            (name ?? session.Value(key.Table, key.Id, ItemEditorSession.NameField)).Trim(),
            (comment ?? session.Value(key.Table, key.Id, ItemEditorSession.CommentField)).Trim(),
            session.Value(key.Table, key.Id, UseField).Trim(),
            Number("Weight"),
            Number("Value"),
            Number("MinLevel"),
            picture.File,
            picture.Bundle,
            session.Original(key.Table, key.Id, ItemEditorSession.NameField),
            session.Original(key.Table, key.Id, ItemEditorSession.CommentField),
            session.Original(key.Table, key.Id, UseField),
            0xFFFFFF,
            Number("Type"),
            Number("SubType"),
            Number("RefineIndex"),
            Number("RefineType"),
            Number("ReformCount"),
            Number("CompoundSlot"),
            Number("AP"),
            [.. PlusFields.Select(Number)]);
        return assets => ItemInfoWindow.Render(input, assets);
    }

    public Task ShowDescPreview(string? name = null, string? comment = null)
    {
        var key = _selected is { } selected && _session is not null ? (selected, _session.Pack.Stamp, name, comment, _backend.ClientFolder) : default((ItemKey, long, string?, string?, string)?);
        return DescPreview.Show(DescriptionPreview(name, comment), key);
    }

    public string Original(string field) => _selected is { } key && _session is not null ? _session.Original(key.Table, key.Id, field) : string.Empty;

    public bool IsChanged(string field) => _selected is { } key && _session?.IsChanged(key.Table, key.Id, field) == true;

    public string NameOf(ItemListItem item) => _session?.Name(item.Table, item.Id) ?? item.Name;

    public bool Edit(string field, string text)
    {
        if (_selected is not { } key || _session is null)
        {
            return false;
        }

        var result = _session.Set(key.Table, key.Id, field, text);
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

    public IReadOnlyList<string> CheckText(string field, string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var notes = new List<string>();
        if (_selected is not { } key || _session is null || field is not (ItemEditorSession.NameField or ItemEditorSession.CommentField))
        {
            return notes;
        }

        var original = _session.Original(key.Table, key.Id, field);
        if (_backend.Language is { IsKorean: false } language && original.Length > 0 && !string.Equals(text, original, StringComparison.Ordinal))
        {
            notes.AddRange(LineCheck.Check(original, text, language).Where(problem => problem.Kind != LineProblemKind.NotApplied).Select(problem => problem.Text()));
        }

        if (field == ItemEditorSession.CommentField && _commentLimit is { } limit && _backend.Measure(text) is { } width && width > limit)
        {
            notes.Add(Loc.F(Str.ItemEdTooWide, width, limit));
        }

        return notes;
    }

    public int? Measure(string text) => _backend.Measure(text ?? string.Empty);

    public bool SetIcon(string file, int bundle) => SetPicture(ItemPictureSlot.Icon, file, bundle);

    public bool SetPicture(ItemPictureSlot slot, string file, int bundle)
    {
        if (_selected is not { } key || _session is null)
        {
            return false;
        }

        var result = _session.SetPicture(key.Table, key.Id, slot, file, bundle);
        IssueText = string.Join('\n', result.Issues.Select(Describe));
        if (result.Stored)
        {
            IconFiles = ListIconFiles();
            AfterEdit();
        }
        else
        {
            Raise();
        }

        return result.Stored;
    }

    public ItemIcon? IconOf(ItemListItem item) => _session?.IconOf(item.Table, item.Id);

    public ItemIcon? PictureOf(ItemPictureSlot slot) => _selected is { } key ? _session?.PictureOf(key.Table, key.Id, slot) : null;

    public bool PictureChanged(ItemPictureSlot slot) => _selected is { } key && _session?.PictureChanged(key.Table, key.Id, slot) == true;

    public bool CanImport => _backend.Pictures is not null && _session is not null && _selected is not null && !_flow.Busy;

    public static PictureKind KindOf(ItemPictureSlot slot) => slot switch
    {
        ItemPictureSlot.Detail => PictureKind.ItemDetail,
        ItemPictureSlot.Shop => PictureKind.ItemShop,
        _ => PictureKind.ItemIcon,
    };

    public PictureImportModel? ImportModel(ItemPictureSlot slot)
    {
        if (_backend.Pictures is not { } pictures || _session is null)
        {
            return null;
        }

        var session = _session;
        return new PictureImportModel(pictures, KindOf(slot), () => [.. session.PictureRefs(slot).Select(item => new PictureRef(item.File, item.Bundle))]);
    }

    public void RefreshImported()
    {
        IconFiles = ListIconFiles();
        Raise();
    }

    public bool CloneSelected()
    {
        if (_selected is not { } key || _session is null)
        {
            return false;
        }

        var result = _session.Clone(key.Table, key.Id);
        if (!result.Done)
        {
            IssueText = result.Problem is { } problem ? Describe(new CellIssue(problem, true, string.Empty)) : string.Empty;
            Raise();
            return false;
        }

        IssueText = string.Empty;
        AfterEdit();
        Select(result.Table, result.Id);
        return true;
    }

    public bool DeleteSelectedClone()
    {
        if (_selected is not { } key || _session is null || !_session.DeleteClone(key.Table, key.Id))
        {
            return false;
        }

        _selected = null;
        Usage = [];
        AfterEdit();
        return true;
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
        if (_selected is { } key && _session?.RevertCell(key.Table, key.Id, field) == true)
        {
            AfterEdit();
        }
    }

    public void RevertItem()
    {
        if (_selected is { } key && _session is not null && _session.RevertItem(key.Table, key.Id) > 0)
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
        if (_selected is { } key && _session.Find(key.Table, key.Id) is null)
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
        RefreshLook();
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
        Matches = _session is null ? [] : _session.Search(new ItemFilter { Query = _query, Type = _type, Job = _job, MinLevel = _minLevel, MaxLevel = _maxLevel, ChangedOnly = _changedOnly, WearableOnly = _scope == ItemScope.Equipment });
        Shown = Truncated ? Matches.Take(ShownLimit).ToList() : Matches;
        _types = _session is null ? [] : _scope == ItemScope.Equipment ? _session.EquipTypes : _session.Types;
    }

    public bool Wears(int characterType) => Look is { } look && (look.CharacterTypes == 0 || (look.CharacterTypes & (1u << (characterType - 1))) != 0);

    public bool Everyone => Look is { CharacterTypes: 0 };

    public bool SetEveryone(bool everyone)
    {
        if (Look is not { } look || everyone == (look.CharacterTypes == 0))
        {
            return false;
        }

        return Edit(EquipmentFields.WearersField, EquipmentFields.TextOf(everyone ? 0 : (1u << EquipmentFields.CharacterTypes) - 1));
    }

    public bool SetWearer(int characterType, bool wears)
    {
        if (Look is not { CharacterTypes: not 0 } look)
        {
            return false;
        }

        var flags = EquipmentFields.WithWearer(look.CharacterTypes, characterType, wears);
        return flags != 0 && flags != look.CharacterTypes && Edit(EquipmentFields.WearersField, EquipmentFields.TextOf(flags));
    }

    public bool ApplyLook(EquipLookChoice choice)
    {
        ArgumentNullException.ThrowIfNull(choice);
        if (_selected is not { } key || _session is null)
        {
            return false;
        }

        var result = _session.CopyLook(key.Table, key.Id, choice.Table, choice.Id);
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

    public void TryLook(EquipLookChoice? choice)
    {
        if (choice is null || _session is null)
        {
            Trial.Show(null);
            return;
        }

        Trial.Show(_session.LookOf(choice.Table, choice.Id) with { CharacterTypes = 0 }, Preview.CharacterType);
    }

    public bool HasAttributes => _selected is { } key && _session?.HasAttributes(key.Id) == true;

    public bool CanRemoveAttributes => !_flow.Busy && _selected is { } key && _session?.Pack.IsAdded(ItemNames.AttributeTable, key.Id.ToString(System.Globalization.CultureInfo.InvariantCulture)) == true;

    public IReadOnlyList<string> AttributeFields => _session?.AttributeFields ?? [];

    public IReadOnlyList<string> SetMemberFields => _session?.SetMemberFields ?? [];

    public IReadOnlyList<string> SetBonusFields => _session?.SetBonusFields ?? [];

    public string CompanionValue(string table, int id, string field) => _session?.Value(table, id, field) ?? string.Empty;

    public string CompanionOriginal(string table, int id, string field) => _session?.Original(table, id, field) ?? string.Empty;

    public bool CompanionChanged(string table, int id, string field) => _session?.IsChanged(table, id, field) == true;

    public bool EditCompanion(string table, int id, string field, string text)
    {
        if (_session is null)
        {
            return false;
        }

        var result = _session.Set(table, id, field, text);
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

    public void RevertCompanion(string table, int id, string field)
    {
        if (_session?.RevertCell(table, id, field) == true)
        {
            AfterEdit();
        }
    }

    public bool AddAttributes()
    {
        if (_selected is not { } key || _session is null || !_session.AddAttributes(key.Id))
        {
            return false;
        }

        AfterEdit();
        return true;
    }

    public bool RemoveAttributes()
    {
        if (_selected is not { } key || _session is null || !_session.RemoveAttributes(key.Id))
        {
            return false;
        }

        AfterEdit();
        return true;
    }

    public string MemberName(int id) => _session?.FindById(id) is { } item ? NameOf(item) : string.Empty;

    private EquipLook? BodyPart(int id) => _session?.FindById(id) is { } item ? _session.LookOf(item.Table, item.Id) : null;

    private void RefreshLook()
    {
        RefreshChoices();
        if (_scope != ItemScope.Equipment)
        {
            return;
        }

        Preview.Show(Look);
    }

    private void RefreshChoices()
    {
        LookChoices = _scope == ItemScope.Equipment && SelectedIsWearable && _selected is { } key && _session is not null ? _session.LookChoices(key.Table, key.Id, _lookQuery) : [];
    }

    private void RefreshDiff()
    {
        DiffLines = _session is null ? [] : [.. _session.Diff().Select(entry => Loc.F(Str.ItemEdDiffLine, entry.Table, entry.Id, entry.Field, entry.Original, entry.Changed))];
    }

    private async Task LoadAsync(string folder, bool keepDraft)
    {
        NoteText = string.Empty;
        _flow.Fail(string.Empty);
        _flow.StartBusy(Loc.T(Str.ItemEdLoading));
        Load.Begin();
        ItemEditorSession? session = null;
        var failed = false;
        try
        {
            var pack = keepDraft && _session is not null ? _session.Pack : _backend.LoadPack();
            if (!keepDraft)
            {
                _flow.LoadMeta(pack);
            }

            session = await _backend.LoadItemsAsync(pack).ConfigureAwait(true);
            if (session is null)
            {
                NoteText = Loc.T(Str.SkillEdNoData);
            }
            else
            {
                _commentLimit = await Task.Run(() => WidestOriginal(session)).ConfigureAwait(true);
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

        _session = session;
        _loaded = !failed;
        _loadedClient = folder;
        Load.Finish(session is not null, NoteText);
        _follower.Accept(_backend.CatalogStamp);
        _selected = null;
        _usage = null;
        Usage = [];
        UsageReady = false;
        IconFiles = ListIconFiles();
        Search();
        RefreshDiff();
        _flow.RefreshState();
        Raise();
    }

    private List<string> ListIconFiles()
    {
        if (_session is null)
        {
            return [];
        }

        var imported = _backend.Pictures?.Catalog().Pictures.Where(picture => picture.PictureKind is { } kind && !PictureKinds.IsSprite(kind)).Select(picture => picture.File) ?? [];
        return [.. _session.Search().Select(item => item.IconFile).Concat(imported).Where(file => file.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase)];
    }

    private int? WidestOriginal(ItemEditorSession session)
    {
        var widest = 0;
        foreach (var item in session.Search())
        {
            if (_backend.Measure(session.Original(item.Table, item.Id, ItemEditorSession.CommentField)) is { } width)
            {
                widest = Math.Max(widest, width);
            }
            else
            {
                return null;
            }
        }

        return widest > 0 ? widest : null;
    }

    private IReadOnlyList<ItemUsage> Combined(int itemId)
    {
        var shops = ShopUsage?.Invoke(itemId);
        var boxes = BoxUsage?.Invoke(itemId);
        var own = _baseUsage.Where(usage => !(shops is not null && usage.Kind == ItemUsageKind.Shop) && !(boxes is not null && usage.Kind == ItemUsageKind.Box));
        return [.. own, .. shops ?? [], .. MyShopUsage?.Invoke(itemId) ?? [], .. RecipeUsage?.Invoke(itemId) ?? [], .. boxes ?? [], .. SetUsage?.Invoke(itemId) ?? [], .. PetUsage?.Invoke(itemId) ?? []];
    }

    private async Task LoadUsageAsync(ItemKey key)
    {
        try
        {
            _usage ??= _backend.UsageAsync();
            var index = await _usage.ConfigureAwait(true);
            if (_selected == key)
            {
                _baseUsage = index.Of(key.Id);
                Usage = Combined(key.Id);
                UsageReady = true;
                Raise();
            }
        }
        catch (Exception ex) when (PackFlow.IsLoadFailure(ex))
        {
            _usage = null;
            if (_selected == key)
            {
                UsageReady = true;
                Raise();
            }
        }
    }

    private void Raise() => Changed?.Invoke();
}
