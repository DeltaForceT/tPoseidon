using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using tPoseidon.Core.LibConfig;

namespace tPoseidon.Panel;

public sealed class PetsSectionView : StackPanel
{
    private readonly PetsModel _model;
    private readonly PackCardsView _pack;
    private readonly TextBox _search = GmKit.Box(Loc.T(Str.PetEdSearchHint), 260);
    private readonly ComboBox _family = new() { Height = GameSkin.ControlHeight + 5, MinHeight = 0, Width = 220 };
    private readonly TextBox _itemFilter = GmKit.Box(Loc.T(Str.RecipeEdItemFilterHint), 110);
    private readonly CheckBox _changedOnly = new() { Content = Loc.T(Str.PetEdChangedOnly) };
    private readonly TextBlock _count = new() { Foreground = Tokens.TextMuted, FontSize = Tokens.FontSizeCaption };
    private readonly ListBox _list = new() { Height = 300, FontSize = Tokens.FontSizeCaption };
    private readonly Banner _note = new();
    private readonly Banner _issues = new();
    private readonly Banner _external = new();
    private readonly TextBlock _selectedLine = new() { FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
    private readonly Button _cloneFor = PageParts.Action(Loc.T(Str.PetEdCloneFor), primary: true);
    private readonly Button _deleteClone = PageParts.Action(Loc.T(Str.PetEdDeleteClone));
    private readonly Button _revertRow = PageParts.Action(Loc.T(Str.PetEdRevertRow));
    private readonly Button _undo = PageParts.Action(Loc.T(Str.SkillEdUndo));
    private readonly Button _redo = PageParts.Action(Loc.T(Str.SkillEdRedo));
    private readonly Button _revertAll = PageParts.Action(Loc.T(Str.SkillEdRevertAll));
    private readonly StackPanel _items = new() { Spacing = 6 };
    private readonly StackPanel _fields = new() { Spacing = 8 };
    private readonly StackPanel _others = new() { Spacing = 6 };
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
    private readonly Button _bulkApply = PageParts.Action(Loc.T(Str.PetEdBulkApply), primary: true);
    private readonly TextBlock _bulkInfo = new() { Foreground = Tokens.TextMuted, FontSize = Tokens.FontSizeCaption, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _diff = new() { FontSize = Tokens.FontSizeCaption, TextWrapping = TextWrapping.Wrap };
    private readonly Dictionary<string, TextBox> _boxes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, TextBox> _itemBoxes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Button> _pickButtons = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Button> _clearButtons = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Button> _openButtons = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (TextBlock Original, Button Reset)> _marks = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (GmPictureSlot Slot, TextBlock Name, Button Reset)> _itemViews = new(StringComparer.Ordinal);
    private IReadOnlyList<string> _familyLabels = [];
    private RowRef? _builtFor;
    private TableRowSession? _builtSession;
    private int _pickStamp = -1;
    private int _bulkStamp = -1;
    private int _othersStamp = -1;
    private bool _syncing;

    public PetsSectionView(PetsModel model)
    {
        _model = model ?? throw new ArgumentNullException(nameof(model));
        _pack = new PackCardsView(model.Flow, () => model.IsLoaded && model.Session is not null, model.RestoreBackupAsync);
        _previewSlot = new GmPictureSlot(() => _model.Art, 64, 2);
        Spacing = 12;
        _list.ItemTemplate = new FuncDataTemplate<RowListItem>((item, _) => Row(item));
        _pickList.ItemTemplate = new FuncDataTemplate<ItemListItem>((item, _) => RowViewKit.PickRow(item, () => _model.Art));
        _search.TextChanged += (_, _) =>
        {
            if (!_syncing)
            {
                _model.Query = _search.Text ?? string.Empty;
            }
        };
        _family.SelectionChanged += (_, _) =>
        {
            if (!_syncing && _family.SelectedIndex >= 0)
            {
                _model.FamilyFilter = _family.SelectedIndex == 0 ? null : _model.Families[_family.SelectedIndex - 1];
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
            if (!_syncing && _list.SelectedItem is RowListItem item)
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
        _cloneFor.Click += (_, _) => _model.BeginCloneFor();
        _deleteClone.Click += (_, _) => _model.DeleteSelectedClone();
        _revertRow.Click += (_, _) => _model.RevertRow();
        _undo.Click += (_, _) => _model.Undo();
        _redo.Click += (_, _) => _model.Redo();
        _revertAll.Click += (_, _) => _model.RevertAll();
        _bulkMode.ItemsSource = new[] { BulkMode.Percent, BulkMode.Add, BulkMode.Set }.Select(BulkLabels.Mode).ToList();
        _bulkMode.SelectedIndex = 0;
        _bulkApply.Click += (_, _) => ApplyBulk();
        var finder = RowViewKit.Row(_search, _family, _itemFilter, _changedOnly);
        var actions = RowViewKit.Row(_cloneFor, _deleteClone, _revertRow);
        var edits = RowViewKit.Row(_undo, _redo, _revertAll);
        var bulk = RowViewKit.Row(_bulkField, _bulkMode, _bulkAmount, _bulkApply);
        var preview = RowViewKit.Row(_previewSlot, new StackPanel { Spacing = 4, Children = { _previewTitle, _previewLines } });
        preview.Spacing = 14;
        _pickCard = PageParts.Card(Loc.T(Str.RecipeEdPickCard), Loc.T(Str.RecipeEdPickNote), _pickFor, RowViewKit.Row(_pickSearch, _pickUse, _pickCancel), _pickList);
        Children.Add(_note);
        Children.Add(PageParts.Card(Loc.T(Str.GameDataPets), Loc.T(Str.PetEdIntro), finder, _list, _count));
        Children.Add(_selectedLine);
        Children.Add(actions);
        Children.Add(_issues);
        Children.Add(_external);
        Children.Add(PageParts.Card(Loc.T(Str.PetEdPreviewCard), Loc.T(Str.PetEdPreviewNote), preview));
        Children.Add(PageParts.Card(Loc.T(Str.PetEdOthersCard), Loc.T(Str.PetEdOthersNote), _others));
        Children.Add(PageParts.Card(Loc.T(Str.PetEdItemsCard), Loc.T(Str.PetEdItemsNote), _items));
        Children.Add(_pickCard);
        Children.Add(PageParts.Card(Loc.T(Str.PetEdFieldsCard), null, _fields));
        Children.Add(PageParts.Card(Loc.T(Str.PetEdBulkCard), Loc.T(Str.PetEdBulkNote), bulk, _bulkInfo));
        Children.Add(edits);
        Children.Add(_pack);
        Children.Add(PageParts.Card(Loc.T(Str.SkillEdDiffCard), null, _diff));
        _model.Changed += () => RowViewKit.OnUi(Sync);
        Sync();
    }

    public PackCardsView Pack => _pack;

    public TextBox Search => _search;

    public ListBox List => _list;

    public ComboBox Family => _family;

    public TextBox ItemFilter => _itemFilter;

    public CheckBox ChangedOnly => _changedOnly;

    public Button CloneForButton => _cloneFor;

    public Button DeleteCloneButton => _deleteClone;

    public Button RevertRowButton => _revertRow;

    public Button BulkApplyButton => _bulkApply;

    public ComboBox BulkField => _bulkField;

    public ComboBox BulkModeChoice => _bulkMode;

    public TextBox BulkAmount => _bulkAmount;

    public TextBlock BulkInfo => _bulkInfo;

    public Banner NoteBanner => _note;

    public Banner IssuesBanner => _issues;

    public Banner ExternalBanner => _external;

    public TextBlock DiffLine => _diff;

    public TextBlock PreviewTitle => _previewTitle;

    public TextBlock PreviewLines => _previewLines;

    public TextBlock SelectedLine => _selectedLine;

    public Border PickCard => _pickCard;

    public ListBox PickList => _pickList;

    public TextBox PickSearch => _pickSearch;

    public Button PickUse => _pickUse;

    public StackPanel OthersPanel => _others;

    public IReadOnlyDictionary<string, TextBox> FieldBoxes => _boxes;

    public IReadOnlyDictionary<string, TextBox> ItemBoxes => _itemBoxes;

    public IReadOnlyDictionary<string, Button> PickButtons => _pickButtons;

    public IReadOnlyDictionary<string, Button> ClearButtons => _clearButtons;

    public IReadOnlyDictionary<string, Button> OpenButtons => _openButtons;

    public IReadOnlyDictionary<string, string> ItemNames => _itemViews.ToDictionary(pair => pair.Key, pair => pair.Value.Name.Text ?? string.Empty, StringComparer.Ordinal);

    private Grid Row(RowListItem? item)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("40,80,*,*,200,60") };
        if (item is null)
        {
            return grid;
        }

        var lead = item.Items.Count > 0 ? _model.ItemInfo(item.Items[0]) : null;
        var slot = new GmPictureSlot(() => _model.Art, 32, 1, lead?.Icon);
        var id = new TextBlock { Text = item.Id.ToString(CultureInfo.InvariantCulture), Foreground = Tokens.TextMuted, VerticalAlignment = VerticalAlignment.Center };
        var name = new TextBlock { Text = (item.IsClone ? "+ " : string.Empty) + _model.Label(item), TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Foreground = item.HasChanges ? Tokens.Accent : Tokens.TextPrimary };
        var uses = new TextBlock { Text = _model.ItemsText(item), TextTrimming = TextTrimming.CharacterEllipsis, Foreground = Tokens.TextMuted, VerticalAlignment = VerticalAlignment.Center };
        var table = new TextBlock { Text = item.Table, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = Tokens.TextMuted, VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(id, 1);
        Grid.SetColumn(name, 2);
        Grid.SetColumn(uses, 3);
        Grid.SetColumn(table, 4);
        grid.Children.Add(slot);
        grid.Children.Add(id);
        grid.Children.Add(name);
        grid.Children.Add(uses);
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
        if (_bulkField.SelectedItem is not string field || _bulkMode.SelectedIndex < 0)
        {
            return;
        }

        _model.Bulk(field, (BulkMode)_bulkMode.SelectedIndex, _bulkAmount.Text ?? string.Empty);
    }

    private void Sync()
    {
        _syncing = true;
        var families = new List<string> { Loc.T(Str.PetEdFamilyAll) };
        families.AddRange(_model.Families.Select(PetsModel.FamilyLabel));
        if (!families.SequenceEqual(_familyLabels))
        {
            _familyLabels = families;
            _family.ItemsSource = families;
        }

        _family.SelectedIndex = _model.FamilyFilter is { } filter ? _model.Families.ToList().IndexOf(filter) + 1 : 0;
        if (!ReferenceEquals(_list.ItemsSource, _model.Shown))
        {
            _list.ItemsSource = _model.Shown;
            _list.SelectedItem = _model.Selected is { } selected ? _model.Shown.FirstOrDefault(item => item.Ref == selected) : null;
        }

        if (!string.Equals(_search.Text ?? string.Empty, _model.Query, StringComparison.Ordinal))
        {
            _search.Text = _model.Query;
        }

        var bulkFields = _model.BulkFields;
        var bulkStamp = string.Join('|', bulkFields).GetHashCode(StringComparison.Ordinal);
        if (bulkStamp != _bulkStamp)
        {
            var kept = _bulkField.SelectedItem as string;
            _bulkStamp = bulkStamp;
            _bulkField.ItemsSource = bulkFields.ToList();
            _bulkField.SelectedIndex = bulkFields.Count == 0 ? -1 : Math.Max(0, kept is null ? 0 : bulkFields.ToList().IndexOf(kept));
        }

        _changedOnly.IsChecked = _model.ChangedOnly;
        _syncing = false;
        _count.Text = Loc.F(Str.PetEdCount, _model.Matches.Count, _model.Total) + (_model.Truncated ? " " + Loc.F(Str.ItemEdShownLimit, PetsModel.ShownLimit) : string.Empty);
        var item = _model.SelectedItem;
        _selectedLine.Text = item is null ? Loc.T(Str.PetEdPick) : $"{item.Id}  {_model.Label(item)}  ({item.Table})" + (item.IsClone ? "  [" + Loc.T(Str.PetEdCloneBadge) + "]" : string.Empty);
        BuildFields();
        Refresh();
        ShowOthers();
        ShowPicker();
        _cloneFor.IsEnabled = _model.CanClone;
        _deleteClone.IsEnabled = _model.CanDeleteClone;
        _deleteClone.IsVisible = _model.CanDeleteClone;
        _revertRow.IsEnabled = _model.CanRevertRow;
        _undo.IsEnabled = _model.CanUndo;
        _redo.IsEnabled = _model.CanRedo;
        _revertAll.IsEnabled = _model.CanRevertAll;
        _bulkApply.IsEnabled = !_model.Flow.Busy && _model.Matches.Count > 0 && _bulkField.SelectedItem is not null;
        _bulkInfo.Text = (_model.Matches.Count == 0 ? Loc.T(Str.PetEdBulkNone) : Loc.F(Str.PetEdBulkScope, _model.Matches.Count(match => !match.IsExternal))) + (_model.BulkText.Length > 0 ? "  " + _model.BulkText : string.Empty);
        _pack.Sync();
        _diff.Text = _model.DiffLines.Count == 0 ? Loc.T(Str.SkillEdDiffNone) : string.Join('\n', _model.DiffLines.Take(200));
        PackCardsView.Show(_note, BannerKind.Warning, _model.NoteText);
        PackCardsView.Show(_issues, BannerKind.Warning, _model.IssueText);
        PackCardsView.Show(_external, BannerKind.Info, _model.SelectedIsExternal ? Loc.T(Str.PetEdFromPack) : string.Empty);
    }

    private void ShowOthers()
    {
        var rows = _model.OtherRows;
        var stamp = HashCode.Combine(_model.Selected, string.Join('|', rows.Select(row => row.Table + row.Id)));
        if (stamp == _othersStamp)
        {
            return;
        }

        _othersStamp = stamp;
        _others.Children.Clear();
        if (_model.Selected is null)
        {
            return;
        }

        if (rows.Count == 0)
        {
            _others.Children.Add(new TextBlock { Text = Loc.T(Str.PetEdOthersNone), Foreground = Tokens.TextMuted, FontSize = Tokens.FontSizeCaption });
            return;
        }

        foreach (var other in rows)
        {
            var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            line.Children.Add(new TextBlock { Text = other.Table + "  " + PetsModel.FamilyLabel(other.Family), FontSize = Tokens.FontSizeCaption, VerticalAlignment = VerticalAlignment.Center, Foreground = other.HasChanges ? Tokens.Accent : Tokens.TextPrimary });
            var open = PageParts.Action(Loc.T(Str.PetEdOpenRow));
            var target = other.Ref;
            open.Click += (_, _) => _model.Select(target);
            line.Children.Add(open);
            _others.Children.Add(line);
        }
    }

    private void ShowPicker()
    {
        var active = _model.Picking != PetPick.None;
        _pickCard.IsVisible = active;
        if (!active)
        {
            _pickStamp = -1;
            return;
        }

        _pickFor.Text = _model.Picking == PetPick.CloneFor ? Loc.T(Str.PetEdPickingClone) : Loc.F(Str.RecipeEdPickingFor, _model.PickField);
        var stamp = HashCode.Combine(_model.PickResults.Count, _model.PickResults.Count > 0 ? _model.PickResults[0].Id : 0, _model.PickField, _model.Picking);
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
        _itemBoxes.Clear();
        _pickButtons.Clear();
        _clearButtons.Clear();
        _openButtons.Clear();
        _itemViews.Clear();
        _items.Children.Clear();
        _fields.Children.Clear();
        if (key is null)
        {
            return;
        }

        foreach (var column in _model.ItemColumns)
        {
            _items.Children.Add(ItemLine(column.Name));
        }

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("200,260,220,Auto") };
        grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        RowViewKit.Place(grid, new TextBlock { Text = Loc.T(Str.ItemEdColumnField), FontWeight = FontWeight.SemiBold, Foreground = Tokens.TextMuted }, 0, 0);
        RowViewKit.Place(grid, new TextBlock { Text = Loc.T(Str.ItemEdColumnOriginal), FontWeight = FontWeight.SemiBold, Foreground = Tokens.TextMuted }, 1, 0);
        RowViewKit.Place(grid, new TextBlock { Text = Loc.T(Str.ItemEdColumnValue), FontWeight = FontWeight.SemiBold, Foreground = Tokens.TextMuted }, 2, 0);
        var row = 1;
        foreach (var column in _model.PlainColumns)
        {
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            RowViewKit.Place(grid, new TextBlock { Text = column.Name, VerticalAlignment = VerticalAlignment.Center, FontSize = Tokens.FontSizeCaption }, 0, row);
            var original = new TextBlock { Foreground = Tokens.TextMuted, VerticalAlignment = VerticalAlignment.Center, FontSize = Tokens.FontSizeCaption, TextTrimming = TextTrimming.CharacterEllipsis };
            RowViewKit.Place(grid, original, 1, row);
            if (column.Writable)
            {
                var field = column.Name;
                var box = RowViewKit.FieldBox(column.IsText ? 360 : 210);
                RowViewKit.Wire(box, text => Commit(field, text));
                _boxes[field] = box;
                RowViewKit.Place(grid, box, 2, row);
                var reset = PageParts.Action(Loc.T(Str.ItemEdReset));
                reset.Click += (_, _) => _model.RevertCell(field);
                RowViewKit.Place(grid, reset, 3, row);
                _marks[field] = (original, reset);
            }
            else
            {
                RowViewKit.Place(grid, new TextBlock { Text = _model.Original(column.Name), Foreground = Tokens.TextPrimary, VerticalAlignment = VerticalAlignment.Center, FontSize = Tokens.FontSizeCaption }, 2, row);
            }

            row++;
        }

        _fields.Children.Add(grid);
    }

    private Grid ItemLine(string field)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("160,40,90,*,Auto,Auto,Auto,Auto") };
        var label = new TextBlock { Text = field, VerticalAlignment = VerticalAlignment.Center, FontSize = Tokens.FontSizeCaption };
        var picture = new GmPictureSlot(() => _model.Art, 32, 1);
        var idBox = RowViewKit.FieldBox(80);
        var name = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, FontSize = Tokens.FontSizeCaption, Margin = new Thickness(6, 0) };
        RowViewKit.Wire(idBox, text => Commit(field, text));
        _itemBoxes[field] = idBox;
        RowViewKit.Place(grid, label, 0, 0);
        RowViewKit.Place(grid, picture, 1, 0);
        RowViewKit.Place(grid, idBox, 2, 0);
        RowViewKit.Place(grid, name, 3, 0);
        var pick = PageParts.Action(Loc.T(Str.RecipeEdPickItem));
        pick.Click += (_, _) => _model.BeginPick(field);
        _pickButtons[field] = pick;
        RowViewKit.Place(grid, pick, 4, 0);
        var clear = PageParts.Action(Loc.T(Str.RecipeEdClearItem));
        clear.Click += (_, _) => _model.Clear(field);
        _clearButtons[field] = clear;
        RowViewKit.Place(grid, clear, 5, 0);
        var open = PageParts.Action(Loc.T(Str.MonsterEdOpenItem));
        open.Click += (_, _) => _model.OpenItem(_model.ItemValue(field));
        _openButtons[field] = open;
        RowViewKit.Place(grid, open, 6, 0);
        var reset = PageParts.Action(Loc.T(Str.ItemEdReset));
        reset.Click += (_, _) => _model.RevertCell(field);
        RowViewKit.Place(grid, reset, 7, 0);
        _itemViews[field] = (picture, name, reset);
        return grid;
    }

    private void Refresh()
    {
        var was = _syncing;
        _syncing = true;
        var locked = _model.SelectedIsExternal;
        foreach (var (field, box) in _boxes)
        {
            var mark = _marks[field];
            box.IsEnabled = !locked;
            RowViewKit.SetText(box, _model.Value(field));
            var changed = _model.IsChanged(field);
            box.Foreground = changed ? Tokens.Accent : Tokens.TextPrimary;
            mark.Original.Text = changed ? _model.Original(field) : string.Empty;
            mark.Reset.IsVisible = changed;
        }

        foreach (var (field, view) in _itemViews)
        {
            var box = _itemBoxes[field];
            var itemId = _model.ItemValue(field);
            var info = _model.ItemInfo(itemId);
            box.IsEnabled = !locked;
            RowViewKit.SetText(box, _model.Value(field));
            var changed = _model.IsChanged(field);
            box.Foreground = changed ? Tokens.Accent : Tokens.TextPrimary;
            view.Name.Text = itemId == 0 ? Loc.T(Str.RecipeEdNoItem) : info.Known ? info.Name : Loc.F(Str.RecipeEdUnknownItem, itemId);
            view.Name.Foreground = itemId != 0 && !info.Known ? Tokens.Warning : Tokens.TextMuted;
            view.Slot.Show(info.Icon);
            view.Reset.IsVisible = changed;
            _pickButtons[field].IsEnabled = !locked;
            _clearButtons[field].IsEnabled = !locked && itemId != 0;
            _openButtons[field].IsEnabled = itemId != 0 && info.Known;
        }

        _syncing = was;
        var selected = _model.SelectedItem;
        _previewSlot.Show(selected is { Items.Count: > 0 } ? _model.ItemInfo(selected.Items[0]).Icon : null);
        _previewTitle.Text = selected is null ? string.Empty : $"{_model.Label(selected)}  #{selected.Id}";
        _previewLines.Text = selected is null ? string.Empty : string.Join('\n', _model.PreviewLines);
    }
}

internal static class BulkLabels
{
    public static string Mode(BulkMode mode) => mode switch
    {
        BulkMode.Percent => Loc.T(Str.MonsterEdBulkPercent),
        BulkMode.Add => Loc.T(Str.MonsterEdBulkAdd),
        _ => Loc.T(Str.MonsterEdBulkSet),
    };
}
