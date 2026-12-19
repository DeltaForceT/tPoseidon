using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using tPoseidon.Core.LibConfig;

namespace tPoseidon.Panel;

public sealed class GameDataPage : Grid
{
    public const double SectionColumn = 190;

    private readonly GameDataModel _model;
    private readonly ListBox _sections = new() { MinHeight = 0 };
    private readonly ContentControl _host = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch };
    private readonly SkillsSectionView _skills;
    private readonly ItemsSectionView _items;
    private readonly EquipmentSectionView _equipment;
    private readonly MonstersSectionView _monsters;
    private readonly RecipesSectionView _recipes;
    private readonly SetsSectionView _sets;
    private readonly PetsSectionView _pets;
    private readonly GrowthSectionView _growth;
    private readonly ShopsSellersPage? _shops;
    private readonly MyShopPage? _myShop;
    private string _shownKey = string.Empty;
    private readonly BoxesSectionView _boxes;
    private readonly GameDataTransferView _share;
    private readonly LoadOverlay _overlay = new();
    private readonly Dictionary<string, ILoadStatus> _gates = [];
    private bool _syncing;

    public GameDataPage(GameDataModel model, Action<string, int>? openFashion = null)
    {
        _model = model ?? throw new ArgumentNullException(nameof(model));
        _skills = new SkillsSectionView(model.Skills);
        _items = new ItemsSectionView(model.Items);
        _equipment = new EquipmentSectionView(model.Items, () => _ = SelectAsync(_model.Sections.First(section => section.Key == GameDataModel.ItemsKey)), openFashion);
        _monsters = new MonstersSectionView(model.Monsters);
        _recipes = new RecipesSectionView(model.Recipes);
        _sets = new SetsSectionView(model.Sets);
        _pets = new PetsSectionView(model.Pets);
        _growth = new GrowthSectionView(model.Growth);
        if (model.Shops is { } parts)
        {
            _shops = new ShopsSellersPage(parts.Sellers);
            _myShop = new MyShopPage(parts.MyShop, () => parts.Sellers.ArtLibrary);
        }
        _boxes = new BoxesSectionView(model.Boxes);
        _share = new GameDataTransferView(model.Transfer);
        ColumnDefinitions = new ColumnDefinitions($"{SectionColumn},*");
        var left = new StackPanel { Spacing = 6, Margin = new Thickness(0, 0, 14, 0) };
        left.Children.Add(new TextBlock { Text = Loc.T(Str.GameDataSections), FontWeight = FontWeight.Bold });
        left.Children.Add(_sections);
        BuildGates();
        var right = new Grid();
        right.Children.Add(_host);
        right.Children.Add(_overlay);
        _overlay.Guard(_host);
        SetColumn(left, 0);
        SetColumn(right, 1);
        Children.Add(left);
        Children.Add(right);
        _sections.ItemTemplate = new FuncDataTemplate<GameDataSection>((section, _) => new TextBlock { Text = section is null ? string.Empty : Loc.T(section.Title), Padding = new Thickness(6, 4) });
        _sections.ItemsSource = _model.Sections;
        _sections.SelectionChanged += (_, _) =>
        {
            if (!_syncing && _sections.SelectedItem is GameDataSection section)
            {
                _ = SelectAsync(section);
            }
        };
        _model.Changed += OnChanged;
        Sync();
    }

    public ListBox Sections => _sections;

    public ContentControl Host => _host;

    public SkillsSectionView Skills => _skills;

    public ItemsSectionView Items => _items;

    public EquipmentSectionView Equipment => _equipment;

    public MonstersSectionView Monsters => _monsters;

    public RecipesSectionView Recipes => _recipes;

    public SetsSectionView Sets => _sets;

    public PetsSectionView Pets => _pets;

    public GrowthSectionView Growth => _growth;
    public ShopsSellersPage? Shops => _shops;

    public MyShopPage? MyShop => _myShop;

    public string ShownKey => _shownKey;

    public event Action<string>? SectionShown;
    public BoxesSectionView Boxes => _boxes;
    public GameDataTransferView Share => _share;

    public LoadOverlay Overlay => _overlay;

    public ILoadStatus? GateOf(string key) => _gates.GetValueOrDefault(key);

    public Task ShownAsync() => GuardAsync(_model.Selected.Key, _model.ShownAsync);

    public void Returned() => _model.Returned();

    private Task SelectAsync(GameDataSection section) => GuardAsync(section.Key, () => _model.SelectAsync(section));

    private IReadOnlyList<LoadTracker> TrackersOf(string key) => key switch
    {
        GameDataModel.SkillsKey => [_model.Skills.Load],
        GameDataModel.ItemsKey or GameDataModel.EquipmentKey or GameDataModel.SetsKey => [_model.Items.Load],
        GameDataModel.MonstersKey => [_model.Monsters.Load],
        GameDataModel.RecipesKey => [_model.Items.Load, _model.Recipes.Load],
        GameDataModel.BoxesKey => [_model.Items.Load, _model.Boxes.Load],
        GameDataModel.PetsKey => [_model.Items.Load, _model.Pets.Load],
        GameDataModel.GrowthKey => [_model.Growth.Load],
        _ => [],
    };

    private void BuildGates()
    {
        foreach (var section in _model.Sections)
        {
            var trackers = TrackersOf(section.Key);
            if (trackers.Count > 0)
            {
                _gates[section.Key] = trackers.Count == 1 ? trackers[0] : new LoadStatusGroup([.. trackers]);
            }
        }

        if (_model.Shops is { } parts)
        {
            var sellers = LoadStatuses.Shops(parts.Sellers);
            _gates[GameDataModel.ShopsKey] = sellers;
            _gates[GameDataModel.MyShopKey] = new LoadStatusGroup(sellers, LoadStatuses.MyShop(parts.MyShop));
        }

        _gates[GameDataModel.ShareKey] = LoadStatuses.Transfer(_model.Transfer);
    }

    private async Task GuardAsync(string key, Func<Task> action)
    {
        try
        {
            await action().ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            foreach (var tracker in TrackersOf(key).Where(tracker => tracker.Phase == LoadPhase.Loading))
            {
                tracker.Fail(ex.Message);
            }
        }
    }

    private void OnChanged()
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            Sync();
        }
        else
        {
            Dispatcher.UIThread.Post(Sync);
        }
    }

    private void Sync()
    {
        _syncing = true;
        _sections.SelectedItem = _model.Selected;
        _host.Content = _model.Selected.Key switch
        {
            GameDataModel.SkillsKey => _skills,
            GameDataModel.ItemsKey => _items,
            GameDataModel.EquipmentKey => _equipment,
            GameDataModel.MonstersKey => _monsters,
            GameDataModel.RecipesKey => _recipes,
            GameDataModel.SetsKey => _sets,
            GameDataModel.PetsKey => _pets,
            GameDataModel.GrowthKey => _growth,
            GameDataModel.ShopsKey => _shops,
            GameDataModel.MyShopKey => _myShop,
            GameDataModel.BoxesKey => _boxes,
            GameDataModel.ShareKey => _share,
            _ => null,
        };
        _syncing = false;
        _overlay.Bind(_gates.GetValueOrDefault(_model.Selected.Key));
        if (_shownKey != _model.Selected.Key)
        {
            _shownKey = _model.Selected.Key;
            SectionShown?.Invoke(_shownKey);
        }
    }
}

public sealed class SkillsSectionView : StackPanel
{
    private readonly SkillEditorModel _model;
    private readonly PackCardsView _pack;
    private readonly TextBox _search = GmKit.Box(Loc.T(Str.SkillEdSearchHint), 320);
    private readonly ComboBox _type = new() { Height = GameSkin.ControlHeight + 5, MinHeight = 0, Width = 180 };
    private readonly ComboBox _job = new() { Height = GameSkin.ControlHeight + 5, MinHeight = 0, Width = 180 };
    private readonly CheckBox _changedOnly = new() { Content = Loc.T(Str.SkillEdChangedOnly) };
    private readonly FormulaBuilderView _formula;
    private readonly MasterItemView _master;
    private readonly GmTabs _tabs;
    private readonly TextBlock _count = new() { Foreground = Tokens.TextMuted, FontSize = Tokens.FontSizeCaption };
    private readonly ListBox _list = new() { Height = 260, FontSize = Tokens.FontSizeCaption };
    private readonly Banner _note = new();
    private readonly Banner _issues = new();
    private readonly Banner _shared = new();
    private readonly Button _confirmShared = PageParts.Action(Loc.T(Str.SkillEdSharedConfirm));
    private readonly TextBlock _selectedLine = new() { FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
    private readonly StackPanel _tables = new() { Spacing = 12 };
    private readonly Button _undo = PageParts.Action(Loc.T(Str.SkillEdUndo));
    private readonly Button _redo = PageParts.Action(Loc.T(Str.SkillEdRedo));
    private readonly Button _revertCell = PageParts.Action(Loc.T(Str.SkillEdRevertCell));
    private readonly Button _revertSkill = PageParts.Action(Loc.T(Str.SkillEdRevertSkill));
    private readonly Button _revertAll = PageParts.Action(Loc.T(Str.SkillEdRevertAll));
    private readonly SkillLookCard _look;
    private readonly TextBlock _diff = new() { FontSize = Tokens.FontSizeCaption, TextWrapping = TextWrapping.Wrap };
    private readonly GmPictureSlot _iconSlot;
    private readonly TextBlock _iconLine = new() { Foreground = Tokens.TextMuted, FontSize = Tokens.FontSizeCaption, VerticalAlignment = VerticalAlignment.Center };
    private readonly Button _importIcon = PageParts.Action(Loc.T(Str.PictureImportSkillImport));
    private readonly Button _originalIcon = PageParts.Action(Loc.T(Str.PictureImportSkillOriginal));
    private readonly ContentControl _importHost = new();
    private readonly Dictionary<(string Table, int Level, string Field), TextBox> _cells = [];
    private (string Table, int Level, string Field)? _focused;
    private readonly TableCard _useCard;
    private readonly TableCard _effectCard;
    private readonly DeferredSync _deferred;
    private int _builtFor = -1;
    private SkillEditorSession? _builtSession;
    private bool _syncing;

    public SkillsSectionView(SkillEditorModel model)
    {
        _model = model ?? throw new ArgumentNullException(nameof(model));
        _deferred = new DeferredSync(Sync);
        _useCard = new TableCard(this);
        _effectCard = new TableCard(this);
        _tables.Children.Add(_useCard.Root);
        _tables.Children.Add(_effectCard.Root);
        _pack = new PackCardsView(model.Flow, () => model.IsLoaded && model.Session is not null, model.RestoreBackupAsync);
        _look = new SkillLookCard(model);
        _formula = new FormulaBuilderView(model.Formula);
        _master = new MasterItemView(model);
        Spacing = 12;
        _list.ItemTemplate = new FuncDataTemplate<SkillListItem>((item, _) => Row(item));
        _search.TextChanged += (_, _) =>
        {
            if (!_syncing)
            {
                _model.Query = _search.Text ?? string.Empty;
            }
        };
        _type.SelectionChanged += (_, _) =>
        {
            if (!_syncing && _type.SelectedIndex >= 0)
            {
                _model.TypeFilter = _type.SelectedIndex == 0 ? null : _model.Types[_type.SelectedIndex - 1];
            }
        };
        _job.SelectionChanged += (_, _) =>
        {
            if (!_syncing && _job.SelectedIndex >= 0)
            {
                _model.JobFilter = _job.SelectedIndex == 0 ? null : _model.Jobs[_job.SelectedIndex - 1];
            }
        };
        _changedOnly.IsCheckedChanged += (_, _) =>
        {
            if (!_syncing)
            {
                _model.ChangedOnly = _changedOnly.IsChecked == true;
            }
        };
        _list.SelectionChanged += (_, _) =>
        {
            if (!_syncing && _list.SelectedItem is SkillListItem item)
            {
                _deferred.Click(() => _model.Select(item.Id));
            }
        };
        _iconSlot = new GmPictureSlot(() => _model.Art, 56, 2);
        _importIcon.IsEnabled = false;
        _originalIcon.IsVisible = false;
        _importIcon.Click += async (_, _) => await OpenImportAsync().ConfigureAwait(true);
        _originalIcon.Click += (_, _) => _model.RevertIcon();
        _confirmShared.Click += (_, _) => _model.ConfirmShared();
        _undo.Click += (_, _) => _model.Undo();
        _redo.Click += (_, _) => _model.Redo();
        _revertCell.Click += (_, _) =>
        {
            if (_focused is { } cell)
            {
                _model.RevertCell(cell.Table, cell.Level, cell.Field);
            }
        };
        _revertSkill.Click += (_, _) => _model.RevertSkill();
        _revertAll.Click += (_, _) => _model.RevertAll();
        var finder = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        finder.Children.Add(_search);
        finder.Children.Add(_type);
        finder.Children.Add(_job);
        finder.Children.Add(_changedOnly);
        var edits = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        edits.Children.Add(_undo);
        edits.Children.Add(_redo);
        edits.Children.Add(_revertCell);
        edits.Children.Add(_revertSkill);
        edits.Children.Add(_revertAll);
        var sharedRow = new StackPanel { Spacing = 6 };
        sharedRow.Children.Add(_shared);
        sharedRow.Children.Add(_confirmShared);
        Children.Add(_note);
        Children.Add(PageParts.Card(Loc.T(Str.GameDataSkills), null, finder, _list, _count));
        var iconRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        iconRow.Children.Add(_iconSlot);
        iconRow.Children.Add(_iconLine);
        var iconButtons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        iconButtons.Children.Add(_importIcon);
        iconButtons.Children.Add(_originalIcon);
        _tabs = new GmTabs(
            _selectedLine,
            new GmTab(Loc.T(Str.SkillTabNumbers), sharedRow, _issues, _tables, edits),
            new GmTab(Loc.T(Str.SkillTabFormula), _formula),
            new GmTab(Loc.T(Str.SkillTabMaster), _master),
            new GmTab(Loc.T(Str.SkillTabLook), _look, PageParts.Card(Loc.T(Str.PictureImportSkillCard), Loc.T(Str.PictureImportSkillNote), iconRow, iconButtons, _importHost)));
        Children.Add(_tabs);
        Children.Add(_pack);
        Children.Add(PageParts.Card(Loc.T(Str.SkillEdDiffCard), null, _diff));
        _model.Changed += OnChanged;
        Sync();
    }

    public TextBox Search => _search;

    public ComboBox JobBox => _job;

    public FormulaBuilderView Formula => _formula;

    public MasterItemView Master => _master;

    public GmTabs Tabs => _tabs;

    public ListBox List => _list;

    public PackCardsView Pack => _pack;

    public SkillLookCard Look => _look;

    public Button SaveButton => _pack.SaveButton;

    public Button RestartButton => _pack.RestartButton;

    public Button ConfirmSharedButton => _confirmShared;

    public Button RestoreBackupButton => _pack.RestoreBackupButton;

    public ListBox BackupList => _pack.BackupList;

    public Banner NoteBanner => _note;

    public Banner ErrorBanner => _pack.ErrorBanner;

    public Banner ResultBanner => _pack.ResultBanner;

    public Banner ReloadBanner => _pack.ReloadBanner;

    public Banner RunningBanner => _pack.RunningBanner;

    public Banner IssuesBanner => _issues;

    public Banner SharedBanner => _shared;

    public Button ImportIconButton => _importIcon;

    public Button OriginalIconButton => _originalIcon;

    public TextBlock IconLine => _iconLine;

    public PictureImportView? ImportView => _importHost.Content as PictureImportView;

    public async Task OpenImportAsync()
    {
        if (_model.ImportModel() is not { } import)
        {
            return;
        }

        var view = new PictureImportView(import, () => _model.Art);
        view.Picked += picture => _model.SetIcon(picture.File, tPoseidon.Core.Content.ImportedPictureCatalog.Bundle);
        _importHost.Content = view;
        var current = _model.Icon;
        await view.OpenAsync(current is { File.Length: > 0 } ? GmArt.Icon(current.File, current.Bundle) : null).ConfigureAwait(true);
    }

    public StackPanel Tables => _tables;

    public TextBlock DiffLine => _diff;

    public TextBox PackNameBox => _pack.PackNameBox;

    public CheckBox PackOnBox => _pack.PackOnBox;

    public IReadOnlyDictionary<(string Table, int Level, string Field), TextBox> Cells => _cells;

    private static Grid Row(SkillListItem? item)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("60,*,120,200") };
        if (item is null)
        {
            return grid;
        }

        var id = new TextBlock { Text = item.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), Foreground = Tokens.TextMuted };
        var name = new TextBlock { Text = item.Name, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = item.HasChanges ? Tokens.Accent : Tokens.TextPrimary };
        var type = new TextBlock { Text = SkillEditorModel.TypeLabel(item.Type), Foreground = Tokens.TextMuted };
        Grid.SetColumn(name, 1);
        Grid.SetColumn(type, 2);
        var jobs = new TextBlock { Text = SkillJobs.Join(item.Jobs ?? [], Loc.T(Str.SkillEdJobAll)), Foreground = Tokens.TextMuted, TextTrimming = TextTrimming.CharacterEllipsis };
        Grid.SetColumn(jobs, 3);
        grid.Children.Add(id);
        grid.Children.Add(name);
        grid.Children.Add(type);
        grid.Children.Add(jobs);
        return grid;
    }

    private void OnChanged()
    {
        if (_deferred.Defer())
        {
            return;
        }

        if (Dispatcher.UIThread.CheckAccess())
        {
            Sync();
        }
        else
        {
            Dispatcher.UIThread.Post(Sync);
        }
    }

    private void Sync()
    {
        _deferred.Ran();
        _syncing = true;
        var types = new List<string> { Loc.T(Str.SkillEdTypeAll) };
        types.AddRange(_model.Types.Select(SkillEditorModel.TypeLabel));
        if (_type.ItemCount != types.Count)
        {
            _type.ItemsSource = types;
        }

        _type.SelectedIndex = _model.TypeFilter is { } filter ? _model.Types.ToList().IndexOf(filter) + 1 : 0;
        var jobs = new List<string> { Loc.T(Str.SkillEdJobAny) };
        jobs.AddRange(_model.Jobs);
        if (_job.ItemCount != jobs.Count)
        {
            _job.ItemsSource = jobs;
        }

        _job.SelectedIndex = _model.JobFilter is { } job ? _model.Jobs.ToList().IndexOf(job) + 1 : 0;
        if (!ReferenceEquals(_list.ItemsSource, _model.Shown))
        {
            _list.ItemsSource = _model.Shown;
            _list.SelectedItem = _model.Shown.FirstOrDefault(item => item.Id == _model.SelectedSkillId);
        }

        if (!string.Equals(_search.Text ?? string.Empty, _model.Query, StringComparison.Ordinal))
        {
            _search.Text = _model.Query;
        }

        _changedOnly.IsChecked = _model.ChangedOnly;
        _syncing = false;
        _count.Text = Loc.F(Str.SkillEdCount, _model.Matches.Count, _model.Total);
        var skill = _model.SelectedSkill;
        _selectedLine.Text = skill is null ? Loc.T(Str.SkillEdPick) : $"{skill.Id}  {_model.Session!.NameOf(skill)}";
        BuildTables();
        RefreshCells();
        ShowIcon(skill);
        ShowShared();
        _undo.IsEnabled = _model.CanUndo;
        _redo.IsEnabled = _model.CanRedo;
        _revertAll.IsEnabled = _model.CanRevertAll;
        _revertSkill.IsEnabled = skill is not null && !_model.Busy;
        _revertCell.IsEnabled = _focused is not null && !_model.Busy;
        _pack.Sync();
        _diff.Text = _model.DiffLines.Count == 0 ? Loc.T(Str.SkillEdDiffNone) : string.Join('\n', _model.DiffLines.Take(200));
        Show(_note, BannerKind.Warning, _model.NoteText, null);
        Show(_issues, _model.IssueText.Contains(Loc.T(Str.SkillEdIssueNoSuchCell), StringComparison.Ordinal) ? BannerKind.Error : BannerKind.Warning, _model.IssueText, null);
    }

    private void ShowIcon(SkillParam2Entry? skill)
    {
        var icon = _model.Icon;
        var art = icon is { File.Length: > 0 } ? GmArt.Icon(icon.File, icon.Bundle) : null;
        if (!Equals(_iconSlot.Art, art))
        {
            _iconSlot.Show(art);
        }

        _iconLine.Text = skill is null || icon is null ? string.Empty : Loc.F(Str.PictureImportSkillLine, icon.File, icon.Bundle);
        _iconLine.Foreground = _model.IconChanged ? Tokens.Accent : Tokens.TextMuted;
        _importIcon.IsEnabled = _model.CanImport;
        _originalIcon.IsVisible = _model.IconChanged;
    }

    private static void Show(Banner banner, BannerKind kind, string title, string? detail)
    {
        if (title.Length == 0)
        {
            banner.Hide();
        }
        else
        {
            banner.Show(kind, title, detail);
        }
    }

    private void ShowShared()
    {
        var pending = _model.PendingShared;
        _confirmShared.IsVisible = pending is not null;
        if (pending is null || _model.Session?.Table(pending) is not { } table)
        {
            _shared.Hide();
            return;
        }

        _shared.Show(BannerKind.Warning, SkillEditorModel.SharedWarning(table), _model.UsedBy(table));
    }

    private void BuildTables()
    {
        if (_builtFor == _model.SelectedSkillId && ReferenceEquals(_builtSession, _model.Session))
        {
            return;
        }

        _builtFor = _model.SelectedSkillId;
        _builtSession = _model.Session;
        _cells.Clear();
        _focused = null;
        _useCard.Show(_model.Invocation, invocation => Loc.F(Str.SkillEdUseCard, invocation.Name));
        _effectCard.Show(_model.Action, action => Loc.F(Str.SkillEdEffectCard, action.Name));
    }

    private sealed class TableCard
    {
        private readonly SkillsSectionView _owner;
        private readonly Grid _grid = new();
        private readonly Dictionary<(int Row, int Column), TextBlock> _labels = [];
        private readonly Dictionary<(int Row, int Column), TextBox> _boxes = [];
        private readonly List<Control> _visible = [];
        private readonly TextBlock _title;
        private readonly TextBlock _usedBy = new() { Foreground = Tokens.TextMuted, FontSize = Tokens.FontSizeCaption, TextWrapping = TextWrapping.Wrap };
        private readonly ComboBox _column = GmKit.Choice([], 160);
        private readonly TextBox _scale = GmKit.Box(Loc.T(Str.SkillEdPercentHint), 90);
        private readonly TextBox _first = GmKit.Box(Loc.T(Str.SkillEdFirstHint), 100);
        private readonly TextBox _last = GmKit.Box(Loc.T(Str.SkillEdLastHint), 100);
        private string _table = string.Empty;

        public TableCard(SkillsSectionView owner)
        {
            _owner = owner;
            var doScale = PageParts.Action(Loc.T(Str.SkillEdScale));
            var doFill = PageParts.Action(Loc.T(Str.SkillEdFill));
            doScale.Click += (_, _) =>
            {
                if (_column.SelectedItem is string name)
                {
                    owner._model.Scale(_table, name, _scale.Text ?? string.Empty);
                }
            };
            doFill.Click += (_, _) =>
            {
                if (_column.SelectedItem is string name)
                {
                    owner._model.Fill(_table, name, _first.Text ?? string.Empty, _last.Text ?? string.Empty);
                }
            };
            var helpers = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            helpers.Children.Add(_column);
            helpers.Children.Add(_scale);
            helpers.Children.Add(doScale);
            helpers.Children.Add(_first);
            helpers.Children.Add(_last);
            helpers.Children.Add(doFill);
            var scroll = new ScrollViewer { HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled, Content = _grid };
            Root = PageParts.Card(string.Empty, Loc.T(Str.SkillEdScaleCaption) + " / " + Loc.T(Str.SkillEdFillCaption), _usedBy, scroll, helpers);
            _title = (TextBlock)((StackPanel)Root.Child!).Children[0];
            Root.IsVisible = false;
        }

        public Border Root { get; }

        public void Show(SkillTableView? table, Func<SkillTableView, string> title)
        {
            foreach (var control in _visible)
            {
                control.IsVisible = false;
            }

            _visible.Clear();
            if (table is null)
            {
                Root.IsVisible = false;
                return;
            }

            Root.IsVisible = true;
            _table = table.Name;
            _title.Text = title(table);
            _usedBy.Text = _owner._model.UsedBy(table);
            var columns = table.Columns.Where(column => !column.IsKey).ToList();
            var levels = table.Levels;
            while (_grid.ColumnDefinitions.Count < columns.Count + 1)
            {
                _grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
            }

            while (_grid.RowDefinitions.Count < levels.Count + 1)
            {
                _grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            }

            Label(0, 0, Loc.T(Str.SkillEdColumnLevel), header: true);
            for (var c = 0; c < columns.Count; c++)
            {
                Label(0, c + 1, columns[c].Name, header: true);
            }

            var r = 1;
            foreach (var level in levels)
            {
                Label(r, 0, level.ToString(System.Globalization.CultureInfo.InvariantCulture), level: true);
                for (var c = 0; c < columns.Count; c++)
                {
                    var column = columns[c];
                    if (column.Editable)
                    {
                        var key = (table.Name, level, column.Name);
                        var box = Box(r, c + 1);
                        box.Tag = key;
                        box.IsVisible = true;
                        _visible.Add(box);
                        _owner._cells[key] = box;
                    }
                    else
                    {
                        Label(r, c + 1, _owner._model.Session?.Original(table.Name, level, column.Name) ?? string.Empty);
                    }
                }

                r++;
            }

            var names = table.EditableColumns.Select(column => column.Name).ToList();
            if (!_column.Items.OfType<string>().SequenceEqual(names))
            {
                _column.ItemsSource = names;
            }

            _column.SelectedIndex = 0;
        }

        private void Label(int row, int column, string text, bool header = false, bool level = false)
        {
            if (!_labels.TryGetValue((row, column), out var label))
            {
                label = header
                    ? new TextBlock { FontWeight = FontWeight.SemiBold, Foreground = Tokens.TextMuted }
                    : level
                        ? new TextBlock { VerticalAlignment = VerticalAlignment.Center }
                        : new TextBlock { Foreground = Tokens.TextMuted, VerticalAlignment = VerticalAlignment.Center, FontSize = Tokens.FontSizeCaption };
                Place(_grid, label, column, row);
                _labels[(row, column)] = label;
            }

            label.Text = text;
            label.IsVisible = true;
            _visible.Add(label);
        }

        private TextBox Box(int row, int column)
        {
            if (!_boxes.TryGetValue((row, column), out var box))
            {
                box = _owner.NewCell();
                Place(_grid, box, column, row);
                _boxes[(row, column)] = box;
            }

            return box;
        }
    }

    private TextBox NewCell()
    {
        var box = new TextBox { Width = 92, MinHeight = 0, Height = GameSkin.ControlHeight, Padding = new Thickness(5, 2), FontSize = Tokens.FontSizeCaption };
        box.GotFocus += (_, _) =>
        {
            if (box.Tag is ValueTuple<string, int, string> key)
            {
                _focused = key;
                _revertCell.IsEnabled = !_model.Busy;
            }
        };
        box.LostFocus += (_, _) =>
        {
            if (box.Tag is ValueTuple<string, int, string> key)
            {
                Commit(key, box);
            }
        };
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && box.Tag is ValueTuple<string, int, string> key)
            {
                Commit(key, box);
            }
        };
        return box;
    }

    private static void Place(Grid grid, Control control, int column, int row)
    {
        control.Margin = new Thickness(0, 0, 6, 3);
        Grid.SetColumn(control, column);
        Grid.SetRow(control, row);
        grid.Children.Add(control);
    }

    private void Commit((string Table, int Level, string Field) key, TextBox box)
    {
        if (_syncing || _model.Session is null)
        {
            return;
        }

        var text = box.Text ?? string.Empty;
        if (string.Equals(text, _model.Session.Value(key.Table, key.Level, key.Field), StringComparison.Ordinal))
        {
            return;
        }

        if (!_model.Edit(key.Table, key.Level, key.Field, text))
        {
            RefreshCells();
        }
    }

    private void RefreshCells()
    {
        if (_model.Session is not { } session)
        {
            return;
        }

        var was = _syncing;
        _syncing = true;
        foreach (var (key, box) in _cells)
        {
            var value = session.Value(key.Table, key.Level, key.Field);
            if (!string.Equals(box.Text ?? string.Empty, value, StringComparison.Ordinal))
            {
                box.Text = value;
            }

            box.Foreground = session.IsChanged(key.Table, key.Level, key.Field) ? Tokens.Accent : Tokens.TextPrimary;
        }

        _syncing = was;
    }
}
