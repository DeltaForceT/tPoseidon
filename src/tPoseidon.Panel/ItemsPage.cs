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

public sealed class ItemsSectionView : StackPanel
{
    public const int BrowseLimit = 160;

    private readonly ItemsModel _model;
    private readonly PackCardsView _pack;
    private readonly TextBox _search = GmKit.Box(Loc.T(Str.ItemEdSearchHint), 260);
    private readonly ComboBox _type = new() { Height = GameSkin.ControlHeight + 5, MinHeight = 0, Width = 150 };
    private readonly ComboBox _job = new() { Height = GameSkin.ControlHeight + 5, MinHeight = 0, Width = 140 };
    private readonly TextBox _minLevel = GmKit.Box(Loc.T(Str.ItemEdMinLevel), 90);
    private readonly TextBox _maxLevel = GmKit.Box(Loc.T(Str.ItemEdMaxLevel), 90);
    private readonly CheckBox _changedOnly = new() { Content = Loc.T(Str.ItemEdChangedOnly) };
    private readonly TextBlock _count = new() { Foreground = Tokens.TextMuted, FontSize = Tokens.FontSizeCaption };
    private readonly ListBox _list = new() { Height = 300, FontSize = Tokens.FontSizeCaption };
    private readonly Banner _note = new();
    private readonly Banner _issues = new();
    private readonly TextBlock _selectedLine = new() { FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
    private readonly Button _clone = PageParts.Action(Loc.T(Str.ItemEdClone), primary: true);
    private readonly Button _deleteClone = PageParts.Action(Loc.T(Str.ItemEdDeleteClone));
    private readonly Button _revertItem = PageParts.Action(Loc.T(Str.ItemEdRevertItem));
    private readonly Button _undo = PageParts.Action(Loc.T(Str.SkillEdUndo));
    private readonly Button _redo = PageParts.Action(Loc.T(Str.SkillEdRedo));
    private readonly Button _revertAll = PageParts.Action(Loc.T(Str.SkillEdRevertAll));
    private readonly TextBox _name = new() { MinHeight = 0, Height = GameSkin.ControlHeight, Width = 420, Padding = new Thickness(5, 2) };
    private readonly TextBox _description = new() { MinHeight = 0, Height = GameSkin.ControlHeight, Width = 640, Padding = new Thickness(5, 2) };
    private readonly TextBlock _descriptionNotes = new() { Foreground = Tokens.Warning, TextWrapping = TextWrapping.Wrap, FontSize = Tokens.FontSizeCaption };
    private readonly DescPreviewView _descPreview;
    private readonly TextBlock _descriptionWidth = new() { Foreground = Tokens.TextMuted, FontSize = Tokens.FontSizeCaption };
    private readonly StackPanel _details = new() { Spacing = 8 };
    private readonly StackPanel _fields = new() { Spacing = 4 };
    private readonly StackPanel _iconCard = new() { Spacing = 8 };
    private readonly GmPictureSlot _iconSlot;
    private readonly ComboBox _iconFile = new() { Height = GameSkin.ControlHeight + 5, MinHeight = 0, Width = 260 };
    private readonly TextBox _iconBundle = GmKit.Box(Loc.T(Str.ItemEdIconBundle), 110);
    private readonly WrapPanel _browse = new();
    private readonly Button _import = PageParts.Action(Loc.T(Str.ItemEdIconImport));
    private readonly Button _importDetail = PageParts.Action(Loc.T(Str.PictureImportItemDetail));
    private readonly Button _importShop = PageParts.Action(Loc.T(Str.PictureImportItemShop));
    private readonly TextBlock _detailLine = new() { Foreground = Tokens.TextMuted, FontSize = Tokens.FontSizeCaption };
    private readonly TextBlock _shopLine = new() { Foreground = Tokens.TextMuted, FontSize = Tokens.FontSizeCaption };
    private readonly ContentControl _importHost = new();
    private readonly StackPanel _usage = new() { Spacing = 4 };
    private readonly TextBlock _diff = new() { FontSize = Tokens.FontSizeCaption, TextWrapping = TextWrapping.Wrap };
    private readonly Dictionary<string, FieldGrid> _grids = new(StringComparer.Ordinal);
    private Dictionary<string, TextBox> _boxes = new(StringComparer.Ordinal);
    private Dictionary<string, (TextBlock Original, Button Reset)> _marks = new(StringComparer.Ordinal);
    private List<(string Field, TextBlock Cell)> _readOnly = [];
    private IReadOnlyList<string> _typeLabels = [];
    private readonly DeferredSync _deferred;
    private ItemKey? _builtFor;
    private ItemEditorSession? _builtSession;
    private string? _browseFile;
    private ItemKey? _browsedFor;
    private int _browseToken;
    private string? _browseShown;
    private tPoseidon.Core.ClientArt.ClientArtLibrary? _browseLibrary;
    private int _usageStamp = -1;
    private bool _syncing;

    public ItemsSectionView(ItemsModel model)
    {
        _model = model ?? throw new ArgumentNullException(nameof(model));
        _deferred = new DeferredSync(Sync);
        _pack = new PackCardsView(model.Flow, () => model.IsLoaded && model.Session is not null, model.RestoreBackupAsync);
        _iconSlot = new GmPictureSlot(() => _model.Art, 56, 2);
        _descPreview = new DescPreviewView(model.DescPreview);
        Spacing = 12;
        _list.ItemTemplate = new FuncDataTemplate<ItemListItem>((item, _) => Row(item));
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
        _undo.Click += (_, _) => _model.Undo();
        _redo.Click += (_, _) => _model.Redo();
        _revertAll.Click += (_, _) => _model.RevertAll();
        _import.IsEnabled = false;
        _importDetail.IsEnabled = false;
        _importShop.IsEnabled = false;
        _import.Click += async (_, _) => await OpenImportAsync(ItemPictureSlot.Icon).ConfigureAwait(true);
        _importDetail.Click += async (_, _) => await OpenImportAsync(ItemPictureSlot.Detail).ConfigureAwait(true);
        _importShop.Click += async (_, _) => await OpenImportAsync(ItemPictureSlot.Shop).ConfigureAwait(true);
        Wire(_name, ItemEditorSession.NameField);
        Wire(_description, ItemEditorSession.CommentField);
        _description.TextChanged += (_, _) =>
        {
            ShowDescriptionNotes();
            ShowDescPreview();
        };
        _name.TextChanged += (_, _) => ShowDescPreview();
        _iconFile.SelectionChanged += (_, _) =>
        {
            if (!_syncing && _iconFile.SelectedItem is string file)
            {
                _browseFile = file;
                _ = BrowseAsync();
            }
        };
        _iconBundle.LostFocus += (_, _) => CommitIconNumber();
        _iconBundle.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                CommitIconNumber();
            }
        };
        var finder = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        finder.Children.Add(_search);
        finder.Children.Add(_type);
        finder.Children.Add(_job);
        finder.Children.Add(_minLevel);
        finder.Children.Add(_maxLevel);
        finder.Children.Add(_changedOnly);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        actions.Children.Add(_clone);
        actions.Children.Add(_deleteClone);
        actions.Children.Add(_revertItem);
        var edits = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        edits.Children.Add(_undo);
        edits.Children.Add(_redo);
        edits.Children.Add(_revertAll);
        BuildDetails();
        BuildIconCard();
        Children.Add(_note);
        Children.Add(PageParts.Card(Loc.T(Str.GameDataItems), null, finder, _list, _count));
        Children.Add(_selectedLine);
        Children.Add(actions);
        Children.Add(_issues);
        Children.Add(PageParts.Card(Loc.T(Str.ItemEdDetailsCard), null, _details));
        Children.Add(PageParts.Card(Loc.T(Str.DescPrevCard), Loc.T(Str.DescPrevItemNote), _descPreview));
        Children.Add(PageParts.Card(Loc.T(Str.ItemEdIconCard), null, _iconCard));
        Children.Add(PageParts.Card(Loc.T(Str.ItemEdFieldsCard), Loc.T(Str.ItemEdFieldsNote), _fields));
        Children.Add(PageParts.Card(Loc.T(Str.ItemEdUsageCard), Loc.T(Str.ItemEdUsageNote), _usage));
        Children.Add(edits);
        Children.Add(_pack);
        Children.Add(PageParts.Card(Loc.T(Str.SkillEdDiffCard), null, _diff));
        _model.Changed += OnChanged;
        Sync();
    }

    public DescPreviewView DescPreview => _descPreview;

    public PackCardsView Pack => _pack;

    public TextBox Search => _search;

    public ListBox List => _list;

    public Button CloneButton => _clone;

    public Button DeleteCloneButton => _deleteClone;

    public Button RevertItemButton => _revertItem;

    public Button ImportButton => _import;

    public Button ImportDetailButton => _importDetail;

    public Button ImportShopButton => _importShop;

    public PictureImportView? ImportView => _importHost.Content as PictureImportView;

    public TextBlock DetailLine => _detailLine;

    public TextBlock ShopLine => _shopLine;

    public async Task OpenImportAsync(ItemPictureSlot slot)
    {
        if (_model.ImportModel(slot) is not { } import)
        {
            return;
        }

        var view = new PictureImportView(import, () => _model.Art);
        view.Picked += picture =>
        {
            _model.SetPicture(slot, picture.File, tPoseidon.Core.Content.ImportedPictureCatalog.Bundle);
            _model.RefreshImported();
            _browseFile = picture.File;
            _ = BrowseAsync();
        };
        _importHost.Content = view;
        var current = _model.PictureOf(slot);
        await view.OpenAsync(current is { File.Length: > 0 } ? GmArt.Icon(current.File, current.Bundle) : null).ConfigureAwait(true);
    }

    public Banner NoteBanner => _note;

    public Banner IssuesBanner => _issues;

    public TextBox NameBox => _name;

    public TextBox DescriptionBox => _description;

    public TextBlock DescriptionNotes => _descriptionNotes;

    public TextBlock DiffLine => _diff;

    public StackPanel Fields => _fields;

    public StackPanel UsagePanel => _usage;

    public WrapPanel Browse => _browse;

    public IReadOnlyDictionary<string, TextBox> FieldBoxes => _boxes;

    public Task BrowseReady { get; private set; } = Task.CompletedTask;

    private static int? ParseLevel(string? text) => int.TryParse((text ?? string.Empty).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var level) ? level : null;

    private Grid Row(ItemListItem? item)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("40,70,*,110,60") };
        if (item is null)
        {
            return grid;
        }

        var slot = new GmPictureSlot(() => _model.Art, 32, 1, item.IconFile.Length > 0 ? GmArt.Icon(item.IconFile, item.IconBundle) : null);
        var id = new TextBlock { Text = item.Id.ToString(CultureInfo.InvariantCulture), Foreground = Tokens.TextMuted, VerticalAlignment = VerticalAlignment.Center };
        var name = new TextBlock { Text = (item.IsClone ? "+ " : string.Empty) + item.Name, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Foreground = item.HasChanges ? Tokens.Accent : Tokens.TextPrimary };
        var type = new TextBlock { Text = ItemsModel.TypeLabel(item.Type), Foreground = Tokens.TextMuted, VerticalAlignment = VerticalAlignment.Center };
        var level = new TextBlock { Text = "Lv " + item.MinLevel.ToString(CultureInfo.InvariantCulture), Foreground = Tokens.TextMuted, VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(id, 1);
        Grid.SetColumn(name, 2);
        Grid.SetColumn(type, 3);
        Grid.SetColumn(level, 4);
        grid.Children.Add(slot);
        grid.Children.Add(id);
        grid.Children.Add(name);
        grid.Children.Add(type);
        grid.Children.Add(level);
        return grid;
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

    private void BuildDetails()
    {
        _details.Children.Add(new TextBlock { Text = Loc.T(Str.ItemEdNameLabel), Foreground = Tokens.TextMuted });
        _details.Children.Add(_name);
        _details.Children.Add(new TextBlock { Text = Loc.T(Str.ItemEdDescriptionLabel), Foreground = Tokens.TextMuted });
        _details.Children.Add(_description);
        _details.Children.Add(_descriptionWidth);
        _details.Children.Add(_descriptionNotes);
    }

    private void BuildIconCard()
    {
        var pick = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        pick.Children.Add(_iconSlot);
        pick.Children.Add(_iconFile);
        pick.Children.Add(_iconBundle);
        var scroll = new ScrollViewer { Height = 150, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled, Content = _browse };
        _iconCard.Children.Add(pick);
        _iconCard.Children.Add(new TextBlock { Text = Loc.T(Str.ItemEdIconPick), Foreground = Tokens.TextMuted, FontSize = Tokens.FontSizeCaption });
        _iconCard.Children.Add(scroll);
        var import = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        import.Children.Add(_import);
        import.Children.Add(_importDetail);
        import.Children.Add(_importShop);
        _iconCard.Children.Add(import);
        _iconCard.Children.Add(new TextBlock { Text = Loc.T(Str.ItemEdIconImportNote), Foreground = Tokens.TextMuted, FontSize = Tokens.FontSizeCaption, TextWrapping = TextWrapping.Wrap });
        _iconCard.Children.Add(_detailLine);
        _iconCard.Children.Add(_shopLine);
        _iconCard.Children.Add(_importHost);
    }

    private void CommitIconNumber()
    {
        if (_syncing || _model.Selected is null || _model.SelectedItem is not { } item)
        {
            return;
        }

        var file = _browseFile ?? item.IconFile;
        if (file.Length > 0 && int.TryParse((_iconBundle.Text ?? string.Empty).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var bundle) && (bundle != item.IconBundle || !string.Equals(file, item.IconFile, StringComparison.OrdinalIgnoreCase)))
        {
            _model.SetIcon(file, bundle);
        }
    }

    private void OnChanged()
    {
        if (_model.Scope != ItemScope.All)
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

    private void Sync()
    {
        _deferred.Ran();
        _syncing = true;
        var types = new List<string> { Loc.T(Str.ItemEdTypeAll) };
        types.AddRange(_model.Types.Select(ItemsModel.TypeLabel));
        if (!types.SequenceEqual(_typeLabels))
        {
            _typeLabels = types;
            _type.ItemsSource = types;
        }

        _type.SelectedIndex = _model.TypeFilter is { } filter ? _model.Types.ToList().IndexOf(filter) + 1 : 0;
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
        _syncing = false;
        _count.Text = Loc.F(Str.ItemEdCount, _model.Matches.Count, _model.Total) + (_model.Truncated ? " " + Loc.F(Str.ItemEdShownLimit, ItemsModel.ShownLimit) : string.Empty);
        var item = _model.SelectedItem;
        _selectedLine.Text = item is null ? Loc.T(Str.ItemEdPick) : $"{item.Id}  {item.Name}" + (item.IsClone ? "  [" + Loc.T(Str.ItemEdCloneBadge) + "]" : string.Empty);
        BuildFields();
        Refresh();
        _clone.IsEnabled = _model.CanClone;
        _deleteClone.IsEnabled = _model.CanDeleteClone;
        _deleteClone.IsVisible = _model.CanDeleteClone;
        _revertItem.IsEnabled = _model.CanRevertItem;
        _undo.IsEnabled = _model.CanUndo;
        _redo.IsEnabled = _model.CanRedo;
        _revertAll.IsEnabled = _model.CanRevertAll;
        _pack.Sync();
        _diff.Text = _model.DiffLines.Count == 0 ? Loc.T(Str.SkillEdDiffNone) : string.Join('\n', _model.DiffLines.Take(200));
        PackCardsView.Show(_note, BannerKind.Warning, _model.NoteText);
        PackCardsView.Show(_issues, BannerKind.Warning, _model.IssueText);
        ShowUsage();
    }

    private void BuildFields()
    {
        var key = _model.Selected;
        if (key == _builtFor && ReferenceEquals(_builtSession, _model.Session))
        {
            return;
        }

        if (!ReferenceEquals(_builtSession, _model.Session))
        {
            _grids.Clear();
            _fields.Children.Clear();
        }

        _builtFor = key;
        _builtSession = _model.Session;
        _browseFile = null;
        foreach (var grid in _grids.Values)
        {
            grid.Root.IsVisible = false;
        }

        if (key is null)
        {
            _boxes = new Dictionary<string, TextBox>(StringComparer.Ordinal);
            _marks = new Dictionary<string, (TextBlock Original, Button Reset)>(StringComparer.Ordinal);
            _readOnly = [];
            return;
        }

        if (!_grids.TryGetValue(key.Table, out var built))
        {
            built = CreateGrid();
            _grids[key.Table] = built;
            _fields.Children.Add(built.Root);
        }

        _boxes = built.Boxes;
        _marks = built.Marks;
        _readOnly = built.ReadOnly;
        built.Root.IsVisible = true;
    }

    private FieldGrid CreateGrid()
    {
        var boxes = new Dictionary<string, TextBox>(StringComparer.Ordinal);
        var marks = new Dictionary<string, (TextBlock Original, Button Reset)>(StringComparer.Ordinal);
        var readOnly = new List<(string Field, TextBlock Cell)>();
        var grid = new Grid();
        grid.ColumnDefinitions = new ColumnDefinitions("220,220,220,Auto");
        grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        Place(grid, new TextBlock { Text = Loc.T(Str.ItemEdColumnField), FontWeight = FontWeight.SemiBold, Foreground = Tokens.TextMuted }, 0, 0);
        Place(grid, new TextBlock { Text = Loc.T(Str.ItemEdColumnOriginal), FontWeight = FontWeight.SemiBold, Foreground = Tokens.TextMuted }, 1, 0);
        Place(grid, new TextBlock { Text = Loc.T(Str.ItemEdColumnValue), FontWeight = FontWeight.SemiBold, Foreground = Tokens.TextMuted }, 2, 0);
        var row = 1;
        foreach (var column in _model.Columns.Where(column => column.Name is not (ItemEditorSession.NameField or ItemEditorSession.CommentField)).OrderBy(column => column.Name == ItemCashRewards.Field ? 0 : 1))
        {
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var label = new TextBlock { Text = column.Name, VerticalAlignment = VerticalAlignment.Center, FontSize = Tokens.FontSizeCaption };
            if (column.Name == ItemCashRewards.Field)
            {
                label.Text = Loc.T(Str.ItemEdMyShopCash);
                label.TextWrapping = TextWrapping.Wrap;
                Avalonia.Controls.ToolTip.SetTip(label, Loc.T(Str.ItemEdMyShopCashHint));
            }

            Place(grid, label, 0, row);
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
                var shown = new TextBlock { Foreground = Tokens.TextPrimary, VerticalAlignment = VerticalAlignment.Center, FontSize = Tokens.FontSizeCaption };
                Place(grid, shown, 2, row);
                readOnly.Add((column.Name, shown));
            }

            row++;
        }

        return new FieldGrid(new ScrollViewer { MaxHeight = 520, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto, Content = grid }, boxes, marks, readOnly);
    }

    private sealed record FieldGrid(Control Root, Dictionary<string, TextBox> Boxes, Dictionary<string, (TextBlock Original, Button Reset)> Marks, List<(string Field, TextBlock Cell)> ReadOnly);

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
        var has = _model.Selected is not null;
        _name.IsEnabled = has;
        _description.IsEnabled = has;
        SetText(_name, _model.Value(ItemEditorSession.NameField));
        SetText(_description, _model.Value(ItemEditorSession.CommentField));
        _name.Foreground = _model.IsChanged(ItemEditorSession.NameField) ? Tokens.Accent : Tokens.TextPrimary;
        _description.Foreground = _model.IsChanged(ItemEditorSession.CommentField) ? Tokens.Accent : Tokens.TextPrimary;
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

        var icon = _model.SelectedItem;
        var canImport = has && _model.CanImport;
        _import.IsEnabled = canImport;
        _importDetail.IsEnabled = canImport;
        _importShop.IsEnabled = canImport;
        ShowPictureLine(_detailLine, Str.PictureImportDetailLine, ItemPictureSlot.Detail);
        ShowPictureLine(_shopLine, Str.PictureImportShopLine, ItemPictureSlot.Shop);
        _iconBundle.Text = icon is null ? string.Empty : icon.IconBundle.ToString(CultureInfo.InvariantCulture);
        _iconSlot.Show(icon is { IconFile.Length: > 0 } ? GmArt.Icon(icon.IconFile, icon.IconBundle) : null);
        var files = _model.IconFiles;
        if (_iconFile.ItemCount != files.Count)
        {
            _iconFile.ItemsSource = files;
        }

        var shownFile = _browseFile ?? icon?.IconFile;
        _iconFile.SelectedItem = shownFile is null ? null : files.FirstOrDefault(file => string.Equals(file, shownFile, StringComparison.OrdinalIgnoreCase));
        _syncing = was;
        ShowDescriptionNotes();
        ShowDescPreview();
        if (has && _model.Selected != _browsedFor)
        {
            _browsedFor = _model.Selected;
            _browseFile ??= icon?.IconFile;
            _ = BrowseAsync(force: false);
        }
    }

    private void ShowPictureLine(TextBlock line, Str text, ItemPictureSlot slot)
    {
        var picture = _model.PictureOf(slot);
        line.Text = picture is { File.Length: > 0 } ? Loc.F(text, picture.File, picture.Bundle) : string.Empty;
        line.Foreground = _model.PictureChanged(slot) ? Tokens.Accent : Tokens.TextMuted;
    }

    private void ShowDescPreview()
    {
        if (!_syncing)
        {
            _ = _model.ShowDescPreview(_name.Text ?? string.Empty, _description.Text ?? string.Empty);
        }
    }

    private void ShowDescriptionNotes()
    {
        if (_model.Selected is null)
        {
            _descriptionNotes.Text = string.Empty;
            _descriptionWidth.Text = string.Empty;
            return;
        }

        var text = _description.Text ?? string.Empty;
        _descriptionNotes.Text = string.Join('\n', _model.CheckText(ItemEditorSession.CommentField, text).Concat(_model.CheckText(ItemEditorSession.NameField, _name.Text ?? string.Empty)));
        _descriptionWidth.Text = _model.Measure(text) is { } width ? Loc.F(Str.ItemEdWidthLine, width) : string.Empty;
    }

    private static void SetText(TextBox box, string value)
    {
        if (!string.Equals(box.Text ?? string.Empty, value, StringComparison.Ordinal) && !box.IsFocused)
        {
            box.Text = value;
        }
    }

    private Task BrowseAsync(bool force = true)
    {
        var file = _browseFile;
        if (!force && file is { Length: > 0 } && string.Equals(file, _browseShown, StringComparison.OrdinalIgnoreCase) && ReferenceEquals(_model.Art, _browseLibrary))
        {
            return BrowseReady;
        }

        var token = ++_browseToken;
        _browseShown = file;
        _browseLibrary = _model.Art;
        _browse.Children.Clear();
        if (string.IsNullOrEmpty(file) || _model.Art is not { } library)
        {
            BrowseReady = Task.CompletedTask;
            return BrowseReady;
        }

        BrowseReady = LoadPicturesAsync(library, file, token);
        return BrowseReady;
    }

    private async Task LoadPicturesAsync(tPoseidon.Core.ClientArt.ClientArtLibrary library, string file, int token)
    {
        const int Batch = 16;
        var count = Math.Min(BrowseLimit, await Task.Run(() => library.BundleCount(file)).ConfigureAwait(true));
        for (var first = 0; first < count; first += Batch)
        {
            var from = first;
            var pictures = await Task.Run(() =>
            {
                var loaded = new List<(int Number, tPoseidon.Core.ClientArt.ClientPicture? Picture)>();
                for (var frame = from; frame < Math.Min(count, from + Batch); frame++)
                {
                    loaded.Add((frame, library.Icon(file, frame)));
                }

                return loaded;
            }).ConfigureAwait(true);
            if (token != _browseToken)
            {
                return;
            }

            foreach (var (number, picture) in pictures)
            {
                if (picture is null)
                {
                    return;
                }

                var image = new Image { Source = GmBitmaps.Of(picture), Width = Math.Max(32, picture.Width), Height = Math.Max(32, picture.Height), Stretch = Stretch.None };
                Avalonia.Media.RenderOptions.SetBitmapInterpolationMode(image, Avalonia.Media.Imaging.BitmapInterpolationMode.None);
                var button = new Button { Content = image, Padding = new Thickness(2), Margin = new Thickness(2), MinHeight = 0, MinWidth = 0 };
                ToolTip.SetTip(button, number.ToString(CultureInfo.InvariantCulture));
                var chosen = number;
                button.Click += (_, _) => _model.SetIcon(file, chosen);
                _browse.Children.Add(button);
            }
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
}

internal static class ItemUsageLines
{
    public static void Fill(StackPanel panel, ItemsModel model)
    {
        panel.Children.Clear();
        if (model.Selected is null)
        {
            return;
        }

        if (!model.UsageReady)
        {
            panel.Children.Add(new TextBlock { Text = Loc.T(Str.ItemEdUsageLoading), Foreground = Tokens.TextMuted });
            return;
        }

        if (model.Usage.Count == 0)
        {
            panel.Children.Add(new TextBlock { Text = Loc.T(Str.ItemEdUsageNone), Foreground = Tokens.TextMuted });
            return;
        }

        foreach (var usage in model.Usage)
        {
            var kind = ItemsModel.KindLabel(usage.Kind);
            var line = usage.Detail.Length == 0 ? Loc.F(Str.ItemEdUsageLineShort, kind, usage.Where) : Loc.F(Str.ItemEdUsageLine, kind, usage.Where, usage.Detail);
            var text = new TextBlock { Text = line, FontSize = Tokens.FontSizeCaption, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
            if (usage.MonsterId == 0 && usage.RecipeTable.Length == 0 && usage.Section.Length == 0 && usage.Seller is null && usage.MyShopCode == 0 && usage.BoxId == 0 && usage.LevelGiftId == 0 && usage.SkillId == 0)
            {
                panel.Children.Add(text);
                continue;
            }

            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            var open = PageParts.Action(Loc.T(usage.Section.Length > 0 ? Str.GameDataOpenSection : usage.SkillId != 0 ? Str.SkillMasterOpenSkill : usage.Seller is not null ? Str.ShopsHubOpenSeller : usage.MyShopCode != 0 ? Str.ShopsHubOpenMyShop : usage.LevelGiftId > 0 ? Str.BoxEdOpenGift : usage.BoxId > 0 ? Str.BoxEdOpenBox : usage.RecipeTable.Length > 0 ? Str.RecipeEdOpenRecipe : Str.MonsterEdOpenMonster));
            var section = usage.Section;
            var sectionTable = usage.SectionTable;
            var sectionId = usage.SectionId;
            var seller = usage.Seller;
            var myShopCode = usage.MyShopCode;
            var monsterId = usage.MonsterId;
            var recipeTable = usage.RecipeTable;
            var recipeId = usage.RecipeId;
            var boxId = usage.BoxId;
            var giftId = usage.LevelGiftId;
            var skillId = usage.SkillId;
            open.Click += (_, _) =>
            {
                if (section.Length > 0)
                {
                    model.OpenTarget(section, sectionTable, sectionId);
                }
                else if (skillId != 0)
                {
                    model.OpenSkill(skillId);
                }
                else if (seller is not null)
                {
                    model.OpenShop(seller);
                }
                else if (myShopCode != 0)
                {
                    model.OpenMyShop(myShopCode);
                }
                else if (giftId > 0)
                {
                    model.OpenLevelGift(giftId);
                }
                else if (boxId > 0)
                {
                    model.OpenBox(boxId);
                }
                else if (recipeTable.Length > 0)
                {
                    model.OpenRecipe(recipeTable, recipeId);
                }
                else
                {
                    model.OpenMonster(monsterId);
                }
            };
            row.Children.Add(text);
            row.Children.Add(open);
            panel.Children.Add(row);
        }
    }
}
