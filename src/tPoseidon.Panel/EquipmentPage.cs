using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using tPoseidon.Core.ClientArt.Outfits;
using tPoseidon.Core.LibConfig;
using tPoseidon.Hosting.GameMaster;

namespace tPoseidon.Panel;

public sealed class EquipmentSectionView : StackPanel
{
    private static readonly Dictionary<string, Str> Labels = new(StringComparer.Ordinal)
    {
        ["APPlus"] = Str.EquipStatAttack,
        ["ACPlus"] = Str.EquipStatAC,
        ["DXPlus"] = Str.EquipStatDX,
        ["MAPlus"] = Str.EquipStatMagicAttack,
        ["MDPlus"] = Str.EquipStatMagicDefence,
        ["DAPlus"] = Str.EquipStatDA,
        ["LKPlus"] = Str.EquipStatLuck,
        ["DPPlus"] = Str.EquipStatDefence,
        ["HVPlus"] = Str.EquipStatHV,
        ["MaxHPPlus"] = Str.EquipStatMaxHp,
        ["MaxMPPlus"] = Str.EquipStatMaxMp,
        ["MaxWTPlus"] = Str.EquipStatMaxWeight,
        ["HPRecoveryRate"] = Str.EquipStatHpRecovery,
        ["MPRecoveryRate"] = Str.EquipStatMpRecovery,
        ["MinLevel"] = Str.EquipFieldLevel,
        ["MinStatType"] = Str.EquipFieldStatType,
        ["MinStatLv"] = Str.EquipFieldStatLevel,
        ["ChrGender"] = Str.EquipFieldGender,
        ["ChrFTypeFlag"] = Str.EquipFieldFashionKind,
        ["Weight"] = Str.EquipFieldWeight,
        ["Value"] = Str.EquipFieldValue,
        ["Ncash"] = Str.EquipFieldCashPrice,
        ["Life"] = Str.EquipFieldLife,
        ["RefineIndex"] = Str.EquipFieldRefineIndex,
        ["RefineType"] = Str.EquipFieldRefineType,
        ["CompoundSlot"] = Str.EquipFieldCompoundSlot,
        ["ReformCount"] = Str.EquipFieldReformCount,
        ["SetItemID"] = Str.EquipFieldSetId,
        ["EquipFileName"] = Str.EquipFieldWornFile,
        ["PivotID"] = Str.EquipFieldPivot,
        ["PaletteId"] = Str.EquipFieldPalette,
        ["PartFileName"] = Str.EquipFieldPartFile,
        ["HideHat"] = Str.EquipFieldHideHair,
    };

    private static readonly OutfitAction[] Actions = [OutfitAction.Stand, OutfitAction.Walk, OutfitAction.Run, OutfitAction.Sit, OutfitAction.Glad];

    private readonly ItemsModel _model;
    private readonly DescPreviewView _descPreview;
    private readonly Action _openItems;
    private readonly Action<string, int>? _openFashion;
    private readonly Button _fashion = PageParts.Action(Loc.T(Str.EquipOpenFashion));
    private readonly PackCardsView _pack;
    private readonly TextBox _search = GmKit.Box(Loc.T(Str.ItemEdSearchHint), 240);
    private readonly ComboBox _slot = new() { Height = GameSkin.ControlHeight + 5, MinHeight = 0, Width = 170 };
    private readonly ComboBox _job = new() { Height = GameSkin.ControlHeight + 5, MinHeight = 0, Width = 140 };
    private readonly TextBox _minLevel = GmKit.Box(Loc.T(Str.ItemEdMinLevel), 90);
    private readonly TextBox _maxLevel = GmKit.Box(Loc.T(Str.ItemEdMaxLevel), 90);
    private readonly CheckBox _changedOnly = new() { Content = Loc.T(Str.ItemEdChangedOnly) };
    private readonly TextBlock _count = new() { Foreground = Tokens.TextMuted, FontSize = Tokens.FontSizeCaption };
    private readonly ListBox _list = new() { Height = 300, FontSize = Tokens.FontSizeCaption };
    private readonly Banner _note = new();
    private readonly Banner _issues = new();
    private readonly TextBlock _selectedLine = new() { FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _notGear = new() { Foreground = Tokens.Warning, TextWrapping = TextWrapping.Wrap };
    private readonly Button _clone = PageParts.Action(Loc.T(Str.ItemEdClone), primary: true);
    private readonly Button _deleteClone = PageParts.Action(Loc.T(Str.ItemEdDeleteClone));
    private readonly Button _revertItem = PageParts.Action(Loc.T(Str.ItemEdRevertItem));
    private readonly Button _items = PageParts.Action(Loc.T(Str.EquipOpenItems));
    private readonly Button _undo = PageParts.Action(Loc.T(Str.SkillEdUndo));
    private readonly Button _redo = PageParts.Action(Loc.T(Str.SkillEdRedo));
    private readonly Button _revertAll = PageParts.Action(Loc.T(Str.SkillEdRevertAll));
    private readonly FashionStage _stage;
    private readonly FashionStage _trialStage;
    private readonly ComboBox _character = new() { Height = GameSkin.ControlHeight + 5, MinHeight = 0, Width = 150 };
    private readonly ComboBox _action = new() { Height = GameSkin.ControlHeight + 5, MinHeight = 0, Width = 120 };
    private readonly Button _turnLeft = PageParts.Action("<");
    private readonly Button _turnRight = PageParts.Action(">");
    private readonly TextBlock _previewNote = new() { Foreground = Tokens.TextMuted, TextWrapping = TextWrapping.Wrap, FontSize = Tokens.FontSizeCaption };
    private readonly TextBox _lookSearch = GmKit.Box(Loc.T(Str.EquipBorrowSearch), 300);
    private readonly ListBox _lookList = new() { Height = 220, FontSize = Tokens.FontSizeCaption };
    private readonly Button _useLook = PageParts.Action(Loc.T(Str.EquipBorrowUse), primary: true);
    private readonly TextBlock _lookNone = new() { Foreground = Tokens.TextMuted, FontSize = Tokens.FontSizeCaption };
    private readonly CheckBox _everyone = new() { Content = Loc.T(Str.EquipEveryone) };
    private readonly WrapPanel _wearers = new();
    private readonly List<CheckBox> _wearerBoxes = [];
    private readonly StackPanel _groups = new() { Spacing = 12 };
    private readonly StackPanel _sets = new() { Spacing = 6 };
    private readonly StackPanel _elements = new() { Spacing = 4 };
    private readonly StackPanel _usage = new() { Spacing = 4 };
    private readonly TextBlock _diff = new() { FontSize = Tokens.FontSizeCaption, TextWrapping = TextWrapping.Wrap };
    private readonly Dictionary<string, GroupCards> _builtGroups = new(StringComparer.Ordinal);
    private Dictionary<string, TextBox> _boxes = new(StringComparer.Ordinal);
    private Dictionary<string, (TextBlock Original, Button Reset)> _marks = new(StringComparer.Ordinal);
    private List<(string Field, TextBlock Cell)> _readOnly = [];
    private readonly Dictionary<(string Table, int Id, string Field), (TextBox Box, TextBlock Original, Button Reset)> _companions = [];
    private readonly List<(string Table, int Id, TextBlock Line)> _setLines = [];
    private readonly Button _addElement = PageParts.Action(Loc.T(Str.EquipAddElement));
    private readonly Button _removeElement = PageParts.Action(Loc.T(Str.EquipRemoveElement));
    private string _companionStamp = string.Empty;
    private IReadOnlyList<string> _slotLabels = [];
    private IReadOnlyList<EquipLookChoice>? _shownChoices;
    private readonly DeferredSync _deferred;
    private ItemKey? _builtFor;
    private ItemEditorSession? _builtSession;
    private int _usageStamp = -1;
    private bool _syncing;

    public EquipmentSectionView(ItemsModel model, Action? openItems = null, Action<string, int>? openFashion = null)
    {
        _model = model ?? throw new ArgumentNullException(nameof(model));
        _deferred = new DeferredSync(Sync);
        _openItems = openItems ?? (() => { });
        _openFashion = openFashion;
        ToolTip.SetTip(_fashion, Loc.T(Str.EquipOpenFashionTip));
        _fashion.Click += (_, _) =>
        {
            if (_model.SelectedItem is { } chosen)
            {
                _openFashion?.Invoke(chosen.Table, chosen.Id);
            }
        };
        _pack = new PackCardsView(model.Flow, () => model.IsLoaded && model.Session is not null, model.RestoreBackupAsync);
        _descPreview = new DescPreviewView(model.DescPreview);
        _stage = new FashionStage(model.Preview, 2);
        _trialStage = new FashionStage(model.Trial, 2);
        Spacing = 12;
        _list.ItemTemplate = new FuncDataTemplate<ItemListItem>((item, _) => Row(item));
        _lookList.ItemTemplate = new FuncDataTemplate<EquipLookChoice>((choice, _) => LookRow(choice));
        _search.TextChanged += (_, _) =>
        {
            if (!_syncing)
            {
                _model.Query = _search.Text ?? string.Empty;
            }
        };
        _slot.SelectionChanged += (_, _) =>
        {
            if (!_syncing && _slot.SelectedIndex >= 0)
            {
                _model.TypeFilter = _slot.SelectedIndex == 0 ? null : _model.Types[_slot.SelectedIndex - 1];
            }
        };
        _job.SelectionChanged += (_, _) =>
        {
            if (!_syncing && _job.SelectedIndex >= 0)
            {
                _model.JobFilter = _job.SelectedIndex == 0 ? null : _job.SelectedIndex;
            }
        };
        _minLevel.TextChanged += (_, _) =>
        {
            if (!_syncing)
            {
                _model.MinLevel = ParseLevel(_minLevel.Text);
            }
        };
        _maxLevel.TextChanged += (_, _) =>
        {
            if (!_syncing)
            {
                _model.MaxLevel = ParseLevel(_maxLevel.Text);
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
            if (!_syncing && _list.SelectedItem is ItemListItem item)
            {
                _deferred.Click(() => _model.Select(item.Table, item.Id));
            }
        };
        _clone.Click += (_, _) => _model.CloneSelected();
        _deleteClone.Click += (_, _) => _model.DeleteSelectedClone();
        _revertItem.Click += (_, _) => _model.RevertItem();
        _items.Click += (_, _) => _openItems();
        _addElement.Click += (_, _) => _model.AddAttributes();
        _removeElement.Click += (_, _) => _model.RemoveAttributes();
        _undo.Click += (_, _) => _model.Undo();
        _redo.Click += (_, _) => _model.Redo();
        _revertAll.Click += (_, _) => _model.RevertAll();
        _character.SelectionChanged += (_, _) =>
        {
            if (!_syncing && _character.SelectedItem is CharacterChoice choice)
            {
                _model.Preview.ChooseCharacter(choice.Type);
                _model.TryLook(_lookList.SelectedItem as EquipLookChoice);
            }
        };
        _action.ItemsSource = new[] { Str.EquipActionStand, Str.EquipActionWalk, Str.EquipActionRun, Str.EquipActionSit, Str.EquipActionGlad }.Select(Loc.T).ToList();
        _action.SelectedIndex = 0;
        _action.SelectionChanged += (_, _) =>
        {
            if (!_syncing && _action.SelectedIndex >= 0)
            {
                _model.Preview.ChooseAction(Actions[_action.SelectedIndex]);
            }
        };
        _turnLeft.Click += (_, _) => _model.Preview.Turn(-1);
        _turnRight.Click += (_, _) => _model.Preview.Turn(1);
        _lookSearch.TextChanged += (_, _) =>
        {
            if (!_syncing)
            {
                _model.LookQuery = _lookSearch.Text ?? string.Empty;
            }
        };
        _lookList.SelectionChanged += (_, _) =>
        {
            if (!_syncing)
            {
                _model.TryLook(_lookList.SelectedItem as EquipLookChoice);
                _useLook.IsEnabled = _lookList.SelectedItem is EquipLookChoice;
            }
        };
        _useLook.Click += (_, _) =>
        {
            if (_lookList.SelectedItem is EquipLookChoice choice)
            {
                _model.ApplyLook(choice);
            }
        };
        _everyone.IsCheckedChanged += (_, _) =>
        {
            if (!_syncing)
            {
                _model.SetEveryone(_everyone.IsChecked == true);
            }
        };
        for (var type = 1; type <= EquipmentFields.CharacterTypes; type++)
        {
            var number = type;
            var box = new CheckBox { Content = ItemsModel.JobLabel(number), Margin = new Thickness(0, 0, 14, 0) };
            box.IsCheckedChanged += (_, _) =>
            {
                if (!_syncing)
                {
                    _model.SetWearer(number, box.IsChecked == true);
                }
            };
            _wearerBoxes.Add(box);
            _wearers.Children.Add(box);
        }

        var finder = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        finder.Children.Add(_search);
        finder.Children.Add(_slot);
        finder.Children.Add(_job);
        finder.Children.Add(_minLevel);
        finder.Children.Add(_maxLevel);
        finder.Children.Add(_changedOnly);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        actions.Children.Add(_clone);
        actions.Children.Add(_deleteClone);
        actions.Children.Add(_revertItem);
        actions.Children.Add(_items);
        actions.Children.Add(_fashion);
        var edits = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        edits.Children.Add(_undo);
        edits.Children.Add(_redo);
        edits.Children.Add(_revertAll);
        Children.Add(_note);
        Children.Add(PageParts.Card(Loc.T(Str.GameDataEquipment), null, finder, _list, _count));
        Children.Add(_selectedLine);
        Children.Add(_notGear);
        Children.Add(actions);
        Children.Add(_issues);
        Children.Add(PageParts.Card(Loc.T(Str.EquipLookCard), Loc.T(Str.EquipLookNote), BuildLook()));
        Children.Add(PageParts.Card(Loc.T(Str.DescPrevCard), Loc.T(Str.DescPrevItemNote), _descPreview));
        Children.Add(PageParts.Card(Loc.T(Str.EquipBorrowTitle), Loc.T(Str.EquipBorrowNote), BuildBorrow()));
        Children.Add(PageParts.Card(Loc.T(Str.EquipWearersCard), Loc.T(Str.EquipWearersNote), _everyone, _wearers));
        Children.Add(_groups);
        Children.Add(PageParts.Card(Loc.T(Str.EquipSetsCard), Loc.T(Str.EquipSetsNote), _sets));
        Children.Add(PageParts.Card(Loc.T(Str.EquipElementCard), Loc.T(Str.EquipElementNote), _elements));
        Children.Add(PageParts.Card(Loc.T(Str.ItemEdUsageCard), Loc.T(Str.ItemEdUsageNote), _usage));
        Children.Add(edits);
        Children.Add(_pack);
        Children.Add(PageParts.Card(Loc.T(Str.SkillEdDiffCard), null, _diff));
        _model.Changed += OnChanged;
        _model.Preview.Changed += OnPreviewChanged;
        _model.Trial.Changed += OnPreviewChanged;
        Sync();
    }

    public PackCardsView Pack => _pack;

    public TextBox Search => _search;

    public ListBox List => _list;

    public ComboBox Slot => _slot;

    public Button CloneButton => _clone;

    public Button DeleteCloneButton => _deleteClone;

    public Button UseLookButton => _useLook;

    public Button OpenItemsButton => _items;

    public Button OpenFashionButton => _fashion;

    public ListBox LookList => _lookList;

    public TextBox LookSearch => _lookSearch;

    public FashionStage Stage => _stage;

    public FashionStage TrialStage => _trialStage;

    public TextBlock PreviewLine => _previewNote;

    public TextBlock NotGearLine => _notGear;

    public CheckBox EveryoneBox => _everyone;

    public IReadOnlyList<CheckBox> WearerBoxes => _wearerBoxes;

    public StackPanel Groups => _groups;

    public StackPanel SetsPanel => _sets;

    public StackPanel ElementsPanel => _elements;

    public StackPanel UsagePanel => _usage;

    public TextBlock DiffLine => _diff;

    public IReadOnlyDictionary<string, TextBox> FieldBoxes => _boxes;

    public static string SlotLabel(int type) => ItemDetailBuilder.SlotName(type) ?? ItemsModel.TypeLabel(type);

    public static string Label(string field) => Labels.TryGetValue(field, out var text) ? Loc.F(Str.EquipFieldLabel, Loc.T(text), field) : field;

    private static string StatName(string field) => Labels.TryGetValue(field, out var text) ? Loc.T(text) : field;

    private static int? ParseLevel(string? text) => int.TryParse((text ?? string.Empty).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var level) ? level : null;

    private StackPanel BuildLook()
    {
        var controls = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        controls.Children.Add(_character);
        controls.Children.Add(_action);
        controls.Children.Add(_turnLeft);
        controls.Children.Add(_turnRight);
        var side = new StackPanel { Spacing = 8, Margin = new Thickness(14, 0, 0, 0) };
        side.Children.Add(controls);
        side.Children.Add(_previewNote);
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(_stage);
        row.Children.Add(side);
        return row;
    }

    private StackPanel BuildBorrow()
    {
        var left = new StackPanel { Spacing = 6, Width = 520 };
        left.Children.Add(_lookSearch);
        left.Children.Add(_lookList);
        left.Children.Add(_lookNone);
        left.Children.Add(_useLook);
        var right = new StackPanel { Spacing = 4, Margin = new Thickness(14, 0, 0, 0) };
        right.Children.Add(new TextBlock { Text = Loc.T(Str.EquipBorrowTrying), Foreground = Tokens.TextMuted, FontSize = Tokens.FontSizeCaption });
        right.Children.Add(_trialStage);
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(left);
        row.Children.Add(right);
        return row;
    }

    private Grid Row(ItemListItem? item)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("40,70,*,130,60") };
        if (item is null)
        {
            return grid;
        }

        var picture = new GmPictureSlot(() => _model.Art, 32, 1, item.IconFile.Length > 0 ? GmArt.Icon(item.IconFile, item.IconBundle) : null);
        var id = new TextBlock { Text = item.Id.ToString(CultureInfo.InvariantCulture), Foreground = Tokens.TextMuted, VerticalAlignment = VerticalAlignment.Center };
        var name = new TextBlock { Text = (item.IsClone ? "+ " : string.Empty) + item.Name, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Foreground = item.HasChanges ? Tokens.Accent : Tokens.TextPrimary };
        var slot = new TextBlock { Text = SlotLabel(item.Type), Foreground = Tokens.TextMuted, VerticalAlignment = VerticalAlignment.Center };
        var level = new TextBlock { Text = "Lv " + item.MinLevel.ToString(CultureInfo.InvariantCulture), Foreground = Tokens.TextMuted, VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(id, 1);
        Grid.SetColumn(name, 2);
        Grid.SetColumn(slot, 3);
        Grid.SetColumn(level, 4);
        grid.Children.Add(picture);
        grid.Children.Add(id);
        grid.Children.Add(name);
        grid.Children.Add(slot);
        grid.Children.Add(level);
        return grid;
    }

    private static TextBlock LookRow(EquipLookChoice? choice)
    {
        var text = choice is null ? string.Empty : Loc.F(Str.EquipBorrowLine, choice.Name, choice.Id.ToString(CultureInfo.InvariantCulture), choice.Level.ToString(CultureInfo.InvariantCulture), choice.EquipFile);
        return new TextBlock { Text = text, TextTrimming = TextTrimming.CharacterEllipsis };
    }

    private void Wire(TextBox box, string field)
    {
        box.LostFocus += (_, _) => Commit(field, box);
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                Commit(field, box);
            }
        };
    }

    private void Commit(string field, TextBox box)
    {
        if (_syncing || _model.Selected is null)
        {
            return;
        }

        var text = box.Text ?? string.Empty;
        if (string.Equals(text, _model.Value(field), StringComparison.Ordinal))
        {
            return;
        }

        if (!_model.Edit(field, text))
        {
            Refresh();
        }
    }

    private void OnChanged()
    {
        if (_model.Scope != ItemScope.Equipment)
        {
            return;
        }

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

    private void OnPreviewChanged()
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            ShowPreviewState();
        }
        else
        {
            Dispatcher.UIThread.Post(ShowPreviewState);
        }
    }

    private void Sync()
    {
        _deferred.Ran();
        _syncing = true;
        var slots = new List<string> { Loc.T(Str.EquipSlotAll) };
        slots.AddRange(_model.Types.Select(SlotLabel));
        if (!slots.SequenceEqual(_slotLabels))
        {
            _slotLabels = slots;
            _slot.ItemsSource = slots;
        }

        _slot.SelectedIndex = _model.TypeFilter is { } filter ? _model.Types.ToList().IndexOf(filter) + 1 : 0;
        if (_job.ItemCount == 0)
        {
            _job.ItemsSource = new[] { Loc.T(Str.ItemEdJobAll) }.Concat(Enumerable.Range(1, ItemsModel.JobCount).Select(ItemsModel.JobLabel)).ToList();
        }

        _job.SelectedIndex = _model.JobFilter ?? 0;
        if (!ReferenceEquals(_list.ItemsSource, _model.Shown))
        {
            _list.ItemsSource = _model.Shown;
            _list.SelectedItem = _model.Selected is { } key ? _model.Shown.FirstOrDefault(item => item.Table == key.Table && item.Id == key.Id) : null;
        }

        if (!string.Equals(_search.Text ?? string.Empty, _model.Query, StringComparison.Ordinal))
        {
            _search.Text = _model.Query;
        }

        _changedOnly.IsChecked = _model.ChangedOnly;
        if (!string.Equals(_lookSearch.Text ?? string.Empty, _model.LookQuery, StringComparison.Ordinal))
        {
            _lookSearch.Text = _model.LookQuery;
        }

        _syncing = false;
        _count.Text = Loc.F(Str.ItemEdCount, _model.Matches.Count, _model.Total) + (_model.Truncated ? " " + Loc.F(Str.ItemEdShownLimit, ItemsModel.ShownLimit) : string.Empty);
        var item = _model.SelectedItem;
        _selectedLine.Text = item is null ? Loc.T(Str.EquipPick) : $"{item.Id}  {item.Name}" + (item.IsClone ? "  [" + Loc.T(Str.ItemEdCloneBadge) + "]" : string.Empty);
        _notGear.Text = item is not null && !_model.SelectedIsWearable ? Loc.T(Str.EquipNotGear) : string.Empty;
        _notGear.IsVisible = _notGear.Text.Length > 0;
        BuildGroups();
        Refresh();
        ShowChoices();
        ShowWearers();
        ShowCompanions();
        _clone.IsEnabled = _model.CanClone;
        _deleteClone.IsEnabled = _model.CanDeleteClone;
        _deleteClone.IsVisible = _model.CanDeleteClone;
        _revertItem.IsEnabled = _model.CanRevertItem;
        _items.IsEnabled = item is not null;
        _fashion.IsEnabled = item is not null && _model.SelectedIsWearable && _openFashion is not null;
        _undo.IsEnabled = _model.CanUndo;
        _redo.IsEnabled = _model.CanRedo;
        _revertAll.IsEnabled = _model.CanRevertAll;
        _pack.Sync();
        _diff.Text = _model.DiffLines.Count == 0 ? Loc.T(Str.SkillEdDiffNone) : string.Join('\n', _model.DiffLines.Take(200));
        PackCardsView.Show(_note, BannerKind.Warning, _model.NoteText);
        PackCardsView.Show(_issues, BannerKind.Warning, _model.IssueText);
        ShowUsage();
        ShowPreviewState();
    }

    private void ShowPreviewState()
    {
        var was = _syncing;
        _syncing = true;
        var preview = _model.Preview;
        var look = _model.Look;
        var types = look is { CharacterTypes: not 0 } ? EquipmentFields.WearerTypes(look.CharacterTypes) : [.. Enumerable.Range(1, EquipmentFields.CharacterTypes)];
        var shown = types.Select(type => new CharacterChoice(type, ItemsModel.JobLabel(type))).ToList();
        if (_character.ItemsSource is not IReadOnlyList<CharacterChoice> current || !current.SequenceEqual(shown))
        {
            _character.ItemsSource = shown;
        }

        _character.SelectedItem = shown.FirstOrDefault(choice => choice.Type == preview.CharacterType);
        _previewNote.Text = preview.Note switch
        {
            PreviewNote.NoClient => Loc.T(Str.EquipPreviewNoClient),
            PreviewNote.NoBody => Loc.T(Str.EquipPreviewNoBody),
            PreviewNote.NoLook => Loc.T(Str.EquipPreviewNoLook),
            PreviewNote.Failed => Loc.T(Str.EquipPreviewFailed),
            PreviewNote.Drawing => Loc.T(Str.LoadGateDrawing),
            _ => string.Empty,
        };
        _syncing = was;
    }

    private void ShowChoices()
    {
        if (ReferenceEquals(_shownChoices, _model.LookChoices))
        {
            return;
        }

        _shownChoices = _model.LookChoices;
        var was = _syncing;
        _syncing = true;
        _lookList.ItemsSource = _model.LookChoices;
        _lookList.SelectedItem = null;
        _useLook.IsEnabled = false;
        _syncing = was;
        _lookNone.Text = _model.SelectedIsWearable && _model.LookChoices.Count == 0 ? Loc.T(Str.EquipBorrowNone) : string.Empty;
        _model.TryLook(null);
    }

    private void ShowWearers()
    {
        var was = _syncing;
        _syncing = true;
        var has = _model.Look is not null;
        var everyone = _model.Everyone;
        _everyone.IsEnabled = has;
        _everyone.IsChecked = has && everyone;
        for (var index = 0; index < _wearerBoxes.Count; index++)
        {
            _wearerBoxes[index].IsEnabled = has && !everyone;
            _wearerBoxes[index].IsChecked = has && _model.Wears(index + 1);
        }

        _syncing = was;
    }

    public Button AddElementButton => _addElement;

    public Button RemoveElementButton => _removeElement;

    public IReadOnlyDictionary<(string Table, int Id, string Field), TextBox> CompanionBoxes => _companions.ToDictionary(pair => pair.Key, pair => pair.Value.Box);

    private void ShowCompanions()
    {
        var gear = _model.Selected is not null && _model.SelectedIsWearable;
        var sets = gear ? _model.Sets : [];
        var stamp = string.Join('|', gear ? "g" : "n", _model.Selected, string.Join(';', sets.Select(set => set.Table + set.Id.ToString(CultureInfo.InvariantCulture) + ":" + string.Join(',', set.Members))), gear && _model.HasAttributes, gear && _model.CanRemoveAttributes, _model.Session is null ? 0 : _model.Session.GetHashCode());
        if (!string.Equals(stamp, _companionStamp, StringComparison.Ordinal))
        {
            _companionStamp = stamp;
            BuildCompanions(gear, sets);
        }

        var was = _syncing;
        _syncing = true;
        foreach (var ((table, id, field), parts) in _companions)
        {
            SetText(parts.Box, _model.CompanionValue(table, id, field));
            var changed = _model.CompanionChanged(table, id, field);
            parts.Box.Foreground = changed ? Tokens.Accent : Tokens.TextPrimary;
            parts.Original.Text = changed ? _model.CompanionOriginal(table, id, field) : string.Empty;
            parts.Reset.IsVisible = changed;
        }

        foreach (var (table, id, line) in _setLines)
        {
            if (sets.FirstOrDefault(set => set.Table == table && set.Id == id) is { } set)
            {
                var members = string.Join(", ", set.Members.Select(member => _model.MemberName(member) is { Length: > 0 } name ? name + " #" + member.ToString(CultureInfo.InvariantCulture) : "#" + member.ToString(CultureInfo.InvariantCulture)));
                line.Text = Loc.F(Str.EquipSetLine, set.Name, set.Id.ToString(CultureInfo.InvariantCulture), members);
            }
        }

        _syncing = was;
        _addElement.IsEnabled = !_model.Flow.Busy;
        _removeElement.IsEnabled = _model.CanRemoveAttributes;
    }

    private void BuildCompanions(bool gear, IReadOnlyList<EquipSetInfo> sets)
    {
        _sets.Children.Clear();
        _elements.Children.Clear();
        _companions.Clear();
        _setLines.Clear();
        if (!gear)
        {
            return;
        }

        if (sets.Count == 0)
        {
            _sets.Children.Add(new TextBlock { Text = Loc.T(Str.EquipSetNone), Foreground = Tokens.TextMuted });
        }

        foreach (var set in sets)
        {
            var line = new TextBlock { TextWrapping = TextWrapping.Wrap, FontWeight = FontWeight.SemiBold };
            _setLines.Add((set.Table, set.Id, line));
            _sets.Children.Add(line);
            if (set.Table != ItemNames.SetTable)
            {
                _sets.Children.Add(new TextBlock { Text = Loc.T(Str.EquipSetReadOnly), Foreground = Tokens.TextMuted, FontSize = Tokens.FontSizeCaption, TextWrapping = TextWrapping.Wrap });
                continue;
            }

            var fields = new List<(string Field, string Label)> { (ItemEditorSession.NameField, Loc.F(Str.EquipFieldLabel, Loc.T(Str.EquipSetName), ItemEditorSession.NameField)) };
            fields.AddRange(_model.SetMemberFields.Select((field, index) => (field, Loc.F(Str.EquipFieldLabel, Loc.F(Str.EquipSetPiece, index + 1), field))));
            fields.AddRange(_model.SetBonusFields.Select(field => (field, Label(field))));
            _sets.Children.Add(CompanionGrid(set.Table, set.Id, fields));
        }

        if (_model.HasAttributes)
        {
            _elements.Children.Add(CompanionGrid(ItemNames.AttributeTable, _model.Selected!.Id, [.. _model.AttributeFields.Select(field => (field, field))]));
            if (_model.CanRemoveAttributes)
            {
                _elements.Children.Add(_removeElement);
            }
        }
        else
        {
            _elements.Children.Add(new TextBlock { Text = Loc.T(Str.EquipElementNone), Foreground = Tokens.TextMuted });
            _elements.Children.Add(_addElement);
        }
    }

    private Grid CompanionGrid(string table, int id, IReadOnlyList<(string Field, string Label)> fields)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("300,200,220,Auto") };
        var row = 0;
        foreach (var (field, label) in fields)
        {
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            Place(grid, new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, FontSize = Tokens.FontSizeCaption }, 0, row);
            var original = new TextBlock { Foreground = Tokens.TextMuted, VerticalAlignment = VerticalAlignment.Center, FontSize = Tokens.FontSizeCaption, TextTrimming = TextTrimming.CharacterEllipsis };
            Place(grid, original, 1, row);
            var box = new TextBox { MinHeight = 0, Height = GameSkin.ControlHeight, Padding = new Thickness(5, 2), FontSize = Tokens.FontSizeCaption, Width = 210 };
            var name = field;
            box.LostFocus += (_, _) => CommitCompanion(table, id, name, box);
            box.KeyDown += (_, e) =>
            {
                if (e.Key == Key.Enter)
                {
                    CommitCompanion(table, id, name, box);
                }
            };
            Place(grid, box, 2, row);
            var reset = PageParts.Action(Loc.T(Str.ItemEdReset));
            reset.Click += (_, _) => _model.RevertCompanion(table, id, name);
            Place(grid, reset, 3, row);
            _companions[(table, id, name)] = (box, original, reset);
            row++;
        }

        return grid;
    }

    private void CommitCompanion(string table, int id, string field, TextBox box)
    {
        if (_syncing)
        {
            return;
        }

        var text = box.Text ?? string.Empty;
        if (string.Equals(text, _model.CompanionValue(table, id, field), StringComparison.Ordinal))
        {
            return;
        }

        if (!_model.EditCompanion(table, id, field, text))
        {
            ShowCompanions();
        }
    }

    private void BuildGroups()
    {
        var key = _model.Selected;
        if (key == _builtFor && ReferenceEquals(_builtSession, _model.Session))
        {
            return;
        }

        if (!ReferenceEquals(_builtSession, _model.Session))
        {
            _builtGroups.Clear();
            _groups.Children.Clear();
        }

        _builtFor = key;
        _builtSession = _model.Session;
        foreach (var shown in _builtGroups.Values)
        {
            foreach (var card in shown.Cards)
            {
                card.IsVisible = false;
            }
        }

        if (key is null || !_model.SelectedIsWearable)
        {
            _boxes = new Dictionary<string, TextBox>(StringComparer.Ordinal);
            _marks = new Dictionary<string, (TextBlock Original, Button Reset)>(StringComparer.Ordinal);
            _readOnly = [];
            return;
        }

        if (!_builtGroups.TryGetValue(key.Table, out var built))
        {
            built = CreateGroups();
            _builtGroups[key.Table] = built;
            _groups.Children.AddRange(built.Cards);
        }

        _boxes = built.Boxes;
        _marks = built.Marks;
        _readOnly = built.ReadOnly;
        foreach (var card in built.Cards)
        {
            card.IsVisible = true;
        }
    }

    private GroupCards CreateGroups()
    {
        var boxes = new Dictionary<string, TextBox>(StringComparer.Ordinal);
        var marks = new Dictionary<string, (TextBlock Original, Button Reset)>(StringComparer.Ordinal);
        var readOnly = new List<(string Field, TextBlock Cell)>();
        var cards = new List<Control>();
        foreach (var group in _model.Groups)
        {
            var fields = group.Fields.Where(field => field != EquipmentFields.WearersField).ToList();
            if (fields.Count == 0)
            {
                continue;
            }

            var title = group.Key switch
            {
                EquipmentFields.WearGroup => Str.EquipGroupWear,
                EquipmentFields.StatsGroup => Str.EquipGroupStats,
                EquipmentFields.UpgradeGroup => Str.EquipGroupUpgrade,
                EquipmentFields.LookGroup => Str.EquipGroupLook,
                EquipmentFields.RulesGroup => Str.EquipGroupRules,
                _ => Str.EquipGroupOther,
            };
            cards.Add(PageParts.Card(Loc.T(title), null, FieldGrid(fields, boxes, marks, readOnly)));
        }

        return new GroupCards(cards, boxes, marks, readOnly);
    }

    private sealed record GroupCards(List<Control> Cards, Dictionary<string, TextBox> Boxes, Dictionary<string, (TextBlock Original, Button Reset)> Marks, List<(string Field, TextBlock Cell)> ReadOnly);

    private Grid FieldGrid(IReadOnlyList<string> fields, Dictionary<string, TextBox> boxes, Dictionary<string, (TextBlock Original, Button Reset)> marks, List<(string Field, TextBlock Cell)> readOnly)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("300,200,220,Auto") };
        grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        Place(grid, new TextBlock { Text = Loc.T(Str.ItemEdColumnField), FontWeight = FontWeight.SemiBold, Foreground = Tokens.TextMuted }, 0, 0);
        Place(grid, new TextBlock { Text = Loc.T(Str.ItemEdColumnOriginal), FontWeight = FontWeight.SemiBold, Foreground = Tokens.TextMuted }, 1, 0);
        Place(grid, new TextBlock { Text = Loc.T(Str.ItemEdColumnValue), FontWeight = FontWeight.SemiBold, Foreground = Tokens.TextMuted }, 2, 0);
        var row = 1;
        foreach (var column in _model.Columns.Where(column => fields.Contains(column.Name, StringComparer.Ordinal)).OrderBy(column => fields.ToList().IndexOf(column.Name)))
        {
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            Place(grid, new TextBlock { Text = Label(column.Name), VerticalAlignment = VerticalAlignment.Center, FontSize = Tokens.FontSizeCaption }, 0, row);
            var original = new TextBlock { Foreground = Tokens.TextMuted, VerticalAlignment = VerticalAlignment.Center, FontSize = Tokens.FontSizeCaption, TextTrimming = TextTrimming.CharacterEllipsis };
            Place(grid, original, 1, row);
            if (column.Writable)
            {
                var field = column.Name;
                var box = new TextBox { MinHeight = 0, Height = GameSkin.ControlHeight, Padding = new Thickness(5, 2), FontSize = Tokens.FontSizeCaption, Width = 210 };
                Wire(box, field);
                boxes[field] = box;
                Place(grid, box, 2, row);
                var reset = PageParts.Action(Loc.T(Str.ItemEdReset));
                reset.Click += (_, _) => _model.RevertCell(field);
                Place(grid, reset, 3, row);
                marks[field] = (original, reset);
            }
            else
            {
                var shown = new TextBlock { VerticalAlignment = VerticalAlignment.Center, FontSize = Tokens.FontSizeCaption };
                Place(grid, shown, 2, row);
                readOnly.Add((column.Name, shown));
            }

            row++;
        }

        return grid;
    }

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
        foreach (var (field, box) in _boxes)
        {
            SetText(box, _model.Value(field));
            var changed = _model.IsChanged(field);
            box.Foreground = changed ? Tokens.Accent : Tokens.TextPrimary;
            var mark = _marks[field];
            mark.Original.Text = changed ? _model.Original(field) : string.Empty;
            mark.Reset.IsVisible = changed;
        }

        foreach (var (field, cell) in _readOnly)
        {
            cell.Text = _model.Original(field);
        }

        _syncing = was;
        _ = _model.ShowDescPreview();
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
        var stamp = HashCode.Combine(_model.Selected, _model.UsageReady, _model.Usage.Count);
        if (stamp == _usageStamp)
        {
            return;
        }

        _usageStamp = stamp;
        ItemUsageLines.Fill(_usage, _model);
    }

    private sealed record CharacterChoice(int Type, string Label)
    {
        public override string ToString() => Label;
    }
}
