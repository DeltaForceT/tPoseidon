using System.Globalization;
using tPoseidon.Core.LibConfig;
using tPoseidon.Core.Translator;
using tPoseidon.Core.Translator.Preview;
using tPoseidon.Hosting;

namespace tPoseidon.Panel;

public sealed record GameDataSection(string Key, Str Title);

public sealed record ShopsParts(ShopsModel Sellers, MyShopModel MyShop);

public sealed class GameDataModel
{
    public const string SkillsKey = "skills";

    public const string ItemsKey = "items";

    public const string EquipmentKey = "equipment";

    public const string MonstersKey = "monsters";

    public const string RecipesKey = "recipes";

    public const string SetsKey = "sets";

    public const string PetsKey = "pets";

    public const string GrowthKey = "growth";

    public const string ShopsKey = "shops";

    public const string MyShopKey = "my-shop";

    public const string BoxesKey = "boxes";

    public const string ShareKey = "share";

    private readonly IGameDataBackend _backend;

    private bool _itemsRequested;

    private ItemEditorSession? _setsSession;

    private long _setsStamp = -1;

    public GameDataModel(IGameDataBackend backend, ShopsParts? shops = null)
    {
        _backend = backend ?? throw new ArgumentNullException(nameof(backend));
        Shops = shops;
        Flow = new PackFlow(backend) { Compose = Compose };
        Skills = new SkillEditorModel(backend, Flow);
        Items = new ItemsModel(backend, Flow);
        Monsters = new MonstersModel(backend, Flow);
        Recipes = new RecipesModel(backend, Flow, () => Items.Session);
        Boxes = new BoxesModel(backend, Flow, Items);
        Transfer = new GameDataTransferModel(backend, Flow);
        Sets = new SetsModel(backend, Flow, () => Items.Session);
        Pets = new PetsModel(backend, Flow, () => Items.Session);
        Growth = new GrowthModel(backend, Flow);
        Skills.Items = () => Items.Session;
        Skills.NeedItems = () =>
        {
            if (Items.Session is null && !_itemsRequested)
            {
                _itemsRequested = true;
                _ = Items.ShownAsync();
            }
        };
        Sections = [new GameDataSection(SkillsKey, Str.GameDataSkills), new GameDataSection(ItemsKey, Str.GameDataItems), new GameDataSection(EquipmentKey, Str.GameDataEquipment), new GameDataSection(MonstersKey, Str.GameDataMonsters), new GameDataSection(RecipesKey, Str.GameDataRecipes), new GameDataSection(BoxesKey, Str.GameDataBoxes), new GameDataSection(SetsKey, Str.GameDataSets), new GameDataSection(PetsKey, Str.GameDataPets), new GameDataSection(GrowthKey, Str.GameDataGrowth), .. shops is null ? [] : new[] { new GameDataSection(ShopsKey, Str.PanelPagesShops), new GameDataSection(MyShopKey, Str.PanelPagesMyShop) }, new GameDataSection(ShareKey, Str.GameDataShare)];
        Selected = Sections[0];
        Skills.Changed += () =>
        {
            if (Skills.Master is not null && Items.Session is null && !_itemsRequested)
            {
                _itemsRequested = true;
                _ = Items.ShownAsync();
            }

            Changed?.Invoke();
        };
        Items.Changed += () =>
        {
            if (Selected.Key == SkillsKey && Items.Session is not null && Skills.SelectedSkillId != 0)
            {
                _ = Skills.ShowDescPreview();
            }

            Changed?.Invoke();
        };
        Monsters.Changed += () => Changed?.Invoke();
        Recipes.Changed += () => Changed?.Invoke();
        Boxes.Changed += () => Changed?.Invoke();
        Sets.Changed += () => Changed?.Invoke();
        Pets.Changed += () => Changed?.Invoke();
        Growth.Changed += () => Changed?.Invoke();
        Items.Changed += () =>
        {
            var session = Items.Session;
            var stamp = session?.Pack.Stamp ?? -1;
            if (ReferenceEquals(session, _setsSession) && stamp == _setsStamp)
            {
                return;
            }

            _setsSession = session;
            _setsStamp = stamp;
            Sets.Refresh();
        };
        Sets.ItemsChanged += Items.ExternalEdit;
        Items.SetUsage = Sets.UsageOf;
        Items.PetUsage = Pets.UsageOf;
        Items.OpenTargetRequested += (section, table, id) => _ = OpenTargetAsync(section, table, id);
        Sets.OpenItemRequested += id => _ = OpenItemAsync(id);
        Pets.OpenItemRequested += id => _ = OpenItemAsync(id);
        Items.RecipeUsage = id => [.. Recipes.UsageOf(id), .. Skills.MasterUsageOf(id)];
        Items.OpenSkillRequested += id => _ = OpenSkillAsync(id);
        Skills.OpenItemRequested += id => _ = OpenItemAsync(id);
        Items.BoxUsage = Boxes.UsageOf;
        Items.OpenBoxRequested += id => _ = OpenBoxAsync(id);
        Items.OpenLevelGiftRequested += id => _ = OpenLevelGiftAsync(id);
        Boxes.OpenItemRequested += id => _ = OpenItemAsync(id);
        Items.OpenRecipeRequested += (table, id) => _ = OpenRecipeAsync(table, id);
        Recipes.OpenItemRequested += id => _ = OpenItemAsync(id);
        Items.OpenMonsterRequested += id => _ = OpenMonsterAsync(id);
        Monsters.OpenItemRequested += id => _ = OpenItemAsync(id);
        if (shops is not null)
        {
            Items.ShopUsage = ShopUsageOf;
            Items.MyShopUsage = MyShopUsageOf;
            Items.OpenShopRequested += sale => _ = OpenShopAsync(sale);
            Items.OpenMyShopRequested += code => _ = OpenMyShopAsync(code);
            shops.MyShop.BoxNameOf = id => Boxes.IsLoaded && Boxes.Session?.IsBox(id) == true ? Boxes.LabelOf(id) : null;
            shops.MyShop.OpenBoxRequested += id => _ = OpenBoxAsync(id);
        }
    }

    public event Action? Changed;

    public IReadOnlyList<GameDataSection> Sections { get; }

    public GameDataSection Selected { get; private set; }

    public PackFlow Flow { get; }

    public SkillEditorModel Skills { get; }

    public ItemsModel Items { get; }

    public MonstersModel Monsters { get; }

    public RecipesModel Recipes { get; }

    public SetsModel Sets { get; }

    public PetsModel Pets { get; }

    public GrowthModel Growth { get; }

    public ShopsParts? Shops { get; }

    public async Task OpenTargetAsync(string section, string table, int id)
    {
        var target = Sections.FirstOrDefault(item => item.Key == section);
        if (target is null)
        {
            return;
        }

        await SelectAsync(target).ConfigureAwait(true);
        if (section == SetsKey)
        {
            Sets.Select(new SetRef(table, id));
        }
        else if (section == PetsKey)
        {
            Pets.Select(new RowRef(table, id));
        }
    }

    public async Task OpenShopAsync(ShopSale sale)
    {
        ArgumentNullException.ThrowIfNull(sale);
        if (Shops is null)
        {
            return;
        }

        await SelectAsync(Sections.First(item => item.Key == ShopsKey)).ConfigureAwait(true);
        Shops.Sellers.SelectSeller(sale.MapId, sale.Kind, sale.NpcType, sale.PosId);
    }

    public async Task OpenMyShopAsync(int goodsCode)
    {
        if (Shops is null)
        {
            return;
        }

        await SelectAsync(Sections.First(item => item.Key == MyShopKey)).ConfigureAwait(true);
        Shops.MyShop.ChooseGoods(goodsCode);
    }

    public void Returned()
    {
        if (Shops is not null && Selected.Key == ShopsKey)
        {
            Shops.Sellers.CatchUp();
        }
    }

    public BoxesModel Boxes { get; }

    public GameDataTransferModel Transfer { get; }

    public async Task OpenSkillAsync(int id)
    {
        var section = Sections.First(item => item.Key == SkillsKey);
        await SelectAsync(section).ConfigureAwait(true);
        Skills.Select(id);
    }

    public async Task OpenMonsterAsync(int id)
    {
        var section = Sections.First(item => item.Key == MonstersKey);
        await SelectAsync(section).ConfigureAwait(true);
        Monsters.ShowDrops(id);
    }

    public async Task OpenRecipeAsync(string table, int id)
    {
        var section = Sections.First(item => item.Key == RecipesKey);
        await SelectAsync(section).ConfigureAwait(true);
        Recipes.Select(new RecipeRef(table, id));
    }

    public async Task OpenBoxAsync(int id)
    {
        var section = Sections.First(item => item.Key == BoxesKey);
        await SelectAsync(section).ConfigureAwait(true);
        Boxes.Select(id);
    }

    public async Task OpenLevelGiftAsync(int id)
    {
        var section = Sections.First(item => item.Key == BoxesKey);
        await SelectAsync(section).ConfigureAwait(true);
        Boxes.ShowView(BoxesView.LevelGifts);
        Boxes.Gifts.Select(id);
    }

    public async Task OpenItemAsync(int id)
    {
        var section = Sections.First(item => item.Key == ItemsKey);
        await SelectAsync(section).ConfigureAwait(true);
        Items.SelectById(id);
    }

    public void Select(GameDataSection section)
    {
        ArgumentNullException.ThrowIfNull(section);
        if (Sections.Contains(section))
        {
            Selected = section;
            if (UsesItems)
            {
                Items.Scope = Selected.Key == EquipmentKey ? ItemScope.Equipment : ItemScope.All;
            }

            Changed?.Invoke();
        }
    }

    public bool UsesItems => Selected.Key is ItemsKey or EquipmentKey;

    public async Task SelectAsync(GameDataSection section)
    {
        Select(section);
        if (UsesItems)
        {
            await Items.ShownAsync().ConfigureAwait(true);
            if (!Recipes.IsLoaded)
            {
                await Recipes.ShownAsync().ConfigureAwait(true);
            }

            await LoadShopUsageAsync().ConfigureAwait(true);
            if (!Pets.IsLoaded)
            {
                await Pets.ShownAsync().ConfigureAwait(true);
            }

            if (!Boxes.IsLoaded)
            {
                await Boxes.ShownAsync().ConfigureAwait(true);
            }

            Items.RefreshRecipeUsage();
        }
        else if (Selected.Key == MonstersKey)
        {
            await Monsters.ShownAsync().ConfigureAwait(true);
        }
        else if (Selected.Key == RecipesKey)
        {
            await Items.ShownAsync().ConfigureAwait(true);
            await Recipes.ShownAsync().ConfigureAwait(true);
        }
        else if (Selected.Key == SetsKey)
        {
            await Items.ShownAsync().ConfigureAwait(true);
            Sets.Refresh();
        }
        else if (Selected.Key == PetsKey)
        {
            await Items.ShownAsync().ConfigureAwait(true);
            await Pets.ShownAsync().ConfigureAwait(true);
        }
        else if (Selected.Key == GrowthKey)
        {
            await Growth.ShownAsync().ConfigureAwait(true);
        }
        else if (Shops is not null && Selected.Key is ShopsKey or MyShopKey)
        {
            await ShowShopsAsync().ConfigureAwait(true);
        }
        else if (Selected.Key == BoxesKey)
        {
            await Items.ShownAsync().ConfigureAwait(true);
            await Boxes.ShownAsync().ConfigureAwait(true);
        }
    }

    public async Task ShownAsync()
    {
        await Skills.ShownAsync().ConfigureAwait(true);
        if (UsesItems)
        {
            await Items.ShownAsync().ConfigureAwait(true);
            if (!Recipes.IsLoaded)
            {
                await Recipes.ShownAsync().ConfigureAwait(true);
            }

            await LoadShopUsageAsync().ConfigureAwait(true);
            if (!Pets.IsLoaded)
            {
                await Pets.ShownAsync().ConfigureAwait(true);
            }

            if (!Boxes.IsLoaded)
            {
                await Boxes.ShownAsync().ConfigureAwait(true);
            }

            Items.RefreshRecipeUsage();
        }
        else if (Selected.Key == MonstersKey)
        {
            await Monsters.ShownAsync().ConfigureAwait(true);
        }
        else if (Selected.Key == RecipesKey)
        {
            await Items.ShownAsync().ConfigureAwait(true);
            await Recipes.ShownAsync().ConfigureAwait(true);
        }
        else if (Selected.Key == SetsKey)
        {
            await Items.ShownAsync().ConfigureAwait(true);
            Sets.Refresh();
        }
        else if (Selected.Key == PetsKey)
        {
            await Items.ShownAsync().ConfigureAwait(true);
            await Pets.ShownAsync().ConfigureAwait(true);
        }
        else if (Selected.Key == GrowthKey)
        {
            await Growth.ShownAsync().ConfigureAwait(true);
        }
        else if (Shops is not null && Selected.Key is ShopsKey or MyShopKey)
        {
            await ShowShopsAsync().ConfigureAwait(true);
        }
        else if (Selected.Key == BoxesKey)
        {
            await Items.ShownAsync().ConfigureAwait(true);
            await Boxes.ShownAsync().ConfigureAwait(true);
        }
    }

    private async Task ShowShopsAsync()
    {
        var parts = Shops!;
        await parts.Sellers.EnsureLoadedAsync().ConfigureAwait(true);
        if (Selected.Key == ShopsKey)
        {
            parts.Sellers.CatchUp();
            return;
        }

        if (!Boxes.IsLoaded)
        {
            await Items.ShownAsync().ConfigureAwait(true);
            await Boxes.ShownAsync().ConfigureAwait(true);
        }

        if (parts.MyShop.GoodsLoaded)
        {
            parts.MyShop.Refresh();
        }
        else
        {
            await parts.MyShop.LoadAsync().ConfigureAwait(true);
        }

        parts.MyShop.ArtChanged();
    }

    private async Task LoadShopUsageAsync()
    {
        if (Shops is null)
        {
            return;
        }

        await Shops.Sellers.EnsureLoadedAsync().ConfigureAwait(true);
        await Shops.MyShop.LoadAsync().ConfigureAwait(true);
    }

    private IReadOnlyList<ItemUsage>? ShopUsageOf(int itemId)
    {
        if (Shops is not { Sellers.IsLoaded: true } parts)
        {
            return null;
        }

        return [.. parts.Sellers.SoldBy(itemId).Take(ItemUsageIndex.PerKind).Select(sale => new ItemUsage(ItemUsageKind.Shop, parts.Sellers.NpcName(sale.NpcType), sale.MapName) { Seller = sale })];
    }

    private IReadOnlyList<ItemUsage> MyShopUsageOf(int itemId) =>
        Shops is null ? [] : [.. Shops.MyShop.SoldBy(itemId).Take(ItemUsageIndex.PerKind).Select(sale => new ItemUsage(ItemUsageKind.MyShop, sale.GoodsName, sale.Group + ", " + sale.Tab) { MyShopCode = sale.GoodsCode })];

    private OverridePack? Compose()
    {
        var owners = new (OverridePack? Pack, Func<string, bool> Tables)[]
        {
            (Skills.Session?.Pack, table => !ItemNames.EditableTables.Contains(table, StringComparer.Ordinal) && !MonsterNames.EditableTables.Contains(table, StringComparer.Ordinal) && !RecipeNames.EditableTables.Contains(table, StringComparer.Ordinal) && Recipes.Session?.OwnsTable(table) != true && Pets.Session?.OwnsTable(table) != true && Growth.Session?.OwnsTable(table) != true && !PetNames.EditableTables.Contains(table, StringComparer.Ordinal) && !GrowthNames.OwnedTables.Contains(table, StringComparer.Ordinal) && !BoxNames.EditableTables.Contains(table, StringComparer.Ordinal) && !MapMusicNames.Owns(table)),
            (Items.Session?.Pack, table => ItemNames.EditableTables.Contains(table, StringComparer.Ordinal)),
            (Monsters.Session?.Pack, table => MonsterNames.EditableTables.Contains(table, StringComparer.Ordinal)),
            (Recipes.Session?.Pack, table => RecipeNames.EditableTables.Contains(table, StringComparer.Ordinal) || Recipes.Session?.OwnsTable(table) == true),
            (Boxes.Session?.Pack, table => BoxNames.EditableTables.Contains(table, StringComparer.Ordinal)),
            (Pets.Session?.Pack, table => PetNames.EditableTables.Contains(table, StringComparer.Ordinal)),
            (Growth.Session?.Pack, table => GrowthNames.OwnedTables.Contains(table, StringComparer.Ordinal)),
        };
        var present = owners.Where(owner => owner.Pack is not null).ToList();
        if (present.Count == 0)
        {
            return null;
        }

        present.Add((_backend.LoadPack(), MapMusicNames.Owns));

        var pack = present[0].Pack!.Clone();
        foreach (var owner in present.Skip(1))
        {
            pack.TakeTables(owner.Pack!, owner.Tables);
        }

        return pack;
    }
}

public sealed class SkillEditorModel
{
    public const int ShownLimit = 600;

    private readonly IGameDataBackend _backend;
    private readonly PackFlow _flow;
    private readonly HashSet<string> _confirmed = new(StringComparer.Ordinal);
    private SkillEditorSession? _session;
    private bool _loaded;
    private string _loadedClient = string.Empty;
    private string _query = string.Empty;
    private int? _type;
    private string? _job;
    private bool _changedOnly;
    private int _selected;

    public SkillEditorModel(IGameDataBackend backend, PackFlow? flow = null)
    {
        _backend = backend ?? throw new ArgumentNullException(nameof(backend));
        _flow = flow ?? new PackFlow(backend) { Compose = () => _session?.Pack.Clone() };
        _flow.Changed += Raise;
        _flow.Restored += OnRestored;
        Formula = new FormulaEditorModel(this);
    }

    public event Action? Changed;

    public event Action<int>? OpenItemRequested;

    public FormulaEditorModel Formula { get; }

    public Func<ItemEditorSession?> Items { get; set; } = static () => null;

    public Action? NeedItems { get; set; }

    public string MasterIssueText { get; private set; } = string.Empty;

    public IReadOnlyList<string> Jobs => _session?.JobNames ?? [];

    public string? JobFilter
    {
        get => _job;
        set
        {
            _job = string.IsNullOrEmpty(value) ? null : value;
            Search();
            Raise();
        }
    }

    public SkillMasterView? Master => _session is not null && _selected != 0 ? _session.MasterOf(_selected) : null;

    public string ItemName(int itemId) => itemId <= 0 ? string.Empty : Items()?.FindAny(itemId)?.Name is { Length: > 0 } name ? name : "#" + itemId.ToString(CultureInfo.InvariantCulture);

    public bool ItemKnown(int itemId) => Items()?.FindAny(itemId) is not null;

    public IReadOnlyList<ItemListItem> ItemChoices(string query) => Items() is { } items ? [.. items.Search(new ItemFilter { Query = query }).Take(CatalogPicker.MaximumResults)] : [];

    public bool SetMaster(int itemId, int count)
    {
        if (_session is null || _selected == 0)
        {
            return false;
        }

        var issues = _session.SetMaster(_selected, itemId, count);
        MasterIssueText = string.Join('\n', issues.Select(Describe));
        if (issues.Count == 0 && !ItemKnown(itemId))
        {
            MasterIssueText = Loc.F(Str.SkillMasterUnknownItem, itemId);
        }

        AfterEdit();
        return issues.Count == 0;
    }

    public void RevertMaster()
    {
        if (_session is not null && _selected != 0 && _session.RevertMaster(_selected))
        {
            MasterIssueText = string.Empty;
            AfterEdit();
        }
    }

    public void OpenItem(int itemId) => OpenItemRequested?.Invoke(itemId);

    public IReadOnlyList<ItemUsage> MasterUsageOf(int itemId)
    {
        if (_session is null || itemId <= 0)
        {
            return [];
        }

        return [.. _session.Skills
            .Where(skill => _session.MasterOf(skill.Id) is { } master && master.ItemId == itemId)
            .Select(skill => new ItemUsage(ItemUsageKind.SkillMaster, _session.NameOf(skill), Loc.F(Str.SkillMasterUsageDetail, _session.MasterOf(skill.Id)!.ItemCount)) { SkillId = skill.Id })];
    }

    public void Touched() => AfterEdit();

    public PackFlow Flow => _flow;

    public bool Busy => _flow.Busy;

    public string BusyText => _flow.BusyText;

    public string ErrorText => _flow.ErrorText;

    public string ResultText => _flow.ResultText;

    public string ReloadText => _flow.ReloadText;

    public string IssueText { get; private set; } = string.Empty;

    public string NoteText { get; private set; } = string.Empty;

    public string StatusText => _flow.StatusText;

    public bool NeedsRestart => _flow.NeedsRestart;

    public bool ClientPending => _flow.ClientPending;

    public bool ClientRunning => _flow.ClientRunning;

    public string? PendingShared { get; private set; }

    public bool IsLoaded => _loaded;

    private LoadTracker? _load;

    public LoadTracker Load => _load ??= new LoadTracker(() => Loc.T(Str.SkillEdLoading), () => LoadAsync(_backend.ClientFolder));

    public SkillEditorSession? Session => _session;

    public string PackName
    {
        get => _flow.PackName;
        set => _flow.PackName = value;
    }

    public bool PackEnabled
    {
        get => _flow.PackEnabled;
        set => _flow.PackEnabled = value;
    }

    public IReadOnlyList<SkillListItem> Matches { get; private set; } = [];

    public IReadOnlyList<SkillListItem> Shown { get; private set; } = [];

    public bool Truncated => Matches.Count > ShownLimit;

    public int Total => _session?.Skills.Count ?? 0;

    public IReadOnlyList<BackupRow> Backups => _flow.Backups;

    public IReadOnlyList<string> DiffLines { get; private set; } = [];

    public int SelectedSkillId => _selected;

    public SkillParam2Entry? SelectedSkill => _session?.Find(_selected);

    public SkillTableView? Invocation => _session is not null && _selected != 0 ? _session.InvocationOf(_selected) : null;

    public SkillTableView? Action => _session is not null && _selected != 0 ? _session.ActionOf(_selected) : null;

    public IReadOnlyList<int> Types => _session?.Types ?? [];

    public string Query
    {
        get => _query;
        set
        {
            _query = value ?? string.Empty;
            Search();
            Raise();
        }
    }

    public int? TypeFilter
    {
        get => _type;
        set
        {
            _type = value;
            Search();
            Raise();
        }
    }

    public bool ChangedOnly
    {
        get => _changedOnly;
        set
        {
            _changedOnly = value;
            Search();
            Raise();
        }
    }

    public bool CanSave => !Busy && _session is not null;

    public bool CanUndo => !Busy && _session is { CanUndo: true };

    public bool CanRedo => !Busy && _session is { CanRedo: true };

    public bool CanRevertAll => !Busy && _session is { ChangeCount: > 0 };

    public bool CanRestartServers => _flow.CanRestartServers;

    public static string TypeLabel(int type) => type == tPoseidon.Core.Game.Skills.SkillDefinition.PassiveType ? Loc.T(Str.SkillEdTypePassive) : Loc.F(Str.SkillEdTypeNumber, type);

    public async Task ShownAsync()
    {
        var folder = _backend.ClientFolder;
        if (!_loaded || !string.Equals(folder, _loadedClient, StringComparison.OrdinalIgnoreCase))
        {
            await LoadAsync(folder).ConfigureAwait(true);
        }
        else
        {
            _flow.RefreshState();
            Raise();
        }
    }

    public void Select(int skillId)
    {
        _selected = _session?.Find(skillId) is null ? 0 : skillId;
        PendingShared = null;
        IssueText = string.Empty;
        MasterIssueText = string.Empty;
        RefreshDiff();
        Raise();
    }

    public bool IsShared(SkillTableView? table) => table is { IsShared: true } && !_confirmed.Contains(table.Name);

    public static string SharedWarning(SkillTableView table)
    {
        ArgumentNullException.ThrowIfNull(table);
        return Loc.F(Str.SkillEdSharedWarn, table.Name, table.UserCount);
    }

    public string UsedBy(SkillTableView table)
    {
        ArgumentNullException.ThrowIfNull(table);
        var names = table.UsedBy.Take(6).Select(id => _session?.NameOf(id) is { Length: > 0 } name ? name : id.ToString(CultureInfo.InvariantCulture));
        var more = table.UserCount > 6 ? ", ..." : string.Empty;
        return Loc.F(Str.SkillEdUsedBy, table.UserCount, string.Join(", ", names) + more);
    }

    public void ConfirmShared()
    {
        if (PendingShared is { } table)
        {
            _confirmed.Add(table);
            PendingShared = null;
            Raise();
        }
    }

    public bool Edit(string table, int level, string field, string text)
    {
        if (!Guard(table) || _session is null)
        {
            return false;
        }

        var result = _session.Set(table, level, field, text);
        return Finish(result);
    }

    public bool Scale(string table, string field, string percent)
    {
        if (!Guard(table) || _session is null)
        {
            return false;
        }

        if (!CellValidator.TryNumber(percent, out var factor))
        {
            return Finish(new CellSetResult(false, string.Empty, [new CellIssue(CellIssueCode.NotANumber, true, percent ?? string.Empty)]));
        }

        return Finish(_session.Scale(table, field, factor));
    }

    public bool Fill(string table, string field, string first, string last)
    {
        if (!Guard(table) || _session is null)
        {
            return false;
        }

        return Finish(_session.FillBetween(table, field, first, last));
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

    public string LookIssueText { get; private set; } = string.Empty;

    public tPoseidon.Core.ClientArt.ClientArtLibrary? Art => _backend.Art;

    public IReadOnlyList<string> IconFiles => _session?.IconFiles ?? [];

    public string LookValue(string field) => _session is not null && _selected != 0 ? _session.LookValue(_selected, field) : string.Empty;

    private DescPreviewModel? _descPreview;

    private int _previewLevel = 1;

    public DescPreviewModel DescPreview => _descPreview ??= new DescPreviewModel(_backend);

    public int PreviewLevel
    {
        get => _previewLevel;
        set => _previewLevel = Math.Max(1, value);
    }

    public int PreviewTopLevel => SelectedSkill is { } skill ? Math.Max(1, skill.MaxSkillLevel) : 1;

    public Func<PreviewAssets, WindowPreview>? DescriptionPreview(string? name = null, string? comment = null)
    {
        if (_session is null || _selected == 0 || SelectedSkill is not { } skill)
        {
            return null;
        }

        var session = _session;
        var id = _selected;
        var level = Math.Clamp(_previewLevel, 1, Math.Max(1, skill.MaxSkillLevel));
        var shownName = (name ?? session.LookValue(id, SkillEditorSession.NameField)).Trim();
        string? Cell(string table, int at, string field) => table.Length == 0 || session.Value(table, at, field) is not { Length: > 0 } value ? null : value;
        IReadOnlyList<string> LinesAt(int at) => SkillLevelText.Lines(session.LookOriginal(id, "Property"), at, field => Cell(skill.EsaiiTable, at, field), field => Cell(skill.EsaTable, at, field), shownName);
        var lines = LinesAt(level);
        var nextLines = level < skill.MaxSkillLevel ? LinesAt(level + 1) : [];
        var picture = (File: session.LookOriginal(id, "CmtFileName").Trim(), Bundle: int.TryParse(session.LookOriginal(id, "CmtBundleNum").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var own) ? own : 0);
        if (picture.File.Length == 0 && int.TryParse(session.LookOriginal(id, "SkillCardID").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var cardId) && Items()?.FindAny(cardId) is { } card && Items()!.PictureOf(card.Table, card.Id, ItemPictureSlot.Detail) is { } detail)
        {
            picture = (detail.File, detail.Bundle);
        }

        var points = int.TryParse(session.LookOriginal(id, "MasterTMPoint").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var master) ? master : 0;
        var input = new SkillInfoInput(
            shownName,
            level,
            skill.MaxSkillLevel,
            points,
            (comment ?? session.LookValue(id, SkillEditorSession.CommentField)).Trim(),
            lines,
            picture.File,
            picture.Bundle,
            session.LookOriginal(id, SkillEditorSession.NameField),
            session.LookOriginal(id, SkillEditorSession.CommentField),
            nextLines);
        return assets => SkillInfoWindow.Render(input, assets);
    }

    public Task ShowDescPreview(string? name = null, string? comment = null)
    {
        if (Items() is null && SelectedSkill is not null)
        {
            NeedItems?.Invoke();
        }

        return DescPreview.Show(DescriptionPreview(name, comment));
    }

    public string LookOriginal(string field) => _session is not null && _selected != 0 ? _session.LookOriginal(_selected, field) : string.Empty;

    public bool LookChanged(string field) => _session is not null && _selected != 0 && _session.IsLookChanged(_selected, field);

    public bool EditLook(string field, string text)
    {
        if (_session is null || _selected == 0)
        {
            return false;
        }

        var result = _session.SetLook(_selected, field, text);
        LookIssueText = string.Join('\n', result.Issues.Select(issue => issue.Code switch
        {
            CellIssueCode.NotText => Loc.T(Str.SkillEdLookIssueEmpty),
            CellIssueCode.UnseenValue => Loc.F(Str.SkillEdLookIssueUnseen, issue.Detail),
            CellIssueCode.TooLong => Loc.F(Str.SkillEdLookIssueLong, issue.Detail),
            _ => Describe(issue),
        }));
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

    public void RevertLook(string field)
    {
        if (_session is not null && _selected != 0 && _session.RevertLook(_selected, field))
        {
            LookIssueText = string.Empty;
            AfterEdit();
        }
    }

    public void RevertCell(string table, int level, string field)
    {
        if (_session?.RevertCell(table, level, field) == true)
        {
            AfterEdit();
        }
    }

    public bool CanImport => _backend.Pictures is not null && _session is not null && _selected != 0 && !Busy;

    public SkillIcon? Icon => _session is not null && _selected != 0 ? _session.IconOf(_selected) : null;

    public bool IconChanged => _session is not null && _selected != 0 && _session.IconChanged(_selected);

    public PictureImportModel? ImportModel()
    {
        if (_backend.Pictures is not { } pictures || _session is null)
        {
            return null;
        }

        var session = _session;
        return new PictureImportModel(pictures, tPoseidon.Core.ClientArt.Import.PictureKind.SkillIcon, () => [.. session.IconRefs().Select(item => new tPoseidon.Core.ClientArt.Import.PictureRef(item.File, item.Bundle))]);
    }

    public bool SetIcon(string file, int bundle)
    {
        if (_session is null || _selected == 0)
        {
            return false;
        }

        return Finish(_session.SetIcon(_selected, file, bundle));
    }

    public void RevertIcon()
    {
        if (_session is not null && _selected != 0 && _session.RevertIcon(_selected))
        {
            AfterEdit();
        }
    }

    public void RevertSkill()
    {
        if (_session is not null && _selected != 0 && _session.RevertSkill(_selected) > 0)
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

    public Task RetryPendingAsync() => _flow.RetryPendingAsync();

    public Task RestartServersAsync() => _flow.RestartServersAsync();

    private bool Guard(string table)
    {
        if (_session?.Table(table) is { } view && IsShared(view))
        {
            PendingShared = table;
            Raise();
            return false;
        }

        return true;
    }

    private bool Finish(CellSetResult result)
    {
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

    private void AfterEdit()
    {
        _flow.ClearMessages();
        Search();
        RefreshDiff();
        _flow.RefreshState();
        Raise();
    }

    private void OnRestored(OverridePack pack)
    {
        if (_session is null)
        {
            return;
        }

        _session.ReplacePack(pack);
        _confirmed.Clear();
        AfterEdit();
    }

    private async Task LoadAsync(string folder)
    {
        NoteText = string.Empty;
        _flow.Fail(string.Empty);
        _flow.StartBusy(Loc.T(Str.SkillEdLoading));
        Load.Begin();
        SkillEditorSession? session = null;
        var failed = false;
        try
        {
            var pack = _backend.LoadPack();
            _flow.LoadMeta(pack);
            session = await _backend.LoadAsync(pack).ConfigureAwait(true);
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

        _session = session;
        _loaded = !failed;
        _loadedClient = folder;
        _selected = 0;
        Load.Finish(session is not null, NoteText);
        _confirmed.Clear();
        Search();
        RefreshDiff();
        _flow.RefreshState();
        Raise();
    }

    private void Search()
    {
        Matches = _session is null ? [] : _session.Search(_query, _type, _changedOnly, _job);
        Shown = Truncated ? Matches.Take(ShownLimit).ToList() : Matches;
    }

    private void RefreshDiff()
    {
        DiffLines = _session is null ? [] : [.. _session.Diff().Select(entry => Loc.F(Str.SkillEdDiffLine, entry.Table, entry.Level, entry.Field, entry.Original, entry.Changed, entry.UsedBy))];
    }

    private static string Describe(CellIssue issue) => issue.Code switch
    {
        CellIssueCode.NotANumber => Loc.F(Str.SkillEdIssueNotANumber, issue.Detail),
        CellIssueCode.NotAnInteger => Loc.F(Str.SkillEdIssueNotAnInteger, issue.Detail),
        CellIssueCode.OutOfRange => Loc.F(Str.SkillEdIssueOutOfRange, issue.Detail),
        CellIssueCode.Negative => Loc.F(Str.SkillEdIssueNegative, issue.Detail),
        CellIssueCode.NotFinite => Loc.F(Str.SkillEdIssueNotFinite, issue.Detail),
        CellIssueCode.NotEditable => Loc.T(Str.SkillEdIssueNotEditable),
        CellIssueCode.NoSuchCell => Loc.T(Str.SkillEdIssueNoSuchCell),
        CellIssueCode.ReadOnlyRow => Loc.T(Str.SkillMasterNoRow),
        CellIssueCode.BelowBaseline => Loc.F(Str.SkillEdIssueBelow, issue.Detail),
        _ => Loc.F(Str.SkillEdIssueAbove, issue.Detail),
    };

    private void Raise() => Changed?.Invoke();
}
