using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using tPoseidon.Core.LibConfig;

namespace tPoseidon.Panel;

public sealed class BoxesSectionView : StackPanel
{
    private readonly BoxesModel _model;
    private readonly PackCardsView _pack;
    private readonly LevelGiftsView _gifts;
    private readonly StackPanel _boxContent = new() { Spacing = 12 };
    private readonly Button _viewBoxes = PageParts.Action(Loc.T(Str.BoxEdViewBoxes), primary: true);
    private readonly Button _viewGifts = PageParts.Action(Loc.T(Str.BoxEdViewGifts));
    private readonly TextBox _search = GmKit.Box(Loc.T(Str.BoxEdSearchHint), 260);
    private readonly ComboBox _kind = new() { Height = GameSkin.ControlHeight + 5, MinHeight = 0, Width = 200 };
    private readonly TextBox _itemFilter = GmKit.Box(Loc.T(Str.BoxEdItemFilterHint), 130);
    private readonly CheckBox _changedOnly = new() { Content = Loc.T(Str.ItemEdChangedOnly) };
    private readonly TextBlock _count = new() { Foreground = Tokens.TextMuted, FontSize = Tokens.FontSizeCaption };
    private readonly ListBox _list = new() { Height = 300, FontSize = Tokens.FontSizeCaption };
    private readonly Banner _note = new();
    private readonly Banner _issues = new();
    private readonly Banner _external = new();
    private readonly TextBlock _selectedLine = new() { FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
    private readonly Button _clone = PageParts.Action(Loc.T(Str.BoxEdClone), primary: true);
    private readonly Button _deleteClone = PageParts.Action(Loc.T(Str.BoxEdDeleteClone));
    private readonly Button _revertBox = PageParts.Action(Loc.T(Str.BoxEdRevertBox));
    private readonly Button _undo = PageParts.Action(Loc.T(Str.SkillEdUndo));
    private readonly Button _redo = PageParts.Action(Loc.T(Str.SkillEdRedo));
    private readonly Button _revertAll = PageParts.Action(Loc.T(Str.SkillEdRevertAll));
    private readonly StackPanel _rewards = new() { Spacing = 6 };
    private readonly StackPanel _terms = new() { Spacing = 8 };
    private readonly StackPanel _links = new() { Spacing = 6 };
    private readonly TextBlock _totals = new() { Foreground = Tokens.TextMuted, FontSize = Tokens.FontSizeCaption, TextWrapping = TextWrapping.Wrap };
    private readonly Button _add = PageParts.Action(Loc.T(Str.BoxEdAddReward), primary: true);
    private readonly GmPictureSlot _previewSlot;
    private readonly TextBlock _previewTitle = new() { FontWeight = FontWeight.Bold, FontSize = Tokens.FontSizeBody + 2, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _previewLines = new() { FontSize = Tokens.FontSizeCaption, TextWrapping = TextWrapping.Wrap };
    private readonly Border _pickCard;
    private readonly TextBlock _pickFor = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBox _pickSearch = GmKit.Box(Loc.T(Str.BoxEdPickSearchHint), 300);
    private readonly ListBox _pickList = new() { Height = 220, FontSize = Tokens.FontSizeCaption };
    private readonly Button _pickUse = PageParts.Action(Loc.T(Str.BoxEdPickUse), primary: true);
    private readonly Button _pickCancel = PageParts.Action(Loc.T(Str.BoxEdPickCancel));
    private readonly ComboBox _bulkField = new() { Height = GameSkin.ControlHeight + 5, MinHeight = 0, Width = 240 };
    private readonly ComboBox _bulkMode = new() { Height = GameSkin.ControlHeight + 5, MinHeight = 0, Width = 200 };
    private readonly TextBox _bulkAmount = GmKit.Box(Loc.T(Str.MonsterEdBulkAmount), 120);
    private readonly Button _bulkApply = PageParts.Action(Loc.T(Str.BoxEdBulkApply), primary: true);
    private readonly TextBlock _bulkInfo = new() { Foreground = Tokens.TextMuted, FontSize = Tokens.FontSizeCaption, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _diff = new() { FontSize = Tokens.FontSizeCaption, TextWrapping = TextWrapping.Wrap };
    private readonly Dictionary<int, TextBox> _entryIds = [];
    private readonly Dictionary<int, TextBox> _entryWeights = [];
    private readonly Dictionary<int, TextBox> _entryCounts = [];
    private readonly Dictionary<int, TextBlock> _entryChances = [];
    private readonly Dictionary<int, TextBlock> _entryNames = [];
    private readonly Dictionary<int, Button> _entryPicks = [];
    private readonly Dictionary<int, Button> _entryRemoves = [];
    private readonly Dictionary<int, Button> _entryOpens = [];
    private readonly Dictionary<int, (GmPictureSlot Slot, Button Reset)> _entryViews = [];
    private readonly Dictionary<string, TextBox> _termBoxes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (TextBlock Original, TextBlock Note, Button Reset, Button? Pick, Button? Open)> _termViews = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Button> _linkOpens = new(StringComparer.Ordinal);
    private IReadOnlyList<string> _kindLabels = [];
    private int? _builtFor;
    private BoxEditorSession? _builtSession;
    private string _builtStamp = string.Empty;
    private int _pickStamp = -1;
    private int _bulkStamp = -1;
    private string _linkStamp = string.Empty;
    private int? _linkFor;
    private bool _syncing;

    public BoxesSectionView(BoxesModel model)
    {
        _model = model ?? throw new ArgumentNullException(nameof(model));
        _pack = new PackCardsView(model.Flow, () => model.IsLoaded && model.Session is not null, model.RestoreBackupAsync);
        _gifts = new LevelGiftsView(model.Gifts);
        _viewBoxes.Click += (_, _) => _model.ShowView(BoxesView.Boxes);
        _viewGifts.Click += (_, _) => _model.ShowView(BoxesView.LevelGifts);
        _previewSlot = new GmPictureSlot(() => _model.Art, 64, 2);
        Spacing = 12;
        _list.ItemTemplate = new FuncDataTemplate<BoxListItem>((item, _) => Row(item));
        _pickList.ItemTemplate = new FuncDataTemplate<ItemListItem>((item, _) => PickRow(item));
        _search.TextChanged += (_, _) =>
        {
            if (!_syncing)
            {
                _model.Query = _search.Text ?? string.Empty;
            }
        };
        _kind.SelectionChanged += (_, _) =>
        {
            if (!_syncing && _kind.SelectedIndex >= 0)
            {
                _model.KindFilter = _kind.SelectedIndex == 0 ? null : (BoxKind)(_kind.SelectedIndex - 1);
            }
        };
        _itemFilter.TextChanged += (_, _) =>
        {
            if (!_syncing)
            {
                _model.ItemFilter = ParseNumber(_itemFilter.Text);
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
            if (!_syncing && _list.SelectedItem is BoxListItem item)
            {
                _model.Select(item.Id);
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
        _add.Click += (_, _) => _model.BeginAdd();
        _clone.Click += (_, _) => _model.CloneSelected();
        _deleteClone.Click += (_, _) => _model.DeleteSelectedClone();
        _revertBox.Click += (_, _) => _model.RevertBox();
        _undo.Click += (_, _) => _model.Undo();
        _redo.Click += (_, _) => _model.Redo();
        _revertAll.Click += (_, _) => _model.RevertAll();
        _bulkMode.ItemsSource = new[] { BoxBulkMode.Percent, BoxBulkMode.Add, BoxBulkMode.Set }.Select(BoxesModel.ModeLabel).ToList();
        _bulkMode.SelectedIndex = 0;
        _bulkApply.Click += (_, _) => ApplyBulk();
        var finder = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        finder.Children.Add(_search);
        finder.Children.Add(_kind);
        finder.Children.Add(_itemFilter);
        finder.Children.Add(_changedOnly);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        actions.Children.Add(_clone);
        actions.Children.Add(_deleteClone);
        actions.Children.Add(_revertBox);
        var edits = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        edits.Children.Add(_undo);
        edits.Children.Add(_redo);
        edits.Children.Add(_revertAll);
        var bulk = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        bulk.Children.Add(_bulkField);
        bulk.Children.Add(_bulkMode);
        bulk.Children.Add(_bulkAmount);
        bulk.Children.Add(_bulkApply);
        var preview = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14 };
        var previewText = new StackPanel { Spacing = 4 };
        previewText.Children.Add(_previewTitle);
        previewText.Children.Add(_previewLines);
        preview.Children.Add(_previewSlot);
        preview.Children.Add(previewText);
        var pickActions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        pickActions.Children.Add(_pickSearch);
        pickActions.Children.Add(_pickUse);
        pickActions.Children.Add(_pickCancel);
        _pickCard = PageParts.Card(Loc.T(Str.BoxEdPickCard), Loc.T(Str.BoxEdPickNote), _pickFor, pickActions, _pickList);
        Children.Add(_note);
        _boxContent.Children.Add(PageParts.Card(Loc.T(Str.GameDataBoxes), Loc.T(Str.BoxEdIntro), finder, _list, _count));
        _boxContent.Children.Add(_selectedLine);
        _boxContent.Children.Add(actions);
        _boxContent.Children.Add(_issues);
        _boxContent.Children.Add(_external);
        _boxContent.Children.Add(PageParts.Card(Loc.T(Str.BoxEdPreviewCard), Loc.T(Str.BoxEdPreviewNote), preview));
        _boxContent.Children.Add(PageParts.Card(Loc.T(Str.BoxEdRewardsCard), Loc.T(Str.BoxEdRewardsNote), _totals, _rewards, _add));
        _boxContent.Children.Add(_pickCard);
        _boxContent.Children.Add(PageParts.Card(Loc.T(Str.BoxEdTermsCard), Loc.T(Str.BoxEdTermsNote), _terms));
        _boxContent.Children.Add(PageParts.Card(Loc.T(Str.BoxEdLinksCard), Loc.T(Str.BoxEdLinksNote), _links));
        _boxContent.Children.Add(PageParts.Card(Loc.T(Str.BoxEdBulkCard), Loc.T(Str.BoxEdBulkNote), bulk, _bulkInfo));
        var views = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        views.Children.Add(_viewBoxes);
        views.Children.Add(_viewGifts);
        Children.Add(views);
        Children.Add(_boxContent);
        Children.Add(_gifts);
        Children.Add(edits);
        Children.Add(_pack);
        Children.Add(PageParts.Card(Loc.T(Str.SkillEdDiffCard), null, _diff));
        _model.Changed += OnChanged;
        Sync();
    }

    public PackCardsView Pack => _pack;

    public LevelGiftsView Gifts => _gifts;

    public Button ViewBoxesButton => _viewBoxes;

    public Button ViewGiftsButton => _viewGifts;

    public StackPanel BoxContent => _boxContent;

    public TextBox Search => _search;

    public ListBox List => _list;

    public ComboBox Kind => _kind;

    public TextBox ItemFilter => _itemFilter;

    public Button CloneButton => _clone;

    public Button DeleteCloneButton => _deleteClone;

    public Button RevertBoxButton => _revertBox;

    public Button AddButton => _add;

    public Button BulkApplyButton => _bulkApply;

    public ComboBox BulkField => _bulkField;

    public ComboBox BulkMode => _bulkMode;

    public TextBox BulkAmount => _bulkAmount;

    public TextBlock BulkInfo => _bulkInfo;

    public Banner NoteBanner => _note;

    public Banner IssuesBanner => _issues;

    public Banner ExternalBanner => _external;

    public TextBlock DiffLine => _diff;

    public TextBlock PreviewTitle => _previewTitle;

    public TextBlock PreviewLines => _previewLines;

    public TextBlock SelectedLine => _selectedLine;

    public TextBlock Totals => _totals;

    public Border PickCard => _pickCard;

    public TextBlock PickFor => _pickFor;

    public ListBox PickList => _pickList;

    public TextBox PickSearch => _pickSearch;

    public Button PickUse => _pickUse;

    public StackPanel LinksPanel => _links;

    public IReadOnlyDictionary<int, TextBox> EntryIds => _entryIds;

    public IReadOnlyDictionary<int, TextBox> EntryWeights => _entryWeights;

    public IReadOnlyDictionary<int, TextBox> EntryCounts => _entryCounts;

    public IReadOnlyDictionary<int, string> EntryChances => _entryChances.ToDictionary(pair => pair.Key, pair => pair.Value.Text ?? string.Empty);

    public IReadOnlyDictionary<int, string> EntryNames => _entryNames.ToDictionary(pair => pair.Key, pair => pair.Value.Text ?? string.Empty);

    public IReadOnlyDictionary<int, Button> EntryPicks => _entryPicks;

    public IReadOnlyDictionary<int, Button> EntryRemoves => _entryRemoves;

    public IReadOnlyDictionary<int, Button> EntryOpens => _entryOpens;

    public IReadOnlyDictionary<string, TextBox> TermBoxes => _termBoxes;

    public IReadOnlyDictionary<string, Button> LinkOpens => _linkOpens;

    public static string TermKey(string table, int rowId, string name) => table + "|" + rowId.ToString(CultureInfo.InvariantCulture) + "|" + name;

    private static int? ParseNumber(string? text) => int.TryParse((text ?? string.Empty).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) ? number : null;

    private Grid Row(BoxListItem? item)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("40,70,*,110,*,60") };
        if (item is null)
        {
            return grid;
        }

        var info = _model.ItemInfo(item.Id);
        var slot = new GmPictureSlot(() => _model.Art, 32, 1, info.Icon);
        var id = new TextBlock { Text = item.Id.ToString(CultureInfo.InvariantCulture), Foreground = Tokens.TextMuted, VerticalAlignment = VerticalAlignment.Center };
        var name = new TextBlock { Text = (item.IsClone ? "+ " : string.Empty) + BoxesModel.Label(item), TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Foreground = item.HasChanges ? Tokens.Accent : Tokens.TextPrimary };
        var kind = new TextBlock { Text = BoxesModel.KindLabel(item.Kind), TextTrimming = TextTrimming.CharacterEllipsis, Foreground = Tokens.TextMuted, VerticalAlignment = VerticalAlignment.Center };
        var summary = new TextBlock { Text = BoxesModel.RowSummary(item), TextTrimming = TextTrimming.CharacterEllipsis, Foreground = Tokens.TextMuted, VerticalAlignment = VerticalAlignment.Center };
        var draws = new TextBlock { Text = item.Kind == BoxKind.Key ? string.Empty : Loc.F(Str.BoxEdRowDraws, item.Draws), Foreground = Tokens.TextMuted, VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(id, 1);
        Grid.SetColumn(name, 2);
        Grid.SetColumn(kind, 3);
        Grid.SetColumn(summary, 4);
        Grid.SetColumn(draws, 5);
        grid.Children.Add(slot);
        grid.Children.Add(id);
        grid.Children.Add(name);
        grid.Children.Add(kind);
        grid.Children.Add(summary);
        grid.Children.Add(draws);
        return grid;
    }

    private StackPanel PickRow(ItemListItem? item)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        if (item is null)
        {
            return row;
        }

        row.Children.Add(new GmPictureSlot(() => _model.Art, 28, 1, item.IconFile.Length > 0 ? GmArt.Icon(item.IconFile, item.IconBundle) : null));
        row.Children.Add(new TextBlock { Text = Loc.F(Str.BoxEdPickLine, item.Name, item.Id), VerticalAlignment = VerticalAlignment.Center });
        return row;
    }

    private void Wire(TextBox box, Func<(string Table, int Row, string Field)?> target)
    {
        box.LostFocus += (_, _) => Commit(target, box);
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                Commit(target, box);
            }
        };
    }

    private void Commit(Func<(string Table, int Row, string Field)?> target, TextBox box)
    {
        if (_syncing || target() is not { } cell)
        {
            return;
        }

        var text = box.Text ?? string.Empty;
        if (string.Equals(text, _model.Value(cell.Table, cell.Row, cell.Field), StringComparison.Ordinal))
        {
            return;
        }

        if (!_model.Edit(cell.Table, cell.Row, cell.Field, text))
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

        var field = BoxesModel.BulkFields.FirstOrDefault(candidate => BoxesModel.FieldLabel(candidate) == label);
        if (field is null)
        {
            return;
        }

        _model.Bulk(field, (BoxBulkMode)_bulkMode.SelectedIndex, _bulkAmount.Text ?? string.Empty);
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
        var kinds = new List<string> { Loc.T(Str.BoxEdKindAll) };
        kinds.AddRange(new[] { BoxKind.Gift, BoxKind.Random, BoxKind.Key, BoxKind.Part }.Select(BoxesModel.KindLabel));
        if (!kinds.SequenceEqual(_kindLabels))
        {
            _kindLabels = kinds;
            _kind.ItemsSource = kinds;
        }

        _kind.SelectedIndex = _model.KindFilter is { } filter ? (int)filter + 1 : 0;
        if (!ReferenceEquals(_list.ItemsSource, _model.Shown))
        {
            _list.ItemsSource = _model.Shown;
            _list.SelectedItem = _model.Selected is { } selected ? _model.Shown.FirstOrDefault(item => item.Id == selected) : null;
        }

        if (!string.Equals(_search.Text ?? string.Empty, _model.Query, StringComparison.Ordinal))
        {
            _search.Text = _model.Query;
        }

        var bulkLabels = BoxesModel.BulkFields.Select(BoxesModel.FieldLabel).ToList();
        var bulkStamp = string.Join('|', bulkLabels).GetHashCode(StringComparison.Ordinal);
        if (bulkStamp != _bulkStamp)
        {
            var kept = _bulkField.SelectedItem as string;
            _bulkStamp = bulkStamp;
            _bulkField.ItemsSource = bulkLabels;
            _bulkField.SelectedIndex = bulkLabels.Count == 0 ? -1 : Math.Max(0, kept is null ? 0 : bulkLabels.IndexOf(kept));
        }

        _changedOnly.IsChecked = _model.ChangedOnly;
        _syncing = false;
        var giftsShown = _model.View == BoxesView.LevelGifts;
        _boxContent.IsVisible = !giftsShown;
        _gifts.IsVisible = giftsShown;
        _viewBoxes.Classes.Set("primary", !giftsShown);
        _viewBoxes.Classes.Set("secondary", giftsShown);
        _viewGifts.Classes.Set("primary", giftsShown);
        _viewGifts.Classes.Set("secondary", !giftsShown);
        _count.Text = Loc.F(Str.ItemEdCount, _model.Matches.Count, _model.Total) + (_model.Truncated ? " " + Loc.F(Str.ItemEdShownLimit, BoxesModel.ShownLimit) : string.Empty);
        var item = _model.SelectedItem;
        _selectedLine.Text = item is null ? Loc.T(Str.BoxEdPick) : $"{item.Id}  {BoxesModel.Label(item)}  ({BoxesModel.KindLabel(item.Kind)})" + (item.IsClone ? "  [" + Loc.T(Str.ItemEdCloneBadge) + "]" : string.Empty);
        BuildFields();
        Refresh();
        ShowPicker();
        ShowLinks();
        _clone.IsEnabled = _model.CanClone;
        _deleteClone.IsEnabled = _model.CanDeleteClone;
        _deleteClone.IsVisible = _model.CanDeleteClone;
        _revertBox.IsEnabled = _model.CanRevertBox;
        _add.IsEnabled = _model.CanAddEntry;
        _add.IsVisible = _model.HasPresentRow;
        _undo.IsEnabled = _model.CanUndo;
        _redo.IsEnabled = _model.CanRedo;
        _revertAll.IsEnabled = _model.CanRevertAll;
        _bulkApply.IsEnabled = !_model.Flow.Busy && _model.Matches.Count > 0 && _bulkField.SelectedItem is not null;
        _bulkInfo.Text = (_model.Matches.Count == 0 ? Loc.T(Str.BoxEdBulkNone) : Loc.F(Str.BoxEdBulkScope, _model.Matches.Count(match => !match.IsExternal))) + (_model.BulkText.Length > 0 ? "  " + _model.BulkText : string.Empty);
        _pack.Sync();
        _diff.Text = _model.DiffLines.Count == 0 ? Loc.T(Str.SkillEdDiffNone) : string.Join('\n', _model.DiffLines.Take(200));
        PackCardsView.Show(_note, BannerKind.Warning, _model.NoteText);
        PackCardsView.Show(_issues, BannerKind.Warning, _model.IssueText);
        PackCardsView.Show(_external, BannerKind.Info, _model.SelectedIsExternal ? Loc.T(Str.BoxEdFromPack) : string.Empty);
    }

    private void ShowLinks()
    {
        var links = _model.Links;
        var stamp = string.Join('|', links.Select(link => link.Field + link.PresentId + (link.Target?.Name ?? string.Empty)));
        if (stamp == _linkStamp && _model.Selected == _linkFor)
        {
            return;
        }

        _linkStamp = stamp;
        _linkFor = _model.Selected;
        _links.Children.Clear();
        _linkOpens.Clear();
        if (_model.Selected is null || links.Count == 0)
        {
            _links.Children.Add(new TextBlock { Text = _model.Selected is null ? string.Empty : Loc.T(Str.BoxEdLinksNone), Foreground = Tokens.TextMuted, FontSize = Tokens.FontSizeCaption });
            return;
        }

        foreach (var link in links)
        {
            var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            var label = link.Target is { } target ? Loc.F(Str.BoxEdLinkLine, BoxesModel.FieldLabel(link.Field), link.PresentId, BoxesModel.Label(target), target.Rewards) : Loc.F(Str.BoxEdLinkMissing, BoxesModel.FieldLabel(link.Field), link.PresentId);
            line.Children.Add(new TextBlock { Text = label, FontSize = Tokens.FontSizeCaption, VerticalAlignment = VerticalAlignment.Center, Foreground = link.Target is null ? Tokens.Warning : Tokens.TextPrimary });
            var open = PageParts.Action(Loc.T(Str.BoxEdOpenBox));
            var id = link.PresentId;
            open.IsEnabled = link.Target is not null;
            open.Click += (_, _) => _model.Select(id);
            _linkOpens[link.Field] = open;
            line.Children.Add(open);
            _links.Children.Add(line);
        }
    }

    private void ShowPicker()
    {
        var active = _model.PickTarget is not null;
        _pickCard.IsVisible = active;
        if (!active)
        {
            _pickStamp = -1;
            return;
        }

        _pickFor.Text = _model.PickTarget!.Adding ? Loc.T(Str.BoxEdPickingAdd) : Loc.F(Str.BoxEdPickingFor, BoxesModel.FieldLabel(_model.PickTarget.Field));
        var stamp = HashCode.Combine(_model.PickResults.Count, _model.PickResults.Count > 0 ? _model.PickResults[0].Id : 0, _model.PickTarget.Field, _model.PickTarget.Adding);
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
        var entries = _model.Entries;
        var terms = _model.TermRows;
        var stamp = string.Join(',', entries.Select(entry => entry.Slot)) + "/" + string.Join(',', terms.Select(row => TermKey(row.Table, row.RowId, row.Name)));
        if (key == _builtFor && ReferenceEquals(_builtSession, _model.Session) && stamp == _builtStamp)
        {
            return;
        }

        _builtFor = key;
        _builtSession = _model.Session;
        _builtStamp = stamp;
        _entryIds.Clear();
        _entryWeights.Clear();
        _entryCounts.Clear();
        _entryChances.Clear();
        _entryNames.Clear();
        _entryPicks.Clear();
        _entryRemoves.Clear();
        _entryOpens.Clear();
        _entryViews.Clear();
        _termBoxes.Clear();
        _termViews.Clear();
        _rewards.Children.Clear();
        _terms.Children.Clear();
        if (key is null)
        {
            return;
        }

        foreach (var entry in entries)
        {
            _rewards.Children.Add(EntryLine(entry.Slot));
        }

        if (entries.Count == 0)
        {
            _rewards.Children.Add(new TextBlock { Text = _model.HasPresentRow ? Loc.T(Str.BoxEdNoRewards) : Loc.T(Str.BoxEdNoOwnRewards), Foreground = Tokens.TextMuted, FontSize = Tokens.FontSizeCaption });
        }

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("200,160,150,*,Auto,Auto,Auto") };
        grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        Place(grid, new TextBlock { Text = Loc.T(Str.ItemEdColumnField), FontWeight = FontWeight.SemiBold, Foreground = Tokens.TextMuted }, 0, 0);
        Place(grid, new TextBlock { Text = Loc.T(Str.ItemEdColumnOriginal), FontWeight = FontWeight.SemiBold, Foreground = Tokens.TextMuted }, 1, 0);
        Place(grid, new TextBlock { Text = Loc.T(Str.ItemEdColumnValue), FontWeight = FontWeight.SemiBold, Foreground = Tokens.TextMuted }, 2, 0);
        var row = 1;
        foreach (var entry in terms)
        {
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var table = entry.Table;
            var rowId = entry.RowId;
            var name = entry.Name;
            var label = BoxesModel.FieldLabel(name);
            if (table == BoxNames.KeyRateTable)
            {
                label = Loc.F(Str.BoxEdKeyRateLabel, rowId);
            }

            Place(grid, new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, FontSize = Tokens.FontSizeCaption, TextTrimming = TextTrimming.CharacterEllipsis }, 0, row);
            var original = new TextBlock { Foreground = Tokens.TextMuted, VerticalAlignment = VerticalAlignment.Center, FontSize = Tokens.FontSizeCaption, TextTrimming = TextTrimming.CharacterEllipsis };
            Place(grid, original, 1, row);
            var box = new TextBox { MinHeight = 0, Height = GameSkin.ControlHeight, Padding = new Thickness(5, 2), FontSize = Tokens.FontSizeCaption, Width = 140 };
            Wire(box, () => (table, rowId, name));
            var termKey = TermKey(table, rowId, name);
            _termBoxes[termKey] = box;
            Place(grid, box, 2, row);
            var note = new TextBlock { Foreground = Tokens.TextMuted, VerticalAlignment = VerticalAlignment.Center, FontSize = Tokens.FontSizeCaption, TextTrimming = TextTrimming.CharacterEllipsis };
            Place(grid, note, 3, row);
            Button? pick = null;
            Button? open = null;
            if (BoxNames.IsItemField(table, name))
            {
                pick = PageParts.Action(Loc.T(Str.BoxEdPickItem));
                pick.Click += (_, _) => _model.BeginPick(entry);
                Place(grid, pick, 4, row);
                open = PageParts.Action(Loc.T(Str.MonsterEdOpenItem));
                open.Click += (_, _) => _model.OpenItem(_model.ItemValue(table, rowId, name));
                Place(grid, open, 5, row);
            }
            else if (BoxNames.IsLinkField(table, name))
            {
                open = PageParts.Action(Loc.T(Str.BoxEdOpenBox));
                open.Click += (_, _) =>
                {
                    if (_model.ItemValue(table, rowId, name) is var target and > 0)
                    {
                        _model.Select(target);
                    }
                };
                Place(grid, open, 5, row);
            }

            var reset = PageParts.Action(Loc.T(Str.ItemEdReset));
            reset.Click += (_, _) => _model.RevertCell(table, rowId, name);
            Place(grid, reset, 6, row);
            _termViews[termKey] = (original, note, reset, pick, open);
            row++;
        }

        _terms.Children.Add(grid);
    }

    private Grid EntryLine(int slot)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("40,90,*,90,170,80,Auto,Auto,Auto,Auto") };
        var picture = new GmPictureSlot(() => _model.Art, 32, 1);
        var idBox = new TextBox { MinHeight = 0, Height = GameSkin.ControlHeight, Padding = new Thickness(5, 2), FontSize = Tokens.FontSizeCaption, Width = 80 };
        var name = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, FontSize = Tokens.FontSizeCaption, Margin = new Thickness(6, 0) };
        var weightBox = new TextBox { MinHeight = 0, Height = GameSkin.ControlHeight, Padding = new Thickness(5, 2), FontSize = Tokens.FontSizeCaption, Width = 80 };
        var chance = new TextBlock { VerticalAlignment = VerticalAlignment.Center, FontSize = Tokens.FontSizeCaption, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(6, 0) };
        var countBox = new TextBox { MinHeight = 0, Height = GameSkin.ControlHeight, Padding = new Thickness(5, 2), FontSize = Tokens.FontSizeCaption, Width = 70 };
        Wire(idBox, () => _model.Selected is { } id ? (BoxNames.PresentTable, id, BoxNames.DropField(slot)) : null);
        Wire(weightBox, () => _model.Selected is { } id ? (BoxNames.PresentTable, id, BoxNames.WeightField(slot)) : null);
        Wire(countBox, () => _model.Selected is { } id ? (BoxNames.PresentTable, id, BoxNames.CountOf(slot)) : null);
        _entryIds[slot] = idBox;
        _entryWeights[slot] = weightBox;
        _entryCounts[slot] = countBox;
        _entryChances[slot] = chance;
        _entryNames[slot] = name;
        Place(grid, picture, 0, 0);
        Place(grid, idBox, 1, 0);
        Place(grid, name, 2, 0);
        Place(grid, weightBox, 3, 0);
        Place(grid, chance, 4, 0);
        Place(grid, countBox, 5, 0);
        var pick = PageParts.Action(Loc.T(Str.BoxEdPickItem));
        pick.Click += (_, _) => _model.BeginPick(BoxNames.DropField(slot));
        _entryPicks[slot] = pick;
        Place(grid, pick, 6, 0);
        var open = PageParts.Action(Loc.T(Str.MonsterEdOpenItem));
        open.Click += (_, _) => _model.OpenItem(_model.ItemValue(BoxNames.PresentTable, _model.Selected ?? 0, BoxNames.DropField(slot)));
        _entryOpens[slot] = open;
        Place(grid, open, 7, 0);
        var remove = PageParts.Action(Loc.T(Str.BoxEdRemoveReward));
        remove.Click += (_, _) => _model.RemoveEntry(slot);
        _entryRemoves[slot] = remove;
        Place(grid, remove, 8, 0);
        var reset = PageParts.Action(Loc.T(Str.ItemEdReset));
        reset.Click += (_, _) =>
        {
            if (_model.Selected is { } id)
            {
                _model.RevertCell(BoxNames.PresentTable, id, BoxNames.DropField(slot));
                _model.RevertCell(BoxNames.PresentTable, id, BoxNames.WeightField(slot));
                _model.RevertCell(BoxNames.PresentTable, id, BoxNames.CountOf(slot));
            }
        };
        Place(grid, reset, 9, 0);
        _entryViews[slot] = (picture, reset);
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
        var locked = _model.SelectedIsExternal;
        var selected = _model.Selected ?? 0;
        foreach (var entry in _model.Entries)
        {
            if (!_entryIds.ContainsKey(entry.Slot))
            {
                continue;
            }

            var slot = entry.Slot;
            var idBox = _entryIds[slot];
            var view = _entryViews[slot];
            var itemId = _model.ItemValue(BoxNames.PresentTable, selected, BoxNames.DropField(slot));
            var info = _model.ItemInfo(itemId);
            Fill(idBox, BoxNames.DropField(slot), selected, locked);
            Fill(_entryWeights[slot], BoxNames.WeightField(slot), selected, locked);
            Fill(_entryCounts[slot], BoxNames.CountOf(slot), selected, locked);
            _entryNames[slot].Text = itemId == 0 ? Loc.T(Str.BoxEdNoItem) : info.Known ? info.Name : Loc.F(Str.BoxEdUnknownItem, itemId);
            _entryNames[slot].Foreground = itemId != 0 && !info.Known ? Tokens.Warning : Tokens.TextPrimary;
            _entryChances[slot].Text = _model.ChanceText(entry);
            view.Slot.Show(info.Icon);
            var changed = _model.IsChanged(BoxNames.PresentTable, selected, BoxNames.DropField(slot)) || _model.IsChanged(BoxNames.PresentTable, selected, BoxNames.WeightField(slot)) || _model.IsChanged(BoxNames.PresentTable, selected, BoxNames.CountOf(slot));
            view.Reset.IsVisible = changed;
            _entryPicks[slot].IsEnabled = !locked;
            _entryRemoves[slot].IsEnabled = !locked && !_model.Flow.Busy;
            _entryOpens[slot].IsEnabled = itemId != 0 && info.Known;
        }

        foreach (var row in _model.TermRows)
        {
            var key = TermKey(row.Table, row.RowId, row.Name);
            if (!_termBoxes.TryGetValue(key, out var box))
            {
                continue;
            }

            var view = _termViews[key];
            box.IsEnabled = !locked;
            SetText(box, _model.Value(row));
            var changed = _model.IsChanged(row);
            box.Foreground = changed ? Tokens.Accent : Tokens.TextPrimary;
            view.Original.Text = changed ? _model.Original(row) : string.Empty;
            view.Reset.IsVisible = changed;
            view.Note.Text = TermNote(row);
            if (view.Pick is { } pick)
            {
                pick.IsEnabled = !locked;
            }

            if (view.Open is { } open)
            {
                var target = int.TryParse(_model.Value(row).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) ? number : 0;
                open.IsEnabled = target > 0 && (BoxNames.IsItemField(row.Table, row.Name) ? _model.ItemInfo(target).Known : _model.Session?.Exists(target) == true);
            }
        }

        _syncing = was;
        var item = _model.SelectedItem;
        _previewSlot.Show(item is null ? null : _model.ItemInfo(item.Id).Icon);
        _previewTitle.Text = item is null ? string.Empty : $"{BoxesModel.Label(item)}  #{item.Id}";
        _previewLines.Text = item is null ? string.Empty : string.Join('\n', PreviewTexts(item));
        _totals.Text = item is null || !_model.HasPresentRow ? string.Empty : Loc.F(Str.BoxEdTotals, _model.Entries.Count, _model.TotalWeight, BoxesModel.TypeLabel(item.DrawType), item.Draws);
    }

    private string TermNote(BoxFieldRow row)
    {
        if (row.Name == BoxNames.TypeField && int.TryParse(_model.Value(row).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var type))
        {
            return BoxesModel.TypeLabel(type);
        }

        if (BoxNames.IsItemField(row.Table, row.Name) && int.TryParse(_model.Value(row).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var item) && item > 0)
        {
            return _model.LabelOf(item);
        }

        if (BoxNames.IsLinkField(row.Table, row.Name) && int.TryParse(_model.Value(row).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var link) && link > 0)
        {
            return _model.Session?.Find(link) is { } box ? BoxesModel.Label(box) : Loc.F(Str.BoxEdUnknownItem, link);
        }

        if (row.Table == BoxNames.KeyboxTable && row.Name == BoxNames.KeysField)
        {
            return string.Join(", ", BoxNames.KeyItems(_model.Value(row)).Select(_model.LabelOf));
        }

        return string.Empty;
    }

    private IEnumerable<string> PreviewTexts(BoxListItem item)
    {
        yield return Loc.F(Str.BoxEdPreviewKind, BoxesModel.KindLabel(item.Kind), BoxesModel.RowSummary(item));
        if (_model.HasPresentRow)
        {
            yield return Loc.F(Str.BoxEdPreviewDraws, item.Draws, BoxesModel.TypeLabel(item.DrawType));
            foreach (var entry in _model.Entries.Take(8))
            {
                yield return "  " + Loc.F(Str.BoxEdPreviewEntry, _model.ItemInfo(entry.ItemId).Name, Math.Max(1, entry.Count), _model.ChanceText(entry));
            }

            if (_model.Entries.Count > 8)
            {
                yield return "  ...";
            }
        }

        foreach (var link in _model.Links)
        {
            yield return Loc.F(Str.BoxEdPreviewLink, BoxesModel.FieldLabel(link.Field), link.Target is { } target ? BoxesModel.Label(target) : "#" + link.PresentId.ToString(CultureInfo.InvariantCulture));
        }
    }

    private void Fill(TextBox box, string field, int rowId, bool locked)
    {
        box.IsEnabled = !locked;
        SetText(box, _model.Value(BoxNames.PresentTable, rowId, field));
        box.Foreground = _model.IsChanged(BoxNames.PresentTable, rowId, field) ? Tokens.Accent : Tokens.TextPrimary;
    }

    private static void SetText(TextBox box, string value)
    {
        if (!string.Equals(box.Text ?? string.Empty, value, StringComparison.Ordinal) && !box.IsFocused)
        {
            box.Text = value;
        }
    }
}
