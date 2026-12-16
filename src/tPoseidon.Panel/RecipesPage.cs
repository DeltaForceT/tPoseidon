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

public sealed class RecipesSectionView : StackPanel
{
    private readonly RecipesModel _model;
    private readonly PackCardsView _pack;
    private readonly TextBox _search = GmKit.Box(Loc.T(Str.RecipeEdSearchHint), 260);
    private readonly ComboBox _family = new() { Height = GameSkin.ControlHeight + 5, MinHeight = 0, Width = 200 };
    private readonly TextBox _minLevel = GmKit.Box(Loc.T(Str.ItemEdMinLevel), 90);
    private readonly TextBox _maxLevel = GmKit.Box(Loc.T(Str.ItemEdMaxLevel), 90);
    private readonly TextBox _itemFilter = GmKit.Box(Loc.T(Str.RecipeEdItemFilterHint), 110);
    private readonly CheckBox _changedOnly = new() { Content = Loc.T(Str.ItemEdChangedOnly) };
    private readonly TextBlock _count = new() { Foreground = Tokens.TextMuted, FontSize = Tokens.FontSizeCaption };
    private readonly ListBox _list = new() { Height = 300, FontSize = Tokens.FontSizeCaption };
    private readonly Banner _note = new();
    private readonly Banner _issues = new();
    private readonly Banner _external = new();
    private readonly TextBlock _selectedLine = new() { FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
    private readonly Button _clone = PageParts.Action(Loc.T(Str.RecipeEdClone), primary: true);
    private readonly Button _deleteClone = PageParts.Action(Loc.T(Str.RecipeEdDeleteClone));
    private readonly Button _revertRecipe = PageParts.Action(Loc.T(Str.RecipeEdRevertRecipe));
    private readonly Button _undo = PageParts.Action(Loc.T(Str.SkillEdUndo));
    private readonly Button _redo = PageParts.Action(Loc.T(Str.SkillEdRedo));
    private readonly Button _revertAll = PageParts.Action(Loc.T(Str.SkillEdRevertAll));
    private readonly StackPanel _details = new() { Spacing = 8 };
    private readonly StackPanel _makes = new() { Spacing = 6 };
    private readonly StackPanel _needs = new() { Spacing = 6 };
    private readonly StackPanel _terms = new() { Spacing = 8 };
    private readonly StackPanel _offers = new() { Spacing = 6 };
    private readonly ComboBox _offerChoice = new() { Height = GameSkin.ControlHeight + 5, MinHeight = 0, Width = 300 };
    private readonly Button _offerAdd = PageParts.Action(Loc.T(Str.RecipeEdOfferAdd));
    private int _offerStamp = -1;
    private readonly StackPanel _preview = new() { Spacing = 8 };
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
    private readonly ComboBox _bulkMode = new() { Height = GameSkin.ControlHeight + 5, MinHeight = 0, Width = 200 };
    private readonly TextBox _bulkAmount = GmKit.Box(Loc.T(Str.MonsterEdBulkAmount), 120);
    private readonly Button _bulkApply = PageParts.Action(Loc.T(Str.RecipeEdBulkApply), primary: true);
    private readonly TextBlock _bulkInfo = new() { Foreground = Tokens.TextMuted, FontSize = Tokens.FontSizeCaption, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _diff = new() { FontSize = Tokens.FontSizeCaption, TextWrapping = TextWrapping.Wrap };
    private readonly Dictionary<string, TextBox> _boxes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, TextBox> _textBoxes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, TextBox> _slotBoxes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, TextBox> _countBoxes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Button> _pickButtons = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Button> _clearButtons = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Button> _openButtons = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (TextBlock Original, Button Reset)> _marks = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (GmPictureSlot Slot, TextBlock Name, Button Reset)> _slotViews = new(StringComparer.Ordinal);
    private IReadOnlyList<string> _familyLabels = [];
    private RecipeRef? _builtFor;
    private RecipeEditorSession? _builtSession;
    private int _pickStamp = -1;
    private int _bulkStamp = -1;
    private bool _syncing;

    public RecipesSectionView(RecipesModel model)
    {
        _model = model ?? throw new ArgumentNullException(nameof(model));
        _pack = new PackCardsView(model.Flow, () => model.IsLoaded && model.Session is not null, model.RestoreBackupAsync);
        _previewSlot = new GmPictureSlot(() => _model.Art, 64, 2);
        Spacing = 12;
        _list.ItemTemplate = new FuncDataTemplate<RecipeListItem>((item, _) => Row(item));
        _pickList.ItemTemplate = new FuncDataTemplate<ItemListItem>((item, _) => PickRow(item));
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
            if (!_syncing && _list.SelectedItem is RecipeListItem item)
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
        _clone.Click += (_, _) => _model.CloneSelected();
        _deleteClone.Click += (_, _) => _model.DeleteSelectedClone();
        _revertRecipe.Click += (_, _) => _model.RevertRecipe();
        _undo.Click += (_, _) => _model.Undo();
        _redo.Click += (_, _) => _model.Redo();
        _revertAll.Click += (_, _) => _model.RevertAll();
        _bulkMode.ItemsSource = new[] { RecipeBulkMode.Percent, RecipeBulkMode.Add, RecipeBulkMode.Set }.Select(RecipesModel.ModeLabel).ToList();
        _bulkMode.SelectedIndex = 0;
        _bulkApply.Click += (_, _) => ApplyBulk();
        var finder = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        finder.Children.Add(_search);
        finder.Children.Add(_family);
        finder.Children.Add(_minLevel);
        finder.Children.Add(_maxLevel);
        finder.Children.Add(_itemFilter);
        finder.Children.Add(_changedOnly);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        actions.Children.Add(_clone);
        actions.Children.Add(_deleteClone);
        actions.Children.Add(_revertRecipe);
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
        var offerAdd = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        offerAdd.Children.Add(_offerChoice);
        offerAdd.Children.Add(_offerAdd);
        _offerAdd.Click += (_, _) =>
        {
            if (_offerChoice.SelectedItem is string table)
            {
                _model.Offer(table);
            }
        };
        var pickActions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        pickActions.Children.Add(_pickSearch);
        pickActions.Children.Add(_pickUse);
        pickActions.Children.Add(_pickCancel);
        _pickCard = PageParts.Card(Loc.T(Str.RecipeEdPickCard), Loc.T(Str.RecipeEdPickNote), _pickFor, pickActions, _pickList);
        Children.Add(_note);
        Children.Add(PageParts.Card(Loc.T(Str.GameDataRecipes), Loc.T(Str.RecipeEdIntro), finder, _list, _count));
        Children.Add(_selectedLine);
        Children.Add(actions);
        Children.Add(_issues);
        Children.Add(_external);
        Children.Add(PageParts.Card(Loc.T(Str.RecipeEdPreviewCard), Loc.T(Str.RecipeEdPreviewNote), _preview));
        Children.Add(PageParts.Card(Loc.T(Str.RecipeEdDetailsCard), null, _details));
        Children.Add(PageParts.Card(Loc.T(Str.RecipeEdMakesCard), Loc.T(Str.RecipeEdMakesNote), _makes));
        Children.Add(PageParts.Card(Loc.T(Str.RecipeEdNeedsCard), Loc.T(Str.RecipeEdNeedsNote), _needs));
        Children.Add(_pickCard);
        Children.Add(PageParts.Card(Loc.T(Str.RecipeEdTermsCard), null, _terms));
        Children.Add(PageParts.Card(Loc.T(Str.RecipeEdOfferCard), Loc.T(Str.RecipeEdOfferNote), _offers, offerAdd));
        Children.Add(PageParts.Card(Loc.T(Str.RecipeEdBulkCard), Loc.T(Str.RecipeEdBulkNote), bulk, _bulkInfo));
        Children.Add(edits);
        Children.Add(_pack);
        Children.Add(PageParts.Card(Loc.T(Str.SkillEdDiffCard), null, _diff));
        _model.Changed += OnChanged;
        Sync();
    }

    public PackCardsView Pack => _pack;

    public TextBox Search => _search;

    public ListBox List => _list;

    public ComboBox Family => _family;

    public TextBox ItemFilter => _itemFilter;

    public Button CloneButton => _clone;

    public Button DeleteCloneButton => _deleteClone;

    public Button RevertRecipeButton => _revertRecipe;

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

    public Border PickCard => _pickCard;

    public TextBlock PickFor => _pickFor;

    public ListBox PickList => _pickList;

    public TextBox PickSearch => _pickSearch;

    public Button PickUse => _pickUse;

    public StackPanel OffersPanel => _offers;

    public ComboBox OfferChoice => _offerChoice;

    public Button OfferAddButton => _offerAdd;

    public IReadOnlyDictionary<string, TextBox> FieldBoxes => _boxes;

    public IReadOnlyDictionary<string, TextBox> TextBoxes => _textBoxes;

    public IReadOnlyDictionary<string, TextBox> SlotBoxes => _slotBoxes;

    public IReadOnlyDictionary<string, TextBox> CountBoxes => _countBoxes;

    public IReadOnlyDictionary<string, Button> PickButtons => _pickButtons;

    public IReadOnlyDictionary<string, Button> ClearButtons => _clearButtons;

    public IReadOnlyDictionary<string, Button> OpenButtons => _openButtons;

    public IReadOnlyDictionary<string, string> SlotNames => _slotViews.ToDictionary(pair => pair.Key, pair => pair.Value.Name.Text ?? string.Empty, StringComparer.Ordinal);

    private static int? ParseNumber(string? text) => int.TryParse((text ?? string.Empty).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) ? number : null;

    private Grid Row(RecipeListItem? item)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("40,60,170,*,90,80,60") };
        if (item is null)
        {
            return grid;
        }

        var result = item.Results.Count > 0 ? _model.ItemInfo(item.Results[0]) : item.Ingredients.Count > 0 ? _model.ItemInfo(item.Ingredients[0].ItemId) : null;
        var slot = new GmPictureSlot(() => _model.Art, 32, 1, result?.Icon);
        var id = new TextBlock { Text = item.Id.ToString(CultureInfo.InvariantCulture), Foreground = Tokens.TextMuted, VerticalAlignment = VerticalAlignment.Center };
        var name = new TextBlock { Text = (item.IsClone ? "+ " : string.Empty) + _model.Label(item), TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Foreground = item.HasChanges ? Tokens.Accent : Tokens.TextPrimary };
        var needs = new TextBlock { Text = _model.IngredientsText(item), TextTrimming = TextTrimming.CharacterEllipsis, Foreground = Tokens.TextMuted, VerticalAlignment = VerticalAlignment.Center };
        var kind = new TextBlock { Text = RecipesModel.TableLabel(item.Table), TextTrimming = TextTrimming.CharacterEllipsis, Foreground = Tokens.TextMuted, VerticalAlignment = VerticalAlignment.Center };
        var chance = new TextBlock { Text = item.Chance.Length > 0 ? Loc.F(Str.RecipeEdRowChance, item.Chance) : string.Empty, Foreground = Tokens.TextMuted, VerticalAlignment = VerticalAlignment.Center };
        var fee = new TextBlock { Text = item.Fee > 0 ? Loc.F(Str.RecipeEdRowFee, item.Fee) : string.Empty, Foreground = Tokens.TextMuted, VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(id, 1);
        Grid.SetColumn(name, 2);
        Grid.SetColumn(needs, 3);
        Grid.SetColumn(chance, 4);
        Grid.SetColumn(fee, 5);
        Grid.SetColumn(kind, 6);
        grid.Children.Add(slot);
        grid.Children.Add(id);
        grid.Children.Add(name);
        grid.Children.Add(needs);
        grid.Children.Add(chance);
        grid.Children.Add(fee);
        grid.Children.Add(kind);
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
        row.Children.Add(new TextBlock { Text = Loc.F(Str.RecipeEdPickLine, item.Name, item.Id), VerticalAlignment = VerticalAlignment.Center });
        return row;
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

    private void ApplyBulk()
    {
        if (_bulkField.SelectedItem is not string label || _bulkMode.SelectedIndex < 0)
        {
            return;
        }

        var field = _model.BulkFields.FirstOrDefault(candidate => RecipesModel.FieldLabel(candidate) == label);
        if (field is null)
        {
            return;
        }

        _model.Bulk(field, (RecipeBulkMode)_bulkMode.SelectedIndex, _bulkAmount.Text ?? string.Empty);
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
        var families = new List<string> { Loc.T(Str.RecipeEdFamilyAll) };
        families.AddRange(_model.Families.Select(RecipesModel.FamilyLabel));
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

        var bulkLabels = _model.BulkFields.Select(RecipesModel.FieldLabel).ToList();
        var bulkStamp = string.Join('|', bulkLabels).GetHashCode(StringComparison.Ordinal);
        if (bulkStamp != _bulkStamp)
        {
            var kept = _bulkField.SelectedItem as string;
            _bulkStamp = bulkStamp;
            _bulkField.ItemsSource = bulkLabels;
            _bulkField.SelectedIndex = bulkLabels.Count == 0 ? -1 : Math.Max(0, kept is null ? bulkLabels.IndexOf("Probability") : bulkLabels.IndexOf(kept));
        }

        _changedOnly.IsChecked = _model.ChangedOnly;
        _syncing = false;
        _count.Text = Loc.F(Str.ItemEdCount, _model.Matches.Count, _model.Total) + (_model.Truncated ? " " + Loc.F(Str.ItemEdShownLimit, RecipesModel.ShownLimit) : string.Empty);
        var item = _model.SelectedItem;
        _selectedLine.Text = item is null ? Loc.T(Str.RecipeEdPick) : $"{item.Id}  {_model.Label(item)}  ({RecipesModel.TableLabel(item.Table)})" + (item.IsClone ? "  [" + Loc.T(Str.ItemEdCloneBadge) + "]" : string.Empty);
        BuildFields();
        Refresh();
        ShowPicker();
        ShowOffers();
        _clone.IsEnabled = _model.CanClone;
        _deleteClone.IsEnabled = _model.CanDeleteClone;
        _deleteClone.IsVisible = _model.CanDeleteClone;
        _revertRecipe.IsEnabled = _model.CanRevertRecipe;
        _undo.IsEnabled = _model.CanUndo;
        _redo.IsEnabled = _model.CanRedo;
        _revertAll.IsEnabled = _model.CanRevertAll;
        _bulkApply.IsEnabled = !_model.Flow.Busy && _model.Matches.Count > 0 && _bulkField.SelectedItem is not null;
        _bulkInfo.Text = (_model.Matches.Count == 0 ? Loc.T(Str.RecipeEdBulkNone) : Loc.F(Str.RecipeEdBulkScope, _model.Matches.Count(match => !match.IsExternal))) + (_model.BulkText.Length > 0 ? "  " + _model.BulkText : string.Empty);
        _pack.Sync();
        _diff.Text = _model.DiffLines.Count == 0 ? Loc.T(Str.SkillEdDiffNone) : string.Join('\n', _model.DiffLines.Take(200));
        PackCardsView.Show(_note, BannerKind.Warning, _model.NoteText);
        PackCardsView.Show(_issues, BannerKind.Warning, _model.IssueText);
        PackCardsView.Show(_external, BannerKind.Info, _model.SelectedIsExternal ? Loc.T(Str.RecipeEdFromPack) : string.Empty);
    }

    private void ShowOffers()
    {
        var offers = _model.Offers;
        var choices = _model.OfferChoices;
        var stamp = HashCode.Combine(_model.Selected, string.Join('|', offers.Select(offer => offer.Table + offer.Added)), string.Join('|', choices), _model.CanOffer);
        if (stamp == _offerStamp)
        {
            return;
        }

        _offerStamp = stamp;
        _offers.Children.Clear();
        if (_model.Selected is null || !_model.CanOffer && offers.Count == 0)
        {
            _offers.Children.Add(new TextBlock { Text = _model.Selected is null ? string.Empty : Loc.T(Str.RecipeEdOfferNotHere), Foreground = Tokens.TextMuted, FontSize = Tokens.FontSizeCaption });
        }
        else if (offers.Count == 0)
        {
            _offers.Children.Add(new TextBlock { Text = Loc.T(Str.RecipeEdOfferNone), Foreground = Tokens.TextMuted, FontSize = Tokens.FontSizeCaption });
        }

        foreach (var offer in offers)
        {
            var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            line.Children.Add(new TextBlock { Text = offer.Added ? Loc.F(Str.RecipeEdOfferAddedLine, offer.Table) : offer.Table, FontSize = Tokens.FontSizeCaption, VerticalAlignment = VerticalAlignment.Center, Foreground = offer.Added ? Tokens.Accent : Tokens.TextPrimary });
            if (offer.Added)
            {
                var withdraw = PageParts.Action(Loc.T(Str.RecipeEdOfferWithdraw));
                var table = offer.Table;
                withdraw.Click += (_, _) => _model.Withdraw(table);
                line.Children.Add(withdraw);
            }

            _offers.Children.Add(line);
        }

        _offerChoice.ItemsSource = choices;
        _offerChoice.SelectedIndex = choices.Count > 0 ? 0 : -1;
        _offerChoice.IsEnabled = _model.CanOffer && choices.Count > 0;
        _offerAdd.IsEnabled = _model.CanOffer && choices.Count > 0;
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

        _pickFor.Text = string.Equals(_model.PickField, RecipeNames.CloneKey, StringComparison.Ordinal) ? Loc.T(Str.RecipeEdPickingClone) : Loc.F(Str.RecipeEdPickingFor, _model.PickField);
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
        _countBoxes.Clear();
        _pickButtons.Clear();
        _clearButtons.Clear();
        _openButtons.Clear();
        _slotViews.Clear();
        _details.Children.Clear();
        _makes.Children.Clear();
        _needs.Children.Clear();
        _terms.Children.Clear();
        if (key is null)
        {
            return;
        }

        foreach (var field in _model.TextFields)
        {
            _details.Children.Add(new TextBlock { Text = field == RecipeNames.NameField ? Loc.T(Str.ItemEdNameLabel) : field, Foreground = Tokens.TextMuted });
            var box = new TextBox { MinHeight = 0, Height = GameSkin.ControlHeight, Width = 420, Padding = new Thickness(5, 2) };
            Wire(box, field);
            _textBoxes[field] = box;
            _details.Children.Add(box);
        }

        foreach (var slot in _model.Slots)
        {
            var view = SlotLine(slot);
            (slot.IsResult ? _makes : _needs).Children.Add(view);
        }

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("200,260,220,Auto") };
        grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        Place(grid, new TextBlock { Text = Loc.T(Str.ItemEdColumnField), FontWeight = FontWeight.SemiBold, Foreground = Tokens.TextMuted }, 0, 0);
        Place(grid, new TextBlock { Text = Loc.T(Str.ItemEdColumnOriginal), FontWeight = FontWeight.SemiBold, Foreground = Tokens.TextMuted }, 1, 0);
        Place(grid, new TextBlock { Text = Loc.T(Str.ItemEdColumnValue), FontWeight = FontWeight.SemiBold, Foreground = Tokens.TextMuted }, 2, 0);
        var row = 1;
        foreach (var entry in _model.TermRows)
        {
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            Place(grid, new TextBlock { Text = entry.Name, VerticalAlignment = VerticalAlignment.Center, FontSize = Tokens.FontSizeCaption }, 0, row);
            var original = new TextBlock { Foreground = Tokens.TextMuted, VerticalAlignment = VerticalAlignment.Center, FontSize = Tokens.FontSizeCaption, TextTrimming = TextTrimming.CharacterEllipsis };
            Place(grid, original, 1, row);
            if (entry.Column.Writable)
            {
                var box = new TextBox { MinHeight = 0, Height = GameSkin.ControlHeight, Padding = new Thickness(5, 2), FontSize = Tokens.FontSizeCaption, Width = 210 };
                Wire(box, entry.Name);
                _boxes[entry.Name] = box;
                Place(grid, box, 2, row);
                var reset = PageParts.Action(Loc.T(Str.ItemEdReset));
                var field = entry.Name;
                reset.Click += (_, _) => _model.RevertCell(field);
                Place(grid, reset, 3, row);
                _marks[entry.Name] = (original, reset);
            }
            else
            {
                Place(grid, new TextBlock { Text = _model.Original(entry.Name), Foreground = Tokens.TextPrimary, VerticalAlignment = VerticalAlignment.Center, FontSize = Tokens.FontSizeCaption }, 2, row);
            }

            row++;
        }

        _terms.Children.Add(grid);
    }

    private Grid SlotLine(RecipeSlotRow slot)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("40,90,*,80,Auto,Auto,Auto,Auto") };
        var picture = new GmPictureSlot(() => _model.Art, 32, 1);
        var idBox = new TextBox { MinHeight = 0, Height = GameSkin.ControlHeight, Padding = new Thickness(5, 2), FontSize = Tokens.FontSizeCaption, Width = 80 };
        var name = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, FontSize = Tokens.FontSizeCaption, Margin = new Thickness(6, 0) };
        if (!slot.IsKey)
        {
            Wire(idBox, slot.ItemField);
        }

        _slotBoxes[slot.ItemField] = idBox;
        Place(grid, picture, 0, 0);
        Place(grid, idBox, 1, 0);
        Place(grid, name, 2, 0);
        if (slot.CountField is { } countField)
        {
            var countBox = new TextBox { MinHeight = 0, Height = GameSkin.ControlHeight, Padding = new Thickness(5, 2), FontSize = Tokens.FontSizeCaption, Width = 70 };
            Wire(countBox, countField);
            _countBoxes[countField] = countBox;
            Place(grid, countBox, 3, 0);
        }

        var pick = PageParts.Action(Loc.T(Str.RecipeEdPickItem));
        var itemField = slot.ItemField;
        pick.Click += (_, _) => _model.BeginPick(itemField);
        _pickButtons[itemField] = pick;
        Place(grid, pick, 4, 0);
        var clear = PageParts.Action(Loc.T(Str.RecipeEdClearItem));
        var count = slot.CountField;
        clear.Click += (_, _) => _model.Clear(itemField, count);
        _clearButtons[itemField] = clear;
        Place(grid, clear, 5, 0);
        var open = PageParts.Action(Loc.T(Str.MonsterEdOpenItem));
        open.Click += (_, _) => _model.OpenItem(_model.ItemValue(itemField));
        _openButtons[itemField] = open;
        Place(grid, open, 6, 0);
        var reset = PageParts.Action(Loc.T(Str.ItemEdReset));
        reset.Click += (_, _) =>
        {
            _model.RevertCell(itemField);
            if (count is not null)
            {
                _model.RevertCell(count);
            }
        };
        Place(grid, reset, 7, 0);
        _slotViews[itemField] = (picture, name, reset);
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
        foreach (var (field, box) in _textBoxes)
        {
            box.IsEnabled = _model.Selected is not null && !locked;
            SetText(box, _model.Value(field));
            box.Foreground = _model.IsChanged(field) ? Tokens.Accent : Tokens.TextPrimary;
        }

        foreach (var (field, box) in _boxes)
        {
            var mark = _marks[field];
            box.IsEnabled = !locked;
            SetText(box, _model.Value(field));
            var changed = _model.IsChanged(field);
            box.Foreground = changed ? Tokens.Accent : Tokens.TextPrimary;
            mark.Original.Text = changed ? _model.Original(field) : string.Empty;
            mark.Reset.IsVisible = changed;
        }

        foreach (var slot in _model.Slots)
        {
            var box = _slotBoxes[slot.ItemField];
            var view = _slotViews[slot.ItemField];
            var itemId = _model.ItemValue(slot.ItemField);
            var info = _model.ItemInfo(itemId);
            box.IsEnabled = !locked && !slot.IsKey;
            SetText(box, _model.Value(slot.ItemField));
            var changed = _model.IsChanged(slot.ItemField);
            box.Foreground = changed ? Tokens.Accent : Tokens.TextPrimary;
            view.Name.Text = itemId == 0 ? Loc.T(Str.RecipeEdNoItem) : info.Known ? info.Name : Loc.F(Str.RecipeEdUnknownItem, itemId);
            view.Name.Foreground = itemId != 0 && !info.Known ? Tokens.Warning : Tokens.TextMuted;
            view.Slot.Show(info.Icon);
            var countChanged = false;
            if (slot.CountField is { } countField)
            {
                var countBox = _countBoxes[countField];
                countBox.IsEnabled = !locked;
                SetText(countBox, _model.Value(countField));
                countChanged = _model.IsChanged(countField);
                countBox.Foreground = countChanged ? Tokens.Accent : Tokens.TextPrimary;
            }

            view.Reset.IsVisible = changed || countChanged;
            _pickButtons[slot.ItemField].IsEnabled = !locked && !slot.IsKey;
            _clearButtons[slot.ItemField].IsEnabled = !locked && !slot.IsKey && itemId != 0;
            _openButtons[slot.ItemField].IsEnabled = itemId != 0 && info.Known;
        }

        _syncing = was;
        var item = _model.SelectedItem;
        var lead = item is null ? null : item.Results.Count > 0 ? _model.ItemInfo(item.Results[0]).Icon : item.Ingredients.Count > 0 ? _model.ItemInfo(item.Ingredients[0].ItemId).Icon : null;
        _previewSlot.Show(lead);
        _previewTitle.Text = item is null ? string.Empty : $"{_model.Label(item)}  #{item.Id}";
        _previewLines.Text = item is null ? string.Empty : string.Join('\n', PreviewTexts(item));
    }

    private IEnumerable<string> PreviewTexts(RecipeListItem item)
    {
        if (item.Results.Count > 0)
        {
            yield return Loc.F(Str.RecipeEdPreviewMakes, _model.ResultsText(item));
        }

        if (RecipeNames.KindOf(item.Table)?.Ingredients.Count != 0)
        {
            yield return Loc.F(Str.RecipeEdPreviewNeeds, item.Ingredients.Count == 0 ? Loc.T(Str.RecipeEdNoItem) : _model.IngredientsText(item));
        }
        var terms = new List<string>();
        if (item.Chance.Length > 0)
        {
            terms.Add(Loc.F(Str.RecipeEdPreviewChance, item.Chance));
        }

        if (RecipeNames.KindOf(item.Table)?.FeeField is not null)
        {
            terms.Add(Loc.F(Str.RecipeEdPreviewFee, item.Fee));
        }

        if (item.Level > 0)
        {
            terms.Add(Loc.F(Str.RecipeEdPreviewLevel, item.Level));
        }

        if (terms.Count > 0)
        {
            yield return string.Join("   ", terms);
        }
    }

    private static void SetText(TextBox box, string value)
    {
        if (!string.Equals(box.Text ?? string.Empty, value, StringComparison.Ordinal) && !box.IsFocused)
        {
            box.Text = value;
        }
    }
}
