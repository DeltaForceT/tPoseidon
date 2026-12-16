using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using tPoseidon.Core.LibConfig;

namespace tPoseidon.Panel;

public sealed class SetsSectionView : StackPanel
{
    private readonly SetsModel _model;
    private readonly PackCardsView _pack;
    private readonly TextBox _search = GmKit.Box(Loc.T(Str.SetEdSearchHint), 260);
    private readonly ComboBox _table = new() { Height = GameSkin.ControlHeight + 5, MinHeight = 0, Width = 220 };
    private readonly TextBox _itemFilter = GmKit.Box(Loc.T(Str.RecipeEdItemFilterHint), 110);
    private readonly CheckBox _changedOnly = new() { Content = Loc.T(Str.SetEdChangedOnly) };
    private readonly TextBlock _count = new() { Foreground = Tokens.TextMuted, FontSize = Tokens.FontSizeCaption };
    private readonly ListBox _list = new() { Height = 300, FontSize = Tokens.FontSizeCaption };
    private readonly Banner _issues = new();
    private readonly Banner _external = new();
    private readonly Banner _steps = new();
    private readonly TextBlock _selectedLine = new() { FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
    private readonly Button _clone = PageParts.Action(Loc.T(Str.SetEdClone), primary: true);
    private readonly Button _deleteClone = PageParts.Action(Loc.T(Str.SetEdDeleteClone));
    private readonly Button _revertSet = PageParts.Action(Loc.T(Str.SetEdRevertSet));
    private readonly Button _addMember = PageParts.Action(Loc.T(Str.SetEdAddMember));
    private readonly Button _undo = PageParts.Action(Loc.T(Str.SkillEdUndo));
    private readonly Button _redo = PageParts.Action(Loc.T(Str.SkillEdRedo));
    private readonly Button _revertAll = PageParts.Action(Loc.T(Str.SkillEdRevertAll));
    private readonly StackPanel _details = new() { Spacing = 8 };
    private readonly StackPanel _members = new() { Spacing = 6 };
    private readonly StackPanel _bonuses = new() { Spacing = 8 };
    private readonly GmPictureSlot _previewSlot;
    private readonly TextBlock _previewTitle = new() { FontWeight = FontWeight.Bold, FontSize = Tokens.FontSizeBody + 2, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _previewLines = new() { FontSize = Tokens.FontSizeCaption, TextWrapping = TextWrapping.Wrap };
    private readonly Border _pickCard;
    private readonly TextBlock _pickFor = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBox _pickSearch = GmKit.Box(Loc.T(Str.RecipeEdPickSearchHint), 300);
    private readonly ListBox _pickList = new() { Height = 220, FontSize = Tokens.FontSizeCaption };
    private readonly Button _pickUse = PageParts.Action(Loc.T(Str.RecipeEdPickUse), primary: true);
    private readonly Button _pickCancel = PageParts.Action(Loc.T(Str.RecipeEdPickCancel));
    private readonly ComboBox _bulkField = new() { Height = GameSkin.ControlHeight + 5, MinHeight = 0, Width = 240 };
    private readonly ComboBox _bulkMode = new() { Height = GameSkin.ControlHeight + 5, MinHeight = 0, Width = 220 };
    private readonly TextBox _bulkAmount = GmKit.Box(Loc.T(Str.MonsterEdBulkAmount), 120);
    private readonly Button _bulkApply = PageParts.Action(Loc.T(Str.SetEdBulkApply), primary: true);
    private readonly TextBlock _bulkInfo = new() { Foreground = Tokens.TextMuted, FontSize = Tokens.FontSizeCaption, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _diff = new() { FontSize = Tokens.FontSizeCaption, TextWrapping = TextWrapping.Wrap };
    private readonly Dictionary<string, TextBox> _boxes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, TextBox> _textBoxes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, TextBox> _slotBoxes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Button> _pickButtons = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Button> _removeButtons = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Button> _openButtons = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (TextBlock Original, Button Reset)> _marks = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (GmPictureSlot Slot, TextBlock Name, Button Reset)> _slotViews = new(StringComparer.Ordinal);
    private SetRef? _builtFor;
    private ItemEditorSession? _builtSession;
    private int _pickStamp = -1;
    private int _bulkStamp = -1;
    private bool _syncing;

    public SetsSectionView(SetsModel model)
    {
        _model = model ?? throw new ArgumentNullException(nameof(model));
        _pack = new PackCardsView(model.Flow, () => model.IsLoaded, async id => await model.Flow.RestoreAsync(id).ConfigureAwait(true));
        _previewSlot = new GmPictureSlot(() => _model.Art, 64, 2);
        Spacing = 12;
        _list.ItemTemplate = new FuncDataTemplate<SetListItem>((item, _) => Row(item));
        _pickList.ItemTemplate = new FuncDataTemplate<ItemListItem>((item, _) => RowViewKit.PickRow(item, () => _model.Art));
        _table.ItemsSource = new[] { Loc.T(Str.SetEdTableAll), SetsModel.TableLabel(ItemNames.SetTable), SetsModel.TableLabel(ItemNames.FashionSetTable) };
        _table.SelectedIndex = 0;
        _table.SelectionChanged += (_, _) =>
        {
            if (!_syncing && _table.SelectedIndex >= 0)
            {
                _model.TableFilter = _table.SelectedIndex switch { 1 => ItemNames.SetTable, 2 => ItemNames.FashionSetTable, _ => null };
            }
        };
        _search.TextChanged += (_, _) =>
        {
            if (!_syncing)
            {
                _model.Query = _search.Text ?? string.Empty;
            }
        };
        _itemFilter.TextChanged += (_, _) =>
        {
            if (!_syncing)
            {
                _model.ItemFilter = RowViewKit.ParseNumber(_itemFilter.Text);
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
            if (!_syncing && _list.SelectedItem is SetListItem item)
            {
                _model.Select(item.Ref);
            }
        };
        _pickSearch.TextChanged += (_, _) =>
        {
            if (!_syncing)
            {
                _model.PickQuery = _pickSearch.Text ?? string.Empty;
            }
        };
        _pickUse.Click += (_, _) =>
        {
            if (_pickList.SelectedItem is ItemListItem chosen)
            {
                _model.Choose(chosen.Id);
            }
        };
        _pickList.DoubleTapped += (_, _) =>
        {
            if (_pickList.SelectedItem is ItemListItem chosen)
            {
                _model.Choose(chosen.Id);
            }
        };
        _pickCancel.Click += (_, _) => _model.CancelPick();
        _addMember.Click += (_, _) => _model.BeginPick(string.Empty);
        _clone.Click += (_, _) => _model.CloneSelected();
        _deleteClone.Click += (_, _) => _model.DeleteSelectedClone();
        _revertSet.Click += (_, _) => _model.RevertSet();
        _undo.Click += (_, _) => _model.Undo();
        _redo.Click += (_, _) => _model.Redo();
        _revertAll.Click += (_, _) => _model.RevertAll();
        _bulkMode.ItemsSource = new[] { BulkMode.Percent, BulkMode.Add, BulkMode.Set }.Select(BulkLabels.Mode).ToList();
        _bulkMode.SelectedIndex = 0;
        _bulkApply.Click += (_, _) => ApplyBulk();
        var finder = RowViewKit.Row(_search, _table, _itemFilter, _changedOnly);
        var actions = RowViewKit.Row(_clone, _deleteClone, _revertSet, _addMember);
        var edits = RowViewKit.Row(_undo, _redo, _revertAll);
        var bulk = RowViewKit.Row(_bulkField, _bulkMode, _bulkAmount, _bulkApply);
        var preview = RowViewKit.Row(_previewSlot, new StackPanel { Spacing = 4, Children = { _previewTitle, _previewLines } });
        preview.Spacing = 14;
        _pickCard = PageParts.Card(Loc.T(Str.RecipeEdPickCard), Loc.T(Str.RecipeEdPickNote), _pickFor, RowViewKit.Row(_pickSearch, _pickUse, _pickCancel), _pickList);
        Children.Add(PageParts.Card(Loc.T(Str.GameDataSets), Loc.T(Str.SetEdIntro), finder, _list, _count));
        Children.Add(_selectedLine);
        Children.Add(actions);
        Children.Add(_issues);
        Children.Add(_external);
        Children.Add(_steps);
        Children.Add(PageParts.Card(Loc.T(Str.SetEdPreviewCard), Loc.T(Str.SetEdPreviewNote), preview));
        Children.Add(PageParts.Card(Loc.T(Str.SetEdDetailsCard), null, _details));
        Children.Add(PageParts.Card(Loc.T(Str.SetEdMembersCard), Loc.T(Str.SetEdMembersNote), _members));
        Children.Add(_pickCard);
        Children.Add(PageParts.Card(Loc.T(Str.SetEdBonusCard), Loc.T(Str.SetEdBonusNote), _bonuses));
        Children.Add(PageParts.Card(Loc.T(Str.SetEdBulkCard), Loc.T(Str.SetEdBulkNote), bulk, _bulkInfo));
        Children.Add(edits);
        Children.Add(_pack);
        Children.Add(PageParts.Card(Loc.T(Str.SkillEdDiffCard), null, _diff));
        _model.Changed += () => RowViewKit.OnUi(Sync);
        Sync();
    }

    public PackCardsView Pack => _pack;

    public TextBox Search => _search;

    public ListBox List => _list;

    public ComboBox TableChoice => _table;

    public TextBox ItemFilter => _itemFilter;

    public CheckBox ChangedOnly => _changedOnly;

    public Button CloneButton => _clone;

    public Button DeleteCloneButton => _deleteClone;

    public Button RevertSetButton => _revertSet;

    public Button AddMemberButton => _addMember;

    public Button BulkApplyButton => _bulkApply;

    public ComboBox BulkField => _bulkField;

    public ComboBox BulkModeChoice => _bulkMode;

    public TextBox BulkAmount => _bulkAmount;

    public TextBlock BulkInfo => _bulkInfo;

    public Banner IssuesBanner => _issues;

    public Banner ExternalBanner => _external;

    public Banner StepsBanner => _steps;

    public TextBlock DiffLine => _diff;

    public TextBlock PreviewTitle => _previewTitle;

    public TextBlock PreviewLines => _previewLines;

    public TextBlock SelectedLine => _selectedLine;

    public Border PickCard => _pickCard;

    public ListBox PickList => _pickList;

    public TextBox PickSearch => _pickSearch;

    public Button PickUse => _pickUse;

    public IReadOnlyDictionary<string, TextBox> FieldBoxes => _boxes;

    public IReadOnlyDictionary<string, TextBox> TextBoxes => _textBoxes;

    public IReadOnlyDictionary<string, TextBox> SlotBoxes => _slotBoxes;

    public IReadOnlyDictionary<string, Button> PickButtons => _pickButtons;

    public IReadOnlyDictionary<string, Button> RemoveButtons => _removeButtons;

    public IReadOnlyDictionary<string, Button> OpenButtons => _openButtons;

    public IReadOnlyDictionary<string, string> SlotNames => _slotViews.ToDictionary(pair => pair.Key, pair => pair.Value.Name.Text ?? string.Empty, StringComparer.Ordinal);

    private Grid Row(SetListItem? item)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("40,70,*,*,200,110") };
        if (item is null)
        {
            return grid;
        }

        var lead = item.Members.Count > 0 ? _model.ItemInfo(item.Members[0]) : null;
        var slot = new GmPictureSlot(() => _model.Art, 32, 1, lead?.Icon);
        var id = new TextBlock { Text = item.Id.ToString(CultureInfo.InvariantCulture), Foreground = Tokens.TextMuted, VerticalAlignment = VerticalAlignment.Center };
        var name = new TextBlock { Text = (item.IsClone ? "+ " : string.Empty) + (item.Name.Length > 0 ? item.Name : Loc.F(Str.SetEdUnnamed, item.Id)), TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Foreground = item.HasChanges ? Tokens.Accent : Tokens.TextPrimary };
        var members = new TextBlock { Text = _model.MembersText(item), TextTrimming = TextTrimming.CharacterEllipsis, Foreground = Tokens.TextMuted, VerticalAlignment = VerticalAlignment.Center };
        var bonus = new TextBlock { Text = SetsModel.BonusText(item), TextTrimming = TextTrimming.CharacterEllipsis, Foreground = Tokens.TextMuted, VerticalAlignment = VerticalAlignment.Center };
        var table = new TextBlock { Text = SetsModel.TableLabel(item.Table), TextTrimming = TextTrimming.CharacterEllipsis, Foreground = Tokens.TextMuted, VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(id, 1);
        Grid.SetColumn(name, 2);
        Grid.SetColumn(members, 3);
        Grid.SetColumn(bonus, 4);
        Grid.SetColumn(table, 5);
        grid.Children.Add(slot);
        grid.Children.Add(id);
        grid.Children.Add(name);
        grid.Children.Add(members);
        grid.Children.Add(bonus);
        grid.Children.Add(table);
        return grid;
    }

    private void Commit(string field, string text)
    {
        if (_syncing || _model.Selected is null || string.Equals(text, _model.Value(field), StringComparison.Ordinal))
        {
            return;
        }

        if (!_model.Edit(field, text))
        {
            Refresh();
        }
    }

    private void ApplyBulk()
    {
        if (_bulkField.SelectedItem is not string label || _bulkMode.SelectedIndex < 0)
        {
            return;
        }

        var field = _model.BulkFields.FirstOrDefault(candidate => SetsModel.BonusLabel(candidate) == label);
        if (field is not null)
        {
            _model.Bulk(field, (BulkMode)_bulkMode.SelectedIndex, _bulkAmount.Text ?? string.Empty);
        }
    }

    private void Sync()
    {
        _syncing = true;
        if (!ReferenceEquals(_list.ItemsSource, _model.Shown))
        {
            _list.ItemsSource = _model.Shown;
            _list.SelectedItem = _model.Selected is { } selected ? _model.Shown.FirstOrDefault(item => item.Ref == selected) : null;
        }

        if (!string.Equals(_search.Text ?? string.Empty, _model.Query, StringComparison.Ordinal))
        {
            _search.Text = _model.Query;
        }

        _table.SelectedIndex = _model.TableFilter switch { ItemNames.SetTable => 1, ItemNames.FashionSetTable => 2, _ => 0 };
        var bulkLabels = _model.BulkFields.Select(SetsModel.BonusLabel).ToList();
        var bulkStamp = string.Join('|', bulkLabels).GetHashCode(StringComparison.Ordinal);
        if (bulkStamp != _bulkStamp)
        {
            var kept = _bulkField.SelectedItem as string;
            _bulkStamp = bulkStamp;
            _bulkField.ItemsSource = bulkLabels;
            _bulkField.SelectedIndex = bulkLabels.Count == 0 ? -1 : Math.Max(0, kept is null ? bulkLabels.IndexOf("AP") : bulkLabels.IndexOf(kept));
        }

        _changedOnly.IsChecked = _model.ChangedOnly;
        _syncing = false;
        _count.Text = Loc.F(Str.SetEdCount, _model.Matches.Count, _model.Total) + (_model.Truncated ? " " + Loc.F(Str.ItemEdShownLimit, SetsModel.ShownLimit) : string.Empty);
        var item = _model.SelectedItem;
        _selectedLine.Text = item is null ? Loc.T(Str.SetEdPick) : $"{item.Id}  {(item.Name.Length > 0 ? item.Name : Loc.F(Str.SetEdUnnamed, item.Id))}  ({SetsModel.TableLabel(item.Table)})" + (item.IsClone ? "  [" + Loc.T(Str.SetEdCloneBadge) + "]" : string.Empty);
        BuildFields();
        Refresh();
        ShowPicker();
        _clone.IsEnabled = _model.CanClone;
        _deleteClone.IsEnabled = _model.CanDeleteClone;
        _deleteClone.IsVisible = _model.CanDeleteClone;
        _revertSet.IsEnabled = _model.CanRevertSet;
        _addMember.IsEnabled = _model.Selected is not null && !_model.SelectedIsExternal && _model.Members.Any(member => member.ItemId == 0);
        _undo.IsEnabled = _model.CanUndo;
        _redo.IsEnabled = _model.CanRedo;
        _revertAll.IsEnabled = _model.CanRevertAll;
        _bulkApply.IsEnabled = !_model.Flow.Busy && _model.Matches.Count > 0 && _bulkField.SelectedItem is not null;
        _bulkInfo.Text = (_model.Matches.Count == 0 ? Loc.T(Str.SetEdBulkNone) : Loc.F(Str.SetEdBulkScope, _model.Matches.Count(match => !match.IsExternal))) + (_model.BulkText.Length > 0 ? "  " + _model.BulkText : string.Empty);
        _pack.Sync();
        _diff.Text = _model.DiffLines.Count == 0 ? Loc.T(Str.SkillEdDiffNone) : string.Join('\n', _model.DiffLines.Take(200));
        PackCardsView.Show(_issues, BannerKind.Warning, _model.IssueText);
        PackCardsView.Show(_external, BannerKind.Info, _model.SelectedIsExternal ? Loc.T(Str.SetEdFromPack) : string.Empty);
        PackCardsView.Show(_steps, BannerKind.Info, item is { HasBonuses: true } ? Loc.F(Str.SetEdStepsNote, item.Members.Count) : item is null ? string.Empty : Loc.T(Str.SetEdFashionNote));
    }

    private void ShowPicker()
    {
        var active = _model.Picking;
        _pickCard.IsVisible = active;
        if (!active)
        {
            _pickStamp = -1;
            return;
        }

        _pickFor.Text = _model.PickField.Length == 0 ? Loc.T(Str.SetEdPickingNew) : Loc.F(Str.RecipeEdPickingFor, _model.PickField);
        var stamp = HashCode.Combine(_model.PickResults.Count, _model.PickResults.Count > 0 ? _model.PickResults[0].Id : 0, _model.PickField);
        if (stamp != _pickStamp)
        {
            _pickStamp = stamp;
            _pickList.ItemsSource = _model.PickResults;
        }

        _syncing = true;
        if (!string.Equals(_pickSearch.Text ?? string.Empty, _model.PickQuery, StringComparison.Ordinal))
        {
            _pickSearch.Text = _model.PickQuery;
        }

        _syncing = false;
    }

    private void BuildFields()
    {
        var key = _model.Selected;
        if (key == _builtFor && ReferenceEquals(_builtSession, _model.Session))
        {
            return;
        }

        _builtFor = key;
        _builtSession = _model.Session;
        _boxes.Clear();
        _marks.Clear();
        _textBoxes.Clear();
        _slotBoxes.Clear();
        _pickButtons.Clear();
        _removeButtons.Clear();
        _openButtons.Clear();
        _slotViews.Clear();
        _details.Children.Clear();
        _members.Children.Clear();
        _bonuses.Children.Clear();
        if (key is null)
        {
            return;
        }

        foreach (var field in _model.TextFields)
        {
            _details.Children.Add(new TextBlock { Text = field == ItemEditorSession.NameField ? Loc.T(Str.ItemEdNameLabel) : field, Foreground = Tokens.TextMuted });
            var box = new TextBox { MinHeight = 0, Height = GameSkin.ControlHeight, Width = 420, Padding = new Thickness(5, 2) };
            var name = field;
            RowViewKit.Wire(box, text => Commit(name, text));
            _textBoxes[field] = box;
            _details.Children.Add(box);
        }

        foreach (var member in _model.Members)
        {
            _members.Children.Add(MemberLine(member.Field));
        }

        var bonusFields = _model.BonusFields;
        if (bonusFields.Count == 0)
        {
            return;
        }

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("160,200,200,Auto") };
        grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        RowViewKit.Place(grid, new TextBlock { Text = Loc.T(Str.ItemEdColumnField), FontWeight = FontWeight.SemiBold, Foreground = Tokens.TextMuted }, 0, 0);
        RowViewKit.Place(grid, new TextBlock { Text = Loc.T(Str.ItemEdColumnOriginal), FontWeight = FontWeight.SemiBold, Foreground = Tokens.TextMuted }, 1, 0);
        RowViewKit.Place(grid, new TextBlock { Text = Loc.T(Str.ItemEdColumnValue), FontWeight = FontWeight.SemiBold, Foreground = Tokens.TextMuted }, 2, 0);
        var row = 1;
        foreach (var field in bonusFields)
        {
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            RowViewKit.Place(grid, new TextBlock { Text = SetsModel.BonusLabel(field), VerticalAlignment = VerticalAlignment.Center, FontSize = Tokens.FontSizeCaption }, 0, row);
            var original = new TextBlock { Foreground = Tokens.TextMuted, VerticalAlignment = VerticalAlignment.Center, FontSize = Tokens.FontSizeCaption };
            RowViewKit.Place(grid, original, 1, row);
            var box = RowViewKit.FieldBox(180);
            var name = field;
            RowViewKit.Wire(box, text => Commit(name, text));
            _boxes[field] = box;
            RowViewKit.Place(grid, box, 2, row);
            var reset = PageParts.Action(Loc.T(Str.ItemEdReset));
            reset.Click += (_, _) => _model.RevertCell(name);
            RowViewKit.Place(grid, reset, 3, row);
            _marks[field] = (original, reset);
            row++;
        }

        _bonuses.Children.Add(grid);
    }

    private Grid MemberLine(string field)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("40,90,*,Auto,Auto,Auto,Auto") };
        var picture = new GmPictureSlot(() => _model.Art, 32, 1);
        var idBox = RowViewKit.FieldBox(80);
        var name = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, FontSize = Tokens.FontSizeCaption, Margin = new Thickness(6, 0) };
        RowViewKit.Wire(idBox, text => Commit(field, text));
        _slotBoxes[field] = idBox;
        RowViewKit.Place(grid, picture, 0, 0);
        RowViewKit.Place(grid, idBox, 1, 0);
        RowViewKit.Place(grid, name, 2, 0);
        var pick = PageParts.Action(Loc.T(Str.RecipeEdPickItem));
        pick.Click += (_, _) => _model.BeginPick(field);
        _pickButtons[field] = pick;
        RowViewKit.Place(grid, pick, 3, 0);
        var remove = PageParts.Action(Loc.T(Str.SetEdRemoveMember));
        remove.Click += (_, _) => _model.Remove(field);
        _removeButtons[field] = remove;
        RowViewKit.Place(grid, remove, 4, 0);
        var open = PageParts.Action(Loc.T(Str.MonsterEdOpenItem));
        open.Click += (_, _) => _model.OpenItem(_model.ItemValue(field));
        _openButtons[field] = open;
        RowViewKit.Place(grid, open, 5, 0);
        var reset = PageParts.Action(Loc.T(Str.ItemEdReset));
        reset.Click += (_, _) => _model.RevertCell(field);
        RowViewKit.Place(grid, reset, 6, 0);
        _slotViews[field] = (picture, name, reset);
        return grid;
    }

    private void Refresh()
    {
        var was = _syncing;
        _syncing = true;
        var locked = _model.SelectedIsExternal;
        foreach (var (field, box) in _textBoxes)
        {
            box.IsEnabled = _model.Selected is not null && !locked;
            RowViewKit.SetText(box, _model.Value(field));
            box.Foreground = _model.IsChanged(field) ? Tokens.Accent : Tokens.TextPrimary;
        }

        foreach (var (field, box) in _boxes)
        {
            var mark = _marks[field];
            box.IsEnabled = !locked;
            RowViewKit.SetText(box, _model.Value(field));
            var changed = _model.IsChanged(field);
            box.Foreground = changed ? Tokens.Accent : Tokens.TextPrimary;
            mark.Original.Text = _model.Original(field);
            mark.Reset.IsVisible = changed;
        }

        foreach (var (field, view) in _slotViews)
        {
            var box = _slotBoxes[field];
            var itemId = _model.ItemValue(field);
            var info = _model.ItemInfo(itemId);
            box.IsEnabled = !locked;
            RowViewKit.SetText(box, _model.Value(field));
            var changed = _model.IsChanged(field);
            box.Foreground = changed ? Tokens.Accent : Tokens.TextPrimary;
            view.Name.Text = itemId == 0 ? Loc.T(Str.SetEdEmptySlot) : info.Known ? info.Name : Loc.F(Str.RecipeEdUnknownItem, itemId);
            view.Name.Foreground = itemId != 0 && !info.Known ? Tokens.Warning : Tokens.TextMuted;
            view.Slot.Show(info.Icon);
            view.Reset.IsVisible = changed;
            _pickButtons[field].IsEnabled = !locked;
            _removeButtons[field].IsEnabled = !locked && itemId != 0;
            _openButtons[field].IsEnabled = itemId != 0 && info.Known;
        }

        _syncing = was;
        var selected = _model.SelectedItem;
        _previewSlot.Show(selected is { Members.Count: > 0 } ? _model.ItemInfo(selected.Members[0]).Icon : null);
        _previewTitle.Text = selected is null ? string.Empty : $"{(selected.Name.Length > 0 ? selected.Name : Loc.F(Str.SetEdUnnamed, selected.Id))}  #{selected.Id}";
        _previewLines.Text = selected is null ? string.Empty : string.Join('\n', PreviewTexts(selected));
    }

    private IEnumerable<string> PreviewTexts(SetListItem item)
    {
        yield return Loc.F(Str.SetEdPreviewMembers, item.Members.Count == 0 ? Loc.T(Str.SetEdEmptySlot) : string.Join(", ", item.Members.Select(id => _model.ItemInfo(id).Name)));
        if (item.HasBonuses)
        {
            yield return Loc.F(Str.SetEdPreviewBonus, item.Bonuses.Count == 0 ? Loc.T(Str.SetEdNoBonus) : string.Join("  ", item.Bonuses.Select(bonus => SetsModel.BonusLabel(bonus.Field) + " " + bonus.Value)));
        }

        if (item.Effect.Length > 0)
        {
            yield return Loc.F(Str.SetEdPreviewEffect, item.Effect);
        }
    }
}
