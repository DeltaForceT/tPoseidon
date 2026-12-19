using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using tPoseidon.Core.LibConfig;

namespace tPoseidon.Panel;

public sealed class MonstersSectionView : StackPanel
{
    private readonly MonstersModel _model;
    private readonly PackCardsView _pack;
    private readonly TextBox _search = GmKit.Box(Loc.T(Str.MonsterEdSearchHint), 260);
    private readonly ComboBox _type = new() { Height = GameSkin.ControlHeight + 5, MinHeight = 0, Width = 150 };
    private readonly TextBox _minLevel = GmKit.Box(Loc.T(Str.ItemEdMinLevel), 90);
    private readonly TextBox _maxLevel = GmKit.Box(Loc.T(Str.ItemEdMaxLevel), 90);
    private readonly CheckBox _bossOnly = new() { Content = Loc.T(Str.MonsterEdBossOnly) };
    private readonly CheckBox _changedOnly = new() { Content = Loc.T(Str.ItemEdChangedOnly) };
    private readonly TextBlock _count = new() { Foreground = Tokens.TextMuted, FontSize = Tokens.FontSizeCaption };
    private readonly ListBox _list = new() { Height = 300, FontSize = Tokens.FontSizeCaption };
    private readonly Banner _note = new();
    private readonly Banner _issues = new();
    private readonly Banner _external = new();
    private readonly TextBlock _selectedLine = new() { FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
    private readonly Button _clone = PageParts.Action(Loc.T(Str.MonsterEdClone), primary: true);
    private readonly Button _deleteClone = PageParts.Action(Loc.T(Str.MonsterEdDeleteClone));
    private readonly Button _revertMonster = PageParts.Action(Loc.T(Str.MonsterEdRevertMonster));
    private readonly Button _undo = PageParts.Action(Loc.T(Str.SkillEdUndo));
    private readonly Button _redo = PageParts.Action(Loc.T(Str.SkillEdRedo));
    private readonly Button _revertAll = PageParts.Action(Loc.T(Str.SkillEdRevertAll));
    private readonly StackPanel _details = new() { Spacing = 8 };
    private Dictionary<string, TextBox> _textBoxes = new(StringComparer.Ordinal);
    private readonly StackPanel _fieldCards = new() { Spacing = 12 };
    private readonly StackPanel _preview = new() { Spacing = 8 };
    private readonly GmPictureSlot _previewSlot;
    private readonly TextBlock _previewTitle = new() { FontWeight = FontWeight.Bold, FontSize = Tokens.FontSizeBody + 2, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _previewLines = new() { FontSize = Tokens.FontSizeCaption, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _fileNote = new() { Foreground = Tokens.TextMuted, FontSize = Tokens.FontSizeCaption, TextWrapping = TextWrapping.Wrap };
    private readonly StackPanel _drops = new() { Spacing = 4 };
    private readonly StackPanel _spawns = new() { Spacing = 4 };
    private readonly TextBlock _dropState = new() { Foreground = Tokens.TextMuted, TextWrapping = TextWrapping.Wrap, IsVisible = false };
    private readonly LoadOverlay _dropLoading = new() { MinHeight = 100 };
    private readonly Border? _dropRulesCard;
    private readonly DropEditorView? _dropEditor;
    private readonly ComboBox _bulkField = new() { Height = GameSkin.ControlHeight + 5, MinHeight = 0, Width = 200 };
    private readonly ComboBox _bulkMode = new() { Height = GameSkin.ControlHeight + 5, MinHeight = 0, Width = 200 };
    private readonly TextBox _bulkAmount = GmKit.Box(Loc.T(Str.MonsterEdBulkAmount), 120);
    private readonly Button _bulkApply = PageParts.Action(Loc.T(Str.MonsterEdBulkApply), primary: true);
    private readonly TextBlock _bulkInfo = new() { Foreground = Tokens.TextMuted, FontSize = Tokens.FontSizeCaption, TextWrapping = TextWrapping.Wrap };
    private readonly TextBox _lookFrom = GmKit.Box(Loc.T(Str.MonsterEdLookFromHint), 140);
    private readonly Button _lookApply = PageParts.Action(Loc.T(Str.MonsterEdLookApply));
    private readonly Button _sheetExport = PageParts.Action(Loc.T(Str.MonsterEdSheetExport));
    private readonly Button _sheetImport = PageParts.Action(Loc.T(Str.MonsterEdSheetImport));
    private readonly TextBlock _sheetText = new() { Foreground = Tokens.TextMuted, FontSize = Tokens.FontSizeCaption, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _lookName = new() { Foreground = Tokens.TextMuted, FontSize = Tokens.FontSizeCaption };
    private readonly TextBlock _diff = new() { FontSize = Tokens.FontSizeCaption, TextWrapping = TextWrapping.Wrap };
    private readonly Dictionary<bool, MonsterGrid> _grids = [];
    private Dictionary<string, TextBox> _boxes = new(StringComparer.Ordinal);
    private Dictionary<string, (TextBlock Original, Button Reset, string Table, string Field)> _marks = new(StringComparer.Ordinal);
    private IReadOnlyList<string> _typeLabels = [];
    private readonly DeferredSync _deferred;
    private int? _builtFor;
    private bool _builtHasLook;
    private List<(string Table, string Field, TextBlock Cell)> _readOnly = [];
    private MonsterEditorSession? _builtSession;
    private int _usageStamp = -1;
    private bool _syncing;

    public MonstersSectionView(MonstersModel model)
    {
        _model = model ?? throw new ArgumentNullException(nameof(model));
        _deferred = new DeferredSync(Sync);
        _pack = new PackCardsView(model.Flow, () => model.IsLoaded && model.Session is not null, model.RestoreBackupAsync);
        _previewSlot = new GmPictureSlot(() => _model.Art, 96, 2);
        Spacing = 12;
        _list.ItemTemplate = new FuncDataTemplate<MonsterListItem>((item, _) => Row(item));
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
        _minLevel.TextChanged += (_, _) =>
        {
            if (!_syncing)
            {
                _model.MinLevel = ParseNumber(_minLevel.Text);
            }
        };
        _maxLevel.TextChanged += (_, _) =>
        {
            if (!_syncing)
            {
                _model.MaxLevel = ParseNumber(_maxLevel.Text);
            }
        };
        _bossOnly.IsCheckedChanged += (_, _) =>
        {
            if (!_syncing)
            {
                _model.BossOnly = _bossOnly.IsChecked == true;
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
            if (!_syncing && _list.SelectedItem is MonsterListItem item)
            {
                _deferred.Click(() => _model.Select(item.Id));
            }
        };
        _clone.Click += (_, _) => _model.CloneSelected();
        _deleteClone.Click += (_, _) => _model.DeleteSelectedClone();
        _revertMonster.Click += (_, _) => _model.RevertMonster();
        _undo.Click += (_, _) => _model.Undo();
        _redo.Click += (_, _) => _model.Redo();
        _revertAll.Click += (_, _) => _model.RevertAll();
        _bulkMode.ItemsSource = new[] { MonsterBulkMode.Percent, MonsterBulkMode.Add, MonsterBulkMode.Set }.Select(MonstersModel.ModeLabel).ToList();
        _bulkMode.SelectedIndex = 0;
        _bulkApply.Click += (_, _) => ApplyBulk();
        _lookApply.Click += (_, _) => ApplyLook();
        _sheetExport.IsEnabled = false;
        _sheetImport.IsEnabled = false;
        _sheetExport.Click += async (_, _) => await ExportSheetAsync().ConfigureAwait(true);
        _sheetImport.Click += async (_, _) => await ImportSheetAsync().ConfigureAwait(true);
        if (model.DropRules is { } rules)
        {
            _dropEditor = new DropEditorView(rules);
            _dropLoading.Bind(LoadStatuses.Drops(rules));
            _dropRulesCard = PageParts.Card(Loc.T(Str.MonsterEdDropRulesCard), Loc.T(Str.MonsterEdDropRulesNote), _dropLoading, _dropState, _dropEditor);
            rules.Changed += ShowDropState;
        }

        model.DropsFocusRequested += FocusDrops;
        _lookFrom.TextChanged += (_, _) => ShowLookName();
        var finder = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        finder.Children.Add(_search);
        finder.Children.Add(_type);
        finder.Children.Add(_minLevel);
        finder.Children.Add(_maxLevel);
        finder.Children.Add(_bossOnly);
        finder.Children.Add(_changedOnly);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        actions.Children.Add(_clone);
        actions.Children.Add(_deleteClone);
        actions.Children.Add(_revertMonster);
        var edits = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        edits.Children.Add(_undo);
        edits.Children.Add(_redo);
        edits.Children.Add(_revertAll);
        var bulk = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        bulk.Children.Add(_bulkField);
        bulk.Children.Add(_bulkMode);
        bulk.Children.Add(_bulkAmount);
        bulk.Children.Add(_bulkApply);
        var previewRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14 };
        var previewText = new StackPanel { Spacing = 4 };
        previewText.Children.Add(_previewTitle);
        previewText.Children.Add(_previewLines);
        previewRow.Children.Add(_previewSlot);
        previewRow.Children.Add(previewText);
        _preview.Children.Add(previewRow);
        _preview.Children.Add(_fileNote);
        Children.Add(_note);
        Children.Add(PageParts.Card(Loc.T(Str.GameDataMonsters), null, finder, _list, _count));
        Children.Add(_selectedLine);
        Children.Add(actions);
        Children.Add(_issues);
        Children.Add(_external);
        Children.Add(PageParts.Card(Loc.T(Str.MonsterEdPreviewCard), Loc.T(Str.MonsterEdPreviewNote), _preview));
        Children.Add(PageParts.Card(Loc.T(Str.MonsterEdDetailsCard), null, _details));
        Children.Add(_fieldCards);
        Children.Add(PageParts.Card(Loc.T(Str.MonsterEdDropsCard), Loc.T(Str.MonsterEdDropsNote), _drops));
        if (_dropRulesCard is not null)
        {
            Children.Add(_dropRulesCard);
        }

        Children.Add(PageParts.Card(Loc.T(Str.MonsterEdSpawnsCard), null, _spawns));
        Children.Add(PageParts.Card(Loc.T(Str.MonsterEdBulkCard), Loc.T(Str.MonsterEdBulkNote), bulk, _bulkInfo));
        Children.Add(edits);
        Children.Add(_pack);
        Children.Add(PageParts.Card(Loc.T(Str.SkillEdDiffCard), null, _diff));
        _model.Changed += OnChanged;
        Sync();
    }

    public PackCardsView Pack => _pack;

    public TextBox Search => _search;

    public ListBox List => _list;

    public Button CloneButton => _clone;

    public Button DeleteCloneButton => _deleteClone;

    public Button RevertMonsterButton => _revertMonster;

    public Button BulkApplyButton => _bulkApply;

    public ComboBox BulkField => _bulkField;

    public ComboBox BulkMode => _bulkMode;

    public TextBox BulkAmount => _bulkAmount;

    public TextBlock BulkInfo => _bulkInfo;

    public Button LookApplyButton => _lookApply;

    public TextBox LookFrom => _lookFrom;

    public Button SheetExportButton => _sheetExport;

    public Button SheetImportButton => _sheetImport;

    public TextBlock SheetText => _sheetText;

    public Banner NoteBanner => _note;

    public Banner IssuesBanner => _issues;

    public Banner ExternalBanner => _external;

    public TextBlock DiffLine => _diff;

    public StackPanel FieldCards => _fieldCards;

    public StackPanel DropsPanel => _drops;

    public Border? DropRulesCard => _dropRulesCard;

    public DropEditorView? DropEditor => _dropEditor;

    public TextBlock DropState => _dropState;

    public LoadOverlay DropLoading => _dropLoading;

    public StackPanel SpawnsPanel => _spawns;

    public TextBlock PreviewTitle => _previewTitle;

    public TextBlock PreviewLines => _previewLines;

    public TextBlock FileNote => _fileNote;

    public IReadOnlyDictionary<string, TextBox> FieldBoxes => _boxes;

    public IReadOnlyDictionary<string, TextBox> TextBoxes => _textBoxes;

    public static string BoxKey(string table, string field) => table + "/" + field;

    private static int? ParseNumber(string? text) => int.TryParse((text ?? string.Empty).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) ? number : null;

    private Grid Row(MonsterListItem? item)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("40,70,*,70,110,90") };
        if (item is null)
        {
            return grid;
        }

        var slot = new GmPictureSlot(() => _model.Art, 32, 1, MonstersModel.SpriteOf(item));
        var id = new TextBlock { Text = item.Id.ToString(CultureInfo.InvariantCulture), Foreground = Tokens.TextMuted, VerticalAlignment = VerticalAlignment.Center };
        var name = new TextBlock { Text = (item.IsClone ? "+ " : string.Empty) + (item.IsBoss ? "* " : string.Empty) + item.Name, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Foreground = item.HasChanges ? Tokens.Accent : Tokens.TextPrimary };
        var level = new TextBlock { Text = "Lv " + item.Level.ToString(CultureInfo.InvariantCulture), Foreground = Tokens.TextMuted, VerticalAlignment = VerticalAlignment.Center };
        var hp = new TextBlock { Text = Loc.F(Str.MonsterEdRowHp, item.MaxHp), Foreground = Tokens.TextMuted, VerticalAlignment = VerticalAlignment.Center };
        var exp = new TextBlock { Text = Loc.F(Str.MonsterEdRowExp, item.Exp), Foreground = Tokens.TextMuted, VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(id, 1);
        Grid.SetColumn(name, 2);
        Grid.SetColumn(level, 3);
        Grid.SetColumn(hp, 4);
        Grid.SetColumn(exp, 5);
        grid.Children.Add(slot);
        grid.Children.Add(id);
        grid.Children.Add(name);
        grid.Children.Add(level);
        grid.Children.Add(hp);
        grid.Children.Add(exp);
        return grid;
    }

    private void Wire(TextBox box, string table, string field)
    {
        box.LostFocus += (_, _) => Commit(table, field, box);
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                Commit(table, field, box);
            }
        };
    }

    private void Commit(string table, string field, TextBox box)
    {
        if (_syncing || _model.Selected is null)
        {
            return;
        }

        var text = box.Text ?? string.Empty;
        if (string.Equals(text, _model.Value(table, field), StringComparison.Ordinal))
        {
            return;
        }

        if (!_model.Edit(table, field, text))
        {
            Refresh();
        }
    }

    private void ApplyBulk()
    {
        if (_bulkField.SelectedItem is not string field || _bulkMode.SelectedIndex < 0)
        {
            return;
        }

        _model.Bulk(field, (MonsterBulkMode)_bulkMode.SelectedIndex, _bulkAmount.Text ?? string.Empty);
    }

    private void ApplyLook()
    {
        if (ParseNumber(_lookFrom.Text) is { } source)
        {
            _model.UseLookOf(source);
        }
    }

    private void ShowLookName()
    {
        _lookName.Text = ParseNumber(_lookFrom.Text) is { } source ? _model.LookSourceName(source) : string.Empty;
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
        var types = new List<string> { Loc.T(Str.ItemEdTypeAll) };
        types.AddRange(_model.Types.Select(MonstersModel.TypeLabel));
        if (!types.SequenceEqual(_typeLabels))
        {
            _typeLabels = types;
            _type.ItemsSource = types;
        }

        _type.SelectedIndex = _model.TypeFilter is { } filter ? _model.Types.ToList().IndexOf(filter) + 1 : 0;
        if (!ReferenceEquals(_list.ItemsSource, _model.Shown))
        {
            _list.ItemsSource = _model.Shown;
            _list.SelectedItem = _model.Selected is { } id ? _model.Shown.FirstOrDefault(item => item.Id == id) : null;
        }

        if (!string.Equals(_search.Text ?? string.Empty, _model.Query, StringComparison.Ordinal))
        {
            _search.Text = _model.Query;
        }

        var fields = _model.BulkFields;
        if (_bulkField.ItemCount != fields.Count)
        {
            _bulkField.ItemsSource = fields;
            _bulkField.SelectedIndex = fields.Count > 0 ? Math.Max(0, fields.ToList().IndexOf(MonsterNames.HpField)) : -1;
        }

        _bossOnly.IsChecked = _model.BossOnly;
        _changedOnly.IsChecked = _model.ChangedOnly;
        _syncing = false;
        _count.Text = Loc.F(Str.ItemEdCount, _model.Matches.Count, _model.Total) + (_model.Truncated ? " " + Loc.F(Str.ItemEdShownLimit, MonstersModel.ShownLimit) : string.Empty);
        var item = _model.SelectedItem;
        _selectedLine.Text = item is null ? Loc.T(Str.MonsterEdPick) : $"{item.Id}  {item.Name}" + (item.IsClone ? "  [" + Loc.T(Str.ItemEdCloneBadge) + "]" : string.Empty);
        BuildFields();
        Refresh();
        _clone.IsEnabled = _model.CanClone;
        _deleteClone.IsEnabled = _model.CanDeleteClone;
        _deleteClone.IsVisible = _model.CanDeleteClone;
        _revertMonster.IsEnabled = _model.CanRevertMonster;
        _undo.IsEnabled = _model.CanUndo;
        _redo.IsEnabled = _model.CanRedo;
        _revertAll.IsEnabled = _model.CanRevertAll;
        _bulkApply.IsEnabled = !_model.Flow.Busy && _model.Matches.Count > 0 && _bulkField.SelectedItem is not null;
        _bulkInfo.Text = (_model.Matches.Count == 0 ? Loc.T(Str.MonsterEdBulkNone) : Loc.F(Str.MonsterEdBulkScope, _model.Matches.Count(match => !match.IsExternal))) + (_model.BulkText.Length > 0 ? "  " + _model.BulkText : string.Empty);
        _pack.Sync();
        _diff.Text = _model.DiffLines.Count == 0 ? Loc.T(Str.SkillEdDiffNone) : string.Join('\n', _model.DiffLines.Take(200));
        PackCardsView.Show(_note, BannerKind.Warning, _model.NoteText);
        PackCardsView.Show(_issues, BannerKind.Warning, _model.IssueText);
        PackCardsView.Show(_external, BannerKind.Info, _model.SelectedIsExternal ? Loc.T(Str.MonsterEdFromPack) : string.Empty);
        ShowUsage();
        ShowDropState();
    }

    private void ShowDropState()
    {
        if (_dropRulesCard is null || _model.DropRules is not { } rules)
        {
            return;
        }

        _dropRulesCard.IsVisible = _model.Selected is not null;
    }

    private void FocusDrops()
    {
        Dispatcher.UIThread.Post(() => _dropRulesCard?.BringIntoView(), DispatcherPriority.Background);
    }

    private void BuildFields()
    {
        var key = _model.Selected;
        if (key == _builtFor && ReferenceEquals(_builtSession, _model.Session))
        {
            return;
        }

        var hasLook = _model.SelectedHasLook;
        if (key is not null && _builtFor is not null && ReferenceEquals(_builtSession, _model.Session) && _builtHasLook == hasLook)
        {
            _builtFor = key;
            return;
        }

        if (!ReferenceEquals(_builtSession, _model.Session))
        {
            _grids.Clear();
            _details.Children.Clear();
            _fieldCards.Children.Clear();
        }

        _builtFor = key;
        _builtSession = _model.Session;
        _builtHasLook = hasLook;
        foreach (var grid in _grids.Values)
        {
            grid.Details.IsVisible = false;
            grid.Cards.IsVisible = false;
        }

        if (key is null)
        {
            _readOnly = [];
            _boxes = new Dictionary<string, TextBox>(StringComparer.Ordinal);
            _marks = new Dictionary<string, (TextBlock Original, Button Reset, string Table, string Field)>(StringComparer.Ordinal);
            _textBoxes = new Dictionary<string, TextBox>(StringComparer.Ordinal);
            return;
        }

        if (!_grids.TryGetValue(hasLook, out var built))
        {
            built = CreateGrid();
            _grids[hasLook] = built;
            _details.Children.Add(built.Details);
            _fieldCards.Children.Add(built.Cards);
        }

        _readOnly = built.ReadOnly;
        _boxes = built.Boxes;
        _marks = built.Marks;
        _textBoxes = built.TextBoxes;
        built.Details.IsVisible = true;
        built.Cards.IsVisible = true;
    }

    private sealed record MonsterGrid(
        StackPanel Details,
        StackPanel Cards,
        Dictionary<string, TextBox> TextBoxes,
        Dictionary<string, TextBox> Boxes,
        Dictionary<string, (TextBlock Original, Button Reset, string Table, string Field)> Marks,
        List<(string Table, string Field, TextBlock Cell)> ReadOnly);

    private MonsterGrid CreateGrid()
    {
        var readOnly = new List<(string Table, string Field, TextBlock Cell)>();
        var boxes = new Dictionary<string, TextBox>(StringComparer.Ordinal);
        var marks = new Dictionary<string, (TextBlock Original, Button Reset, string Table, string Field)>(StringComparer.Ordinal);
        var textBoxes = new Dictionary<string, TextBox>(StringComparer.Ordinal);
        var details = new StackPanel { Spacing = 8 };
        var cards = new StackPanel { Spacing = 12 };
        details.Children.Add(new TextBlock { Text = Loc.T(Str.ItemEdNameLabel), Foreground = Tokens.TextMuted });
        foreach (var field in _model.TextFields)
        {
            var box = new TextBox { MinHeight = 0, Height = GameSkin.ControlHeight, Width = 420, Padding = new Thickness(5, 2) };
            Wire(box, MonsterNames.Table, field);
            textBoxes[field] = box;
            if (field != MonsterNames.NameField)
            {
                details.Children.Add(new TextBlock { Text = field, Foreground = Tokens.TextMuted });
            }

            details.Children.Add(box);
        }

        foreach (var section in _model.Sections)
        {
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("200,260,220,Auto") };
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            Place(grid, new TextBlock { Text = Loc.T(Str.ItemEdColumnField), FontWeight = FontWeight.SemiBold, Foreground = Tokens.TextMuted }, 0, 0);
            Place(grid, new TextBlock { Text = Loc.T(Str.ItemEdColumnOriginal), FontWeight = FontWeight.SemiBold, Foreground = Tokens.TextMuted }, 1, 0);
            Place(grid, new TextBlock { Text = Loc.T(Str.ItemEdColumnValue), FontWeight = FontWeight.SemiBold, Foreground = Tokens.TextMuted }, 2, 0);
            var row = 1;
            foreach (var entry in section.Rows)
            {
                grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
                Place(grid, new TextBlock { Text = entry.Name, VerticalAlignment = VerticalAlignment.Center, FontSize = Tokens.FontSizeCaption }, 0, row);
                var original = new TextBlock { Foreground = Tokens.TextMuted, VerticalAlignment = VerticalAlignment.Center, FontSize = Tokens.FontSizeCaption, TextTrimming = TextTrimming.CharacterEllipsis };
                Place(grid, original, 1, row);
                if (entry.Column.Writable)
                {
                    var box = new TextBox { MinHeight = 0, Height = GameSkin.ControlHeight, Padding = new Thickness(5, 2), FontSize = Tokens.FontSizeCaption, Width = 210 };
                    Wire(box, entry.Table, entry.Name);
                    var boxKey = BoxKey(entry.Table, entry.Name);
                    boxes[boxKey] = box;
                    Place(grid, box, 2, row);
                    var reset = PageParts.Action(Loc.T(Str.ItemEdReset));
                    var table = entry.Table;
                    var field = entry.Name;
                    reset.Click += (_, _) => _model.RevertCell(table, field);
                    Place(grid, reset, 3, row);
                    marks[boxKey] = (original, reset, table, field);
                }
                else
                {
                    var shown = new TextBlock { Foreground = Tokens.TextPrimary, VerticalAlignment = VerticalAlignment.Center, FontSize = Tokens.FontSizeCaption };
                    Place(grid, shown, 2, row);
                    readOnly.Add((entry.Table, entry.Name, shown));
                }

                row++;
            }

            var content = new StackPanel { Spacing = 8 };
            if (section.Key == "look")
            {
                Detach(_lookFrom);
                Detach(_lookApply);
                Detach(_lookName);
                var borrow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
                borrow.Children.Add(new TextBlock { Text = Loc.T(Str.MonsterEdLookFrom), VerticalAlignment = VerticalAlignment.Center });
                borrow.Children.Add(_lookFrom);
                borrow.Children.Add(_lookApply);
                borrow.Children.Add(_lookName);
                content.Children.Add(borrow);
                Detach(_sheetExport);
                Detach(_sheetImport);
                Detach(_sheetText);
                var sheet = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
                sheet.Children.Add(_sheetExport);
                sheet.Children.Add(_sheetImport);
                content.Children.Add(sheet);
                content.Children.Add(_sheetText);
            }

            content.Children.Add(new ScrollViewer { MaxHeight = 420, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto, Content = grid });
            cards.Children.Add(PageParts.Card(MonstersModel.SectionTitle(section.Key), section.Key == "look" ? Loc.T(Str.MonsterEdLookNote) : null, content));
        }

        return new MonsterGrid(details, cards, textBoxes, boxes, marks, readOnly);
    }

    private static void Detach(Control control) => (control.Parent as Avalonia.Controls.Panel)?.Children.Remove(control);

    private static void Place(Grid grid, Control control, int column, int row)
    {
        control.Margin = new Thickness(0, 0, 6, 3);
        Grid.SetColumn(control, column);
        Grid.SetRow(control, row);
        grid.Children.Add(control);
    }

    private void Refresh()
    {
        var was = _syncing;
        _syncing = true;
        foreach (var (field, box) in _textBoxes)
        {
            box.IsEnabled = _model.Selected is not null && !_model.SelectedIsExternal;
            SetText(box, _model.Value(MonsterNames.Table, field));
            box.Foreground = _model.IsChanged(MonsterNames.Table, field) ? Tokens.Accent : Tokens.TextPrimary;
        }

        foreach (var (key, box) in _boxes)
        {
            var mark = _marks[key];
            box.IsEnabled = !_model.SelectedIsExternal;
            SetText(box, _model.Value(mark.Table, mark.Field));
            var changed = _model.IsChanged(mark.Table, mark.Field);
            var fromFile = _model.IsFromFile(mark.Table, mark.Field);
            box.Foreground = changed ? Tokens.Accent : fromFile ? Tokens.Warning : Tokens.TextPrimary;
            mark.Original.Text = changed ? _model.Original(mark.Table, mark.Field) : fromFile ? Loc.F(Str.MonsterEdFromFile, _model.Original(mark.Table, mark.Field)) : string.Empty;
            mark.Reset.IsVisible = changed;
        }

        foreach (var (table, field, cell) in _readOnly)
        {
            cell.Text = _model.Original(table, field);
        }

        _syncing = was;
        var item = _model.SelectedItem;
        _previewSlot.Show(item is null ? null : MonstersModel.SpriteOf(item));
        _previewTitle.Text = item is null ? string.Empty : $"{item.Name}  #{item.Id}" + (item.IsBoss ? "  " + Loc.T(Str.MonsterEdBossTag) : string.Empty);
        _previewLines.Text = item is null ? string.Empty : string.Join('\n', PreviewTexts());
        _fileNote.Text = _model.FileCount == 0 ? string.Empty : Loc.F(Str.MonsterEdFileNote, _model.FileCount, tPoseidon.Core.Common.MonsterOverrides.FileName) + (item is { FromFile: true } ? "  " + Loc.T(Str.MonsterEdFileThis) : string.Empty);
        ShowLookName();
        _lookApply.IsEnabled = _model.SelectedHasLook && !_model.SelectedIsExternal;
        ShowSheet();
    }

    private void ShowSheet()
    {
        var status = _model.LookSheetStatus;
        _sheetExport.IsEnabled = status == LookSheetStatus.Ready;
        _sheetImport.IsEnabled = status == LookSheetStatus.Ready;
        _sheetText.Text = _model.LookSheetText.Length > 0 ? _model.LookSheetText : status switch
        {
            LookSheetStatus.Ready => Loc.T(Str.MonsterEdSheetNote),
            LookSheetStatus.NoPictures => _model.SelectedHasLook ? Loc.T(Str.MonsterEdSheetNoPictures) : string.Empty,
            LookSheetStatus.TooManyPictures => Loc.F(Str.MonsterEdSheetTooMany, _model.LookPictureCount, tPoseidon.Core.ClientArt.FashionSheet.MaxPictures),
            LookSheetStatus.TooLarge => Loc.T(Str.MonsterEdSheetTooLarge),
            _ => string.Empty,
        };
    }

    private async Task ExportSheetAsync()
    {
        if (TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage || _model.ExportLookSheet() is not { } sheet || _model.SelectedItem is not { } item)
        {
            return;
        }

        var file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions { Title = Loc.T(Str.MonsterEdSheetExport), SuggestedFileName = "look-" + item.Id.ToString(CultureInfo.InvariantCulture) + ".png", DefaultExtension = "png", FileTypeChoices = [FilePickerFileTypes.ImagePng] }).ConfigureAwait(true);
        if (file is null)
        {
            return;
        }

        await using var stream = await file.OpenWriteAsync().ConfigureAwait(true);
        FashionPictures.Write(sheet, stream);
        _model.SayLookSheet(Loc.F(Str.MonsterEdSheetSaved, file.Name));
    }

    private async Task ImportSheetAsync()
    {
        if (TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage)
        {
            return;
        }

        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions { Title = Loc.T(Str.MonsterEdSheetImport), FileTypeFilter = [FilePickerFileTypes.ImagePng] }).ConfigureAwait(true);
        if (files.Count == 0)
        {
            return;
        }

        await using var stream = await files[0].OpenReadAsync().ConfigureAwait(true);
        _model.ImportLookSheet(stream, Path.GetFileNameWithoutExtension(files[0].Name));
    }

    private IEnumerable<string> PreviewTexts()
    {
        var table = MonsterNames.Table;
        string Number(string field) => _model.Value(table, field);
        yield return Loc.F(Str.MonsterEdPreviewLevel, Number(MonsterNames.LevelField), Number(MonsterNames.TypeField));
        yield return Loc.F(Str.MonsterEdPreviewVitals, Number(MonsterNames.HpField), Number("MaxMpLv"));
        yield return Loc.F(Str.MonsterEdPreviewAttack, Number("ApLv"), Number("AcLv"), Number("DpLv"), Number("MdLv"));
        yield return Loc.F(Str.MonsterEdPreviewReward, Number(MonsterNames.ExpField), Number("TM"), Number("GMin"), Number("GMax"));
        yield return Loc.F(Str.MonsterEdPreviewSpeed, Number("WalkSpeed"), Number("RunSpeed"));
    }

    private static void SetText(TextBox box, string value)
    {
        if (!string.Equals(box.Text ?? string.Empty, value, StringComparison.Ordinal) && !box.IsFocused)
        {
            box.Text = value;
        }
    }

    private void ShowUsage()
    {
        var stamp = HashCode.Combine(_model.Selected, _model.UsageReady, _model.Drops.Count, _model.Spawns.Count, _model.Value(MonsterNames.Table, MonsterNames.DropIndexField));
        if (stamp == _usageStamp)
        {
            return;
        }

        _usageStamp = stamp;
        _drops.Children.Clear();
        _spawns.Children.Clear();
        if (_model.Selected is null)
        {
            return;
        }

        if (!_model.UsageReady)
        {
            _drops.Children.Add(new TextBlock { Text = Loc.T(Str.MonsterEdUsageLoading), Foreground = Tokens.TextMuted });
            return;
        }

        if (_model.Drops.Count == 0)
        {
            _drops.Children.Add(new TextBlock { Text = Loc.T(Str.MonsterEdDropsNone), Foreground = Tokens.TextMuted });
        }

        foreach (var drop in _model.Drops)
        {
            var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            var detail = drop.Table == 0 ? Loc.F(Str.MonsterEdDropLine, drop.ItemName, drop.Rate.ToString("0.####", CultureInfo.InvariantCulture), drop.Count) : Loc.F(Str.MonsterEdDropTableLine, drop.ItemName, drop.Rate.ToString("0.####", CultureInfo.InvariantCulture), drop.Count, drop.Table);
            line.Children.Add(new TextBlock { Text = detail, FontSize = Tokens.FontSizeCaption, VerticalAlignment = VerticalAlignment.Center });
            var open = PageParts.Action(Loc.T(Str.MonsterEdOpenItem));
            var itemId = drop.ItemId;
            open.Click += (_, _) => _model.OpenItem(itemId);
            line.Children.Add(open);
            _drops.Children.Add(line);
        }

        if (_model.Spawns.Count == 0)
        {
            _spawns.Children.Add(new TextBlock { Text = Loc.T(Str.MonsterEdSpawnsNone), Foreground = Tokens.TextMuted });
        }

        foreach (var spawn in _model.Spawns)
        {
            _spawns.Children.Add(new TextBlock { Text = Loc.F(Str.MonsterEdSpawnLine, spawn.Map, spawn.Max), FontSize = Tokens.FontSizeCaption });
        }
    }
}
