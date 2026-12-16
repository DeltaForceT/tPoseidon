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

public sealed class LevelGiftsView : StackPanel
{
    private static readonly string[] EditFields = [BoxNames.GiftLevelField, BoxNames.GiftSenderField, BoxNames.GiftTitleField, BoxNames.GiftMessageField];

    private readonly LevelGiftsModel _model;
    private readonly TextBox _search = GmKit.Box(Loc.T(Str.LvGiftSearchHint), 300);
    private readonly ComboBox _job = new() { Height = GameSkin.ControlHeight + 5, MinHeight = 0, Width = 260 };
    private readonly TextBox _from = GmKit.Box(Loc.T(Str.LvGiftFromLevel), 100);
    private readonly TextBox _to = GmKit.Box(Loc.T(Str.LvGiftToLevel), 100);
    private readonly TextBox _itemFilter = GmKit.Box(Loc.T(Str.LvGiftItemFilterHint), 120);
    private readonly CheckBox _changedOnly = new() { Content = Loc.T(Str.ItemEdChangedOnly) };
    private readonly TextBlock _count = new() { Foreground = Tokens.TextMuted, FontSize = Tokens.FontSizeCaption };
    private readonly ListBox _list = new() { Height = 300, FontSize = Tokens.FontSizeCaption };
    private readonly Banner _issues = new();
    private readonly Banner _external = new();
    private readonly TextBlock _selectedLine = new() { FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
    private readonly TextBox _newLevel = GmKit.Box(Loc.T(Str.LvGiftNewLevel), 90);
    private readonly Button _new = PageParts.Action(Loc.T(Str.LvGiftNew), primary: true);
    private readonly Button _clone = PageParts.Action(Loc.T(Str.LvGiftClone));
    private readonly Button _delete = PageParts.Action(Loc.T(Str.LvGiftDelete));
    private readonly Button _revert = PageParts.Action(Loc.T(Str.LvGiftRevert));
    private readonly Dictionary<string, (TextBox Box, TextBlock Original, Button Reset)> _fields = new(StringComparer.Ordinal);
    private readonly Dictionary<int, CheckBox> _jobBoxes = [];
    private readonly Button _allJobs = PageParts.Action(Loc.T(Str.LvGiftJobsAll));
    private readonly TextBlock _jobsLine = new() { Foreground = Tokens.TextMuted, FontSize = Tokens.FontSizeCaption, TextWrapping = TextWrapping.Wrap };
    private readonly Button _jobsReset = PageParts.Action(Loc.T(Str.ItemEdReset));
    private readonly StackPanel _items = new() { Spacing = 6 };
    private readonly Button _add = PageParts.Action(Loc.T(Str.LvGiftAddItem), primary: true);
    private readonly TextBlock _itemsLine = new() { Foreground = Tokens.TextMuted, FontSize = Tokens.FontSizeCaption, TextWrapping = TextWrapping.Wrap };
    private readonly Dictionary<int, TextBox> _slotIds = [];
    private readonly Dictionary<int, TextBox> _slotCounts = [];
    private readonly Dictionary<int, TextBlock> _slotNames = [];
    private readonly Dictionary<int, Button> _slotPicks = [];
    private readonly Dictionary<int, Button> _slotRemoves = [];
    private readonly Dictionary<int, Button> _slotOpens = [];
    private readonly Dictionary<int, (GmPictureSlot Slot, Button Reset)> _slotViews = [];
    private readonly Border _pickCard;
    private readonly TextBlock _pickFor = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBox _pickSearch = GmKit.Box(Loc.T(Str.BoxEdPickSearchHint), 300);
    private readonly ListBox _pickList = new() { Height = 220, FontSize = Tokens.FontSizeCaption };
    private readonly Button _pickUse = PageParts.Action(Loc.T(Str.BoxEdPickUse), primary: true);
    private readonly Button _pickCancel = PageParts.Action(Loc.T(Str.BoxEdPickCancel));
    private readonly TextBlock _previewSender = new() { Foreground = Tokens.TextMuted, FontSize = Tokens.FontSizeCaption, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _previewTitle = new() { FontWeight = FontWeight.Bold, FontSize = Tokens.FontSizeBody + 2, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _previewMessage = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _previewFor = new() { Foreground = Tokens.TextMuted, FontSize = Tokens.FontSizeCaption, TextWrapping = TextWrapping.Wrap };
    private readonly StackPanel _previewItems = new() { Spacing = 4 };
    private readonly ComboBox _bulkField = new() { Height = GameSkin.ControlHeight + 5, MinHeight = 0, Width = 240 };
    private readonly ComboBox _bulkMode = new() { Height = GameSkin.ControlHeight + 5, MinHeight = 0, Width = 200 };
    private readonly TextBox _bulkAmount = GmKit.Box(Loc.T(Str.MonsterEdBulkAmount), 120);
    private readonly Button _bulkApply = PageParts.Action(Loc.T(Str.BoxEdBulkApply), primary: true);
    private readonly TextBlock _bulkInfo = new() { Foreground = Tokens.TextMuted, FontSize = Tokens.FontSizeCaption, TextWrapping = TextWrapping.Wrap };
    private readonly DescPreviewView _mailPreview;
    private IReadOnlyList<string> _jobLabels = [];
    private BoxEditorSession? _builtSession;
    private int? _builtFor;
    private string _builtStamp = string.Empty;
    private int _pickStamp = -1;
    private int _bulkStamp = -1;
    private bool _syncing;

    public LevelGiftsView(LevelGiftsModel model)
    {
        _model = model ?? throw new ArgumentNullException(nameof(model));
        _mailPreview = new DescPreviewView(model.DescPreview);
        Spacing = 12;
        _list.ItemTemplate = new FuncDataTemplate<GiftListItem>((item, _) => Row(item));
        _pickList.ItemTemplate = new FuncDataTemplate<ItemListItem>((item, _) => PickRow(item));
        _search.TextChanged += (_, _) =>
        {
            if (!_syncing)
            {
                _model.Query = _search.Text ?? string.Empty;
            }
        };
        _job.SelectionChanged += (_, _) =>
        {
            if (!_syncing && _job.SelectedIndex >= 0)
            {
                _model.JobFilter = _job.SelectedIndex == 0 ? null : _job.SelectedIndex;
            }
        };
        _from.TextChanged += (_, _) =>
        {
            if (!_syncing)
            {
                _model.MinLevel = ParseNumber(_from.Text);
            }
        };
        _to.TextChanged += (_, _) =>
        {
            if (!_syncing)
            {
                _model.MaxLevel = ParseNumber(_to.Text);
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
            if (!_syncing && _list.SelectedItem is GiftListItem item)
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
        _pickUse.Click += (_, _) => ChoosePicked();
        _pickList.DoubleTapped += (_, _) => ChoosePicked();
        _pickCancel.Click += (_, _) => _model.CancelPick();
        _new.Click += (_, _) => _model.NewGift(ParseNumber(_newLevel.Text) ?? _model.SelectedGift?.Level ?? 1);
        _clone.Click += (_, _) => _model.CloneSelected();
        _delete.Click += (_, _) => _model.DeleteSelected();
        _revert.Click += (_, _) => _model.RevertSelected();
        _add.Click += (_, _) => _model.BeginAdd();
        _allJobs.Click += (_, _) => _model.SetAllJobs();
        _jobsReset.Click += (_, _) => _model.RevertCell(BoxNames.GiftJobsField);
        _bulkMode.ItemsSource = new[] { BoxBulkMode.Percent, BoxBulkMode.Add, BoxBulkMode.Set }.Select(BoxesModel.ModeLabel).ToList();
        _bulkMode.SelectedIndex = 0;
        _bulkApply.Click += (_, _) => ApplyBulk();
        var finder = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        finder.Children.Add(_search);
        finder.Children.Add(_job);
        finder.Children.Add(_from);
        finder.Children.Add(_to);
        finder.Children.Add(_itemFilter);
        finder.Children.Add(_changedOnly);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        actions.Children.Add(_newLevel);
        actions.Children.Add(_new);
        actions.Children.Add(_clone);
        actions.Children.Add(_delete);
        actions.Children.Add(_revert);
        var bulk = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        bulk.Children.Add(_bulkField);
        bulk.Children.Add(_bulkMode);
        bulk.Children.Add(_bulkAmount);
        bulk.Children.Add(_bulkApply);
        var pickActions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        pickActions.Children.Add(_pickSearch);
        pickActions.Children.Add(_pickUse);
        pickActions.Children.Add(_pickCancel);
        _pickCard = PageParts.Card(Loc.T(Str.BoxEdPickCard), Loc.T(Str.BoxEdPickNote), _pickFor, pickActions, _pickList);
        var preview = new StackPanel { Spacing = 4 };
        preview.Children.Add(_previewTitle);
        preview.Children.Add(_previewSender);
        preview.Children.Add(_previewMessage);
        preview.Children.Add(_previewItems);
        preview.Children.Add(_previewFor);
        var jobsRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        jobsRow.Children.Add(_allJobs);
        jobsRow.Children.Add(_jobsReset);
        Children.Add(PageParts.Card(Loc.T(Str.BoxEdViewGifts), Loc.T(Str.LvGiftIntro), finder, _list, _count));
        Children.Add(_selectedLine);
        Children.Add(actions);
        Children.Add(_issues);
        Children.Add(_external);
        Children.Add(PageParts.Card(Loc.T(Str.LvGiftPreviewCard), Loc.T(Str.LvGiftPreviewNote), preview));
        Children.Add(PageParts.Card(Loc.T(Str.LvGiftMailCard), Loc.T(Str.LvGiftMailNote), BuildMailGrid()));
        Children.Add(PageParts.Card(Loc.T(Str.DescPrevCard), Loc.T(Str.DescPrevMailNote), _mailPreview));
        Children.Add(PageParts.Card(Loc.T(Str.LvGiftJobsCard), Loc.T(Str.LvGiftJobsNote), BuildJobsGrid(), _jobsLine, jobsRow));
        Children.Add(PageParts.Card(Loc.T(Str.LvGiftItemsCard), Loc.F(Str.LvGiftItemsNote, _model.SlotCount), _itemsLine, _items, _add));
        Children.Add(_pickCard);
        Children.Add(PageParts.Card(Loc.T(Str.LvGiftBulkCard), Loc.T(Str.LvGiftBulkNote), bulk, _bulkInfo));
        _model.Changed += OnChanged;
        Sync();
    }

    public DescPreviewView MailPreview => _mailPreview;

    public TextBox Search => _search;

    public ComboBox Job => _job;

    public TextBox FromLevel => _from;

    public TextBox ToLevel => _to;

    public TextBox ItemFilter => _itemFilter;

    public ListBox List => _list;

    public TextBox NewLevel => _newLevel;

    public Button NewButton => _new;

    public Button CloneButton => _clone;

    public Button DeleteButton => _delete;

    public Button RevertButton => _revert;

    public Button AddButton => _add;

    public Button AllJobsButton => _allJobs;

    public Banner IssuesBanner => _issues;

    public Banner ExternalBanner => _external;

    public TextBlock SelectedLine => _selectedLine;

    public TextBlock PreviewTitle => _previewTitle;

    public TextBlock PreviewSender => _previewSender;

    public TextBlock PreviewMessage => _previewMessage;

    public TextBlock PreviewFor => _previewFor;

    public Border PickCard => _pickCard;

    public ListBox PickList => _pickList;

    public Button PickUse => _pickUse;

    public ComboBox BulkField => _bulkField;

    public ComboBox BulkMode => _bulkMode;

    public TextBox BulkAmount => _bulkAmount;

    public Button BulkApplyButton => _bulkApply;

    public TextBlock BulkInfo => _bulkInfo;

    public TextBlock JobsLine => _jobsLine;

    public IReadOnlyDictionary<string, TextBox> FieldBoxes => _fields.ToDictionary(pair => pair.Key, pair => pair.Value.Box);

    public IReadOnlyDictionary<int, CheckBox> JobBoxes => _jobBoxes;

    public IReadOnlyDictionary<int, TextBox> SlotIds => _slotIds;

    public IReadOnlyDictionary<int, TextBox> SlotCounts => _slotCounts;

    public IReadOnlyDictionary<int, string> SlotNames => _slotNames.ToDictionary(pair => pair.Key, pair => pair.Value.Text ?? string.Empty);

    public IReadOnlyDictionary<int, Button> SlotPicks => _slotPicks;

    public IReadOnlyDictionary<int, Button> SlotRemoves => _slotRemoves;

    public IReadOnlyDictionary<int, Button> SlotOpens => _slotOpens;

    private static int? ParseNumber(string? text) => int.TryParse((text ?? string.Empty).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) ? number : null;

    private static void Place(Grid grid, Control control, int column, int row)
    {
        control.Margin = new Thickness(0, 0, 6, 3);
        Grid.SetColumn(control, column);
        Grid.SetRow(control, row);
        grid.Children.Add(control);
    }

    private Grid BuildMailGrid()
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("120,*,Auto") };
        var row = 0;
        foreach (var field in EditFields)
        {
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var name = field;
            Place(grid, new TextBlock { Text = LevelGiftsModel.FieldLabel(field), VerticalAlignment = VerticalAlignment.Center, FontSize = Tokens.FontSizeCaption }, 0, row);
            var multi = field == BoxNames.GiftMessageField;
            var box = new TextBox
            {
                MinHeight = 0,
                Height = multi ? 76 : GameSkin.ControlHeight,
                Padding = new Thickness(5, 2),
                FontSize = Tokens.FontSizeCaption,
                MaxWidth = 640,
                HorizontalAlignment = HorizontalAlignment.Left,
                Width = field == BoxNames.GiftLevelField ? 100 : field == BoxNames.GiftSenderField ? 220 : 560,
                TextWrapping = multi ? TextWrapping.Wrap : TextWrapping.NoWrap,
            };
            box.LostFocus += (_, _) => Commit(name, box);
            box.TextChanged += (_, _) => ShowMailPreview();
            box.KeyDown += (_, e) =>
            {
                if (e.Key == Key.Enter)
                {
                    Commit(name, box);
                }
            };
            var holder = new StackPanel { Spacing = 2 };
            holder.Children.Add(box);
            var original = new TextBlock { Foreground = Tokens.TextMuted, FontSize = Tokens.FontSizeCaption, TextWrapping = TextWrapping.Wrap, MaxWidth = 640, HorizontalAlignment = HorizontalAlignment.Left };
            holder.Children.Add(original);
            Place(grid, holder, 1, row);
            var reset = PageParts.Action(Loc.T(Str.ItemEdReset));
            reset.Click += (_, _) => _model.RevertCell(name);
            Place(grid, reset, 2, row);
            _fields[field] = (box, original, reset);
            row++;
        }

        return grid;
    }

    private Grid BuildJobsGrid()
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("220,140,140,140") };
        grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        for (var tier = 1; tier <= BoxNames.GiftJobTypes / BoxNames.GiftSpecies; tier++)
        {
            Place(grid, new TextBlock { Text = Loc.F(Str.FashionJobNumber, tier), FontWeight = FontWeight.SemiBold, Foreground = Tokens.TextMuted, FontSize = Tokens.FontSizeCaption }, tier, 0);
        }

        for (var species = 1; species <= BoxNames.GiftSpecies; species++)
        {
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var number = species;
            var label = new TextBlock { VerticalAlignment = VerticalAlignment.Center, FontSize = Tokens.FontSizeCaption };
            label.Tag = number;
            Place(grid, label, 0, species);
            for (var tier = 1; tier <= BoxNames.GiftJobTypes / BoxNames.GiftSpecies; tier++)
            {
                var type = BoxNames.TypeOf(number, tier);
                var box = new CheckBox { MinHeight = 0 };
                box.IsCheckedChanged += (_, _) =>
                {
                    if (_syncing)
                    {
                        return;
                    }

                    if (!_model.SetJob(type, box.IsChecked == true))
                    {
                        Sync();
                    }
                };
                _jobBoxes[type] = box;
                Place(grid, box, tier, species);
            }
        }

        _jobsGrid = grid;
        return grid;
    }

    private Grid? _jobsGrid;

    private Grid Row(GiftListItem? gift)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("60,40,*,120,*,Auto") };
        if (gift is null)
        {
            return grid;
        }

        var level = new TextBlock { Text = Loc.F(Str.LvGiftRowLevel, gift.Level), FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        var id = new TextBlock { Text = gift.Id.ToString(CultureInfo.InvariantCulture), Foreground = Tokens.TextMuted, VerticalAlignment = VerticalAlignment.Center };
        var title = new TextBlock { Text = (gift.IsClone ? "+ " : string.Empty) + gift.Title, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Foreground = gift.HasChanges ? Tokens.Accent : Tokens.TextPrimary };
        var sender = new TextBlock { Text = gift.Sender, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = Tokens.TextMuted, VerticalAlignment = VerticalAlignment.Center };
        var jobs = new TextBlock { Text = _model.JobSummary(gift.Mask), TextTrimming = TextTrimming.CharacterEllipsis, Foreground = Tokens.TextMuted, VerticalAlignment = VerticalAlignment.Center };
        var pictures = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
        foreach (var slot in gift.Items.Take(6))
        {
            pictures.Children.Add(new GmPictureSlot(() => _model.Art, 26, 1, _model.ItemInfo(slot.ItemId).Icon));
        }

        pictures.Children.Add(new TextBlock { Text = Loc.F(Str.LvGiftRowItems, gift.Items.Count), Foreground = Tokens.TextMuted, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) });
        Grid.SetColumn(id, 1);
        Grid.SetColumn(title, 2);
        Grid.SetColumn(sender, 3);
        Grid.SetColumn(jobs, 4);
        Grid.SetColumn(pictures, 5);
        grid.Children.Add(level);
        grid.Children.Add(id);
        grid.Children.Add(title);
        grid.Children.Add(sender);
        grid.Children.Add(jobs);
        grid.Children.Add(pictures);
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

    private void ChoosePicked()
    {
        if (_pickList.SelectedItem is ItemListItem chosen)
        {
            _model.Choose(chosen.Id);
        }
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
            Sync();
        }
    }

    private void CommitSlot(int slot, TextBox box, bool isItem)
    {
        if (_syncing || _model.Selected is null)
        {
            return;
        }

        var field = isItem ? BoxNames.GiftItemField(slot) : BoxNames.GiftCountField(slot);
        var text = box.Text ?? string.Empty;
        if (string.Equals(text, _model.Value(field), StringComparison.Ordinal))
        {
            return;
        }

        var stored = isItem ? _model.SetItem(slot, text) : _model.Edit(field, text);
        if (!stored)
        {
            Sync();
        }
    }

    private void ApplyBulk()
    {
        if (_bulkField.SelectedItem is not string label || _bulkMode.SelectedIndex < 0)
        {
            return;
        }

        var field = LevelGiftsModel.BulkFields.FirstOrDefault(candidate => LevelGiftsModel.FieldLabel(candidate) == label);
        if (field is not null)
        {
            _model.Bulk(field, (BoxBulkMode)_bulkMode.SelectedIndex, _bulkAmount.Text ?? string.Empty);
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

    public void Sync()
    {
        var was = _syncing;
        _syncing = true;
        var jobs = new List<string> { Loc.T(Str.LvGiftJobAll) };
        jobs.AddRange(_model.Jobs.Select(cell => cell.Label));
        if (!jobs.SequenceEqual(_jobLabels))
        {
            _jobLabels = jobs;
            _job.ItemsSource = jobs;
        }

        _job.SelectedIndex = _model.JobFilter is { } filter ? filter : 0;
        _list.ItemsSource = _model.Shown;
        _list.SelectedItem = _model.Selected is { } selected ? _model.Shown.FirstOrDefault(item => item.Id == selected) : null;
        SetText(_search, _model.Query);
        _changedOnly.IsChecked = _model.ChangedOnly;
        var bulkLabels = LevelGiftsModel.BulkFields.Select(LevelGiftsModel.FieldLabel).ToList();
        var bulkStamp = string.Join('|', bulkLabels).GetHashCode(StringComparison.Ordinal);
        if (bulkStamp != _bulkStamp)
        {
            var kept = _bulkField.SelectedItem as string;
            _bulkStamp = bulkStamp;
            _bulkField.ItemsSource = bulkLabels;
            _bulkField.SelectedIndex = Math.Max(0, kept is null ? 0 : bulkLabels.IndexOf(kept));
        }

        _syncing = was;
        _count.Text = Loc.F(Str.ItemEdCount, _model.Matches.Count, _model.Total) + (_model.Truncated ? " " + Loc.F(Str.ItemEdShownLimit, LevelGiftsModel.ShownLimit) : string.Empty) + (_model.Matches.Count == 0 && _model.HasGifts ? "  " + Loc.T(Str.LvGiftNone) : string.Empty);
        var gift = _model.SelectedGift;
        _selectedLine.Text = gift is null ? Loc.T(Str.LvGiftPick) : $"{gift.Id}  {Loc.F(Str.LvGiftRowLevel, gift.Level)}  {gift.Title}" + (gift.IsClone ? "  [" + Loc.T(Str.ItemEdCloneBadge) + "]" : string.Empty);
        BuildItems();
        Refresh();
        ShowPicker();
        _new.IsEnabled = _model.CanNew;
        _newLevel.IsEnabled = _model.CanNew;
        _clone.IsEnabled = _model.CanClone;
        _delete.IsEnabled = _model.CanDelete;
        _delete.IsVisible = _model.CanDelete;
        _revert.IsEnabled = _model.CanRevert;
        _add.IsEnabled = _model.CanAddItem;
        _add.IsVisible = gift is not null;
        _bulkApply.IsEnabled = !_model.Flow.Busy && _model.Matches.Count > 0 && _bulkField.SelectedItem is not null;
        _bulkInfo.Text = (_model.Matches.Count == 0 ? Loc.T(Str.LvGiftBulkNone) : Loc.F(Str.LvGiftBulkScope, _model.Matches.Count(match => !match.IsExternal))) + (_model.BulkText.Length > 0 ? "  " + _model.BulkText : string.Empty);
        PackCardsView.Show(_issues, BannerKind.Warning, _model.IssueText);
        PackCardsView.Show(_external, BannerKind.Info, _model.SelectedIsExternal ? Loc.T(Str.LvGiftFromPack) : string.Empty);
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

        var target = _model.PickTarget!;
        _pickFor.Text = target.Adding ? Loc.T(Str.LvGiftPickingAdd) : Loc.F(Str.LvGiftPickingFor, target.Slot + 1);
        var stamp = HashCode.Combine(_model.PickResults.Count, _model.PickResults.Count > 0 ? _model.PickResults[0].Id : 0, target.Slot, target.Adding);
        if (stamp != _pickStamp)
        {
            _pickStamp = stamp;
            _pickList.ItemsSource = _model.PickResults;
        }

        var was = _syncing;
        _syncing = true;
        SetText(_pickSearch, _model.PickQuery);
        _syncing = was;
    }

    private void BuildItems()
    {
        var key = _model.Selected;
        var gift = _model.SelectedGift;
        var stamp = gift is null ? string.Empty : string.Join(',', gift.Items.Select(item => item.Slot));
        if (key == _builtFor && ReferenceEquals(_builtSession, _model.Session) && stamp == _builtStamp)
        {
            return;
        }

        _builtFor = key;
        _builtSession = _model.Session;
        _builtStamp = stamp;
        _slotIds.Clear();
        _slotCounts.Clear();
        _slotNames.Clear();
        _slotPicks.Clear();
        _slotRemoves.Clear();
        _slotOpens.Clear();
        _slotViews.Clear();
        _items.Children.Clear();
        if (gift is null)
        {
            return;
        }

        foreach (var item in gift.Items)
        {
            _items.Children.Add(SlotLine(item.Slot));
        }

        if (gift.Items.Count == 0)
        {
            _items.Children.Add(new TextBlock { Text = Loc.T(Str.LvGiftItemsNone), Foreground = Tokens.TextMuted, FontSize = Tokens.FontSizeCaption });
        }
    }

    private Grid SlotLine(int slot)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("40,90,*,80,Auto,Auto,Auto,Auto") };
        var picture = new GmPictureSlot(() => _model.Art, 32, 1);
        var idBox = new TextBox { MinHeight = 0, Height = GameSkin.ControlHeight, Padding = new Thickness(5, 2), FontSize = Tokens.FontSizeCaption, Width = 80 };
        var name = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, FontSize = Tokens.FontSizeCaption, Margin = new Thickness(6, 0) };
        var countBox = new TextBox { MinHeight = 0, Height = GameSkin.ControlHeight, Padding = new Thickness(5, 2), FontSize = Tokens.FontSizeCaption, Width = 70 };
        idBox.LostFocus += (_, _) => CommitSlot(slot, idBox, true);
        idBox.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                CommitSlot(slot, idBox, true);
            }
        };
        countBox.LostFocus += (_, _) => CommitSlot(slot, countBox, false);
        countBox.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                CommitSlot(slot, countBox, false);
            }
        };
        _slotIds[slot] = idBox;
        _slotCounts[slot] = countBox;
        _slotNames[slot] = name;
        Place(grid, picture, 0, 0);
        Place(grid, idBox, 1, 0);
        Place(grid, name, 2, 0);
        Place(grid, countBox, 3, 0);
        var pick = PageParts.Action(Loc.T(Str.BoxEdPickItem));
        pick.Click += (_, _) => _model.BeginPick(slot);
        _slotPicks[slot] = pick;
        Place(grid, pick, 4, 0);
        var open = PageParts.Action(Loc.T(Str.MonsterEdOpenItem));
        open.Click += (_, _) => _model.OpenItem(_model.ItemValue(slot));
        _slotOpens[slot] = open;
        Place(grid, open, 5, 0);
        var remove = PageParts.Action(Loc.T(Str.BoxEdRemoveReward));
        remove.Click += (_, _) => _model.RemoveItem(slot);
        _slotRemoves[slot] = remove;
        Place(grid, remove, 6, 0);
        var reset = PageParts.Action(Loc.T(Str.ItemEdReset));
        reset.Click += (_, _) => _model.RevertSlot(slot);
        Place(grid, reset, 7, 0);
        _slotViews[slot] = (picture, reset);
        return grid;
    }

    private void Refresh()
    {
        var was = _syncing;
        _syncing = true;
        var gift = _model.SelectedGift;
        var locked = !_model.CanEdit;
        foreach (var field in EditFields)
        {
            var view = _fields[field];
            view.Box.IsEnabled = gift is not null && !_model.SelectedIsExternal;
            SetText(view.Box, gift is null ? string.Empty : _model.Value(field).Trim());
            var changed = _model.IsChanged(field);
            view.Box.Foreground = changed ? Tokens.Accent : Tokens.TextPrimary;
            view.Original.Text = changed ? _model.Original(field).Trim() : string.Empty;
            view.Reset.IsVisible = changed;
        }

        var mask = gift?.Mask ?? 0;
        foreach (var (type, box) in _jobBoxes)
        {
            box.IsChecked = (mask & (1 << (type - 1))) != 0;
            box.IsEnabled = !locked;
        }

        if (_jobsGrid is not null)
        {
            foreach (var label in _jobsGrid.Children.OfType<TextBlock>().Where(block => block.Tag is int))
            {
                label.Text = _model.Session?.SpeciesName((int)label.Tag!) is { Length: > 0 } found ? found : "#" + ((int)label.Tag!).ToString(CultureInfo.InvariantCulture);
            }
        }

        _jobsLine.Text = gift is null ? string.Empty : _model.JobSummary(mask);
        _jobsReset.IsVisible = _model.JobsChanged;
        _allJobs.IsEnabled = !locked;
        _itemsLine.Text = gift is not null && gift.Items.Count >= _model.SlotCount ? Loc.T(Str.LvGiftSlotsFull) : string.Empty;
        if (gift is not null)
        {
            foreach (var item in gift.Items)
            {
                if (!_slotIds.TryGetValue(item.Slot, out var idBox))
                {
                    continue;
                }

                var info = _model.ItemInfo(item.ItemId);
                SetText(idBox, _model.Value(BoxNames.GiftItemField(item.Slot)).Trim());
                SetText(_slotCounts[item.Slot], _model.Value(BoxNames.GiftCountField(item.Slot)).Trim());
                idBox.IsEnabled = !locked;
                _slotCounts[item.Slot].IsEnabled = !locked;
                idBox.Foreground = _model.IsChanged(BoxNames.GiftItemField(item.Slot)) ? Tokens.Accent : Tokens.TextPrimary;
                _slotCounts[item.Slot].Foreground = _model.IsChanged(BoxNames.GiftCountField(item.Slot)) ? Tokens.Accent : Tokens.TextPrimary;
                _slotNames[item.Slot].Text = info.Known ? info.Name : Loc.F(Str.BoxEdUnknownItem, item.ItemId);
                _slotNames[item.Slot].Foreground = info.Known ? Tokens.TextPrimary : Tokens.Warning;
                _slotViews[item.Slot].Slot.Show(info.Icon);
                _slotViews[item.Slot].Reset.IsVisible = _model.IsSlotChanged(item.Slot);
                _slotPicks[item.Slot].IsEnabled = !locked;
                _slotRemoves[item.Slot].IsEnabled = !locked;
                _slotOpens[item.Slot].IsEnabled = info.Known;
            }
        }

        _syncing = was;
        _previewTitle.Text = gift?.Title ?? string.Empty;
        _previewSender.Text = gift is null ? string.Empty : gift.Sender;
        _previewMessage.Text = gift?.Message ?? string.Empty;
        _previewFor.Text = gift is null ? string.Empty : Loc.F(Str.LvGiftPreviewFor, gift.Level, _model.JobSummary(gift.Mask));
        _previewItems.Children.Clear();
        if (gift is not null)
        {
            foreach (var item in gift.Items)
            {
                var info = _model.ItemInfo(item.ItemId);
                var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
                line.Children.Add(new GmPictureSlot(() => _model.Art, 28, 1, info.Icon));
                line.Children.Add(new TextBlock { Text = Loc.F(Str.LvGiftPreviewItem, info.Known ? info.Name : "#" + item.ItemId.ToString(CultureInfo.InvariantCulture), item.Count), VerticalAlignment = VerticalAlignment.Center, FontSize = Tokens.FontSizeCaption });
                _previewItems.Children.Add(line);
            }
        }

        ShowMailPreview();
    }

    private void ShowMailPreview()
    {
        if (_syncing || !_fields.TryGetValue(BoxNames.GiftSenderField, out var sender) || !_fields.TryGetValue(BoxNames.GiftTitleField, out var title) || !_fields.TryGetValue(BoxNames.GiftMessageField, out var message))
        {
            return;
        }

        _ = _model.ShowDescPreview(sender.Box.Text ?? string.Empty, title.Box.Text ?? string.Empty, message.Box.Text ?? string.Empty);
    }

    private static void SetText(TextBox box, string value)
    {
        if (!string.Equals(box.Text ?? string.Empty, value, StringComparison.Ordinal) && !box.IsFocused)
        {
            box.Text = value;
        }
    }
}
