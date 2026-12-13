using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using tPoseidon.Hosting.Shops;

namespace tPoseidon.Panel;

public sealed class ShopsSellersPage : Grid
{
    public const double NpcBox = 128;
    public const int NpcZoom = 2;

    private readonly ShopsModel _model;
    private readonly TextBox _mapFilter = GmKit.Box(Loc.T(Str.ShopsSellersPageSearchByNameOrNumber), double.NaN);
    private readonly ListBox _maps = new() { Height = 420 };
    private readonly TextBox _rate = GmKit.Box(Loc.T(Str.ShopsSellersPageRate), 90);
    private readonly Button _applyRate = GmKit.Plain(Loc.T(Str.ShopsSellersPageSetTheRate));
    private readonly TextBlock _rateNote = GmKit.Hint(string.Empty);
    private readonly ListBox _sellers = new() { MinHeight = 70, MaxHeight = 170 };
    private readonly Button _restoreSeller = GmKit.Plain(Loc.T(Str.ShopsSellersPageBackToTheLibconfigRow));
    private readonly Button _removeSeller = GmKit.Plain(Loc.T(Str.ShopsSellersPageRemoveTheSeller));
    private readonly TextBox _sellerTable = GmKit.Box(Loc.T(Str.ShopsSellersPageGoodsTable), 200);
    private readonly TextBox _sellerPurchase = GmKit.Box(Loc.T(Str.ShopsSellersPageRate), 80);
    private readonly TextBox _sellerSelling = GmKit.Box(Loc.T(Str.ShopsSellersPageRate), 80);
    private readonly TextBox _sellerScript = GmKit.Lines(Loc.T(Str.ShopsSellersPageTheSellerSDialogScript), 56);
    private readonly Control _scriptField;
    private readonly Button _applySeller = GmKit.Plain(Loc.T(Str.ShopsSellersPageApplyTheSeller), primary: true);
    private readonly ComboBox _newKind = GmKit.Choice([Loc.T(Str.ShopsModelShop), Loc.T(Str.ShopsModelSkillShop)], 120);
    private readonly TextBox _newNpc = GmKit.Box(Loc.T(Str.MyShopPageNumber), 90);
    private readonly ComboBox _newPoint = GmKit.Choice([], 90);
    private readonly TextBox _newTable = GmKit.Box(Loc.T(Str.ShopsSellersPageGoodsTable), 200);
    private readonly Button _addSeller = GmKit.Plain(Loc.T(Str.ShopsSellersPageAddTheSeller));
    private readonly TextBlock _newNote = GmKit.Hint(string.Empty);
    private readonly StackPanel _goods = new() { Spacing = 2 };
    private readonly TextBlock _goodsNote = GmKit.Hint(Loc.T(Str.ShopsSellersPagePickASellerAboveTo));
    private readonly Button _applyGoods = GmKit.Plain(Loc.T(Str.ShopsSellersPageApplyTheGoodsEdits));
    private readonly TextBox _itemSearch = GmKit.Box(Loc.T(Str.ShopsSellersPageItemNameOrNumber), 240);
    private readonly ListBox _items = new() { MinHeight = 0, MaxHeight = 170 };
    private readonly Button _resetOrder = GmKit.Plain(Loc.T(Str.ShopsSellersPageBackToTheLibconfigOrder));
    private readonly Button _addItem = GmKit.Plain(Loc.T(Str.ShopsSellersPageAddTheItemToThe));
    private readonly StackPanel _missing = new() { Spacing = 1 };
    private readonly TextBlock _problem = new() { Foreground = Tokens.Danger, TextWrapping = TextWrapping.Wrap, IsVisible = false };
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, Foreground = Tokens.TextSecondary, VerticalAlignment = VerticalAlignment.Center };
    private readonly Button _save = GmKit.Plain(Loc.T(Str.ShopsSellersPageSaveAndApply), primary: true);
    private readonly Button _discard = GmKit.Plain(Loc.T(Str.ShopsSellersPageDiscardTheChanges));
    private readonly Button _reload = GmKit.Plain(Loc.T(Str.MyShopPageLoadAgain));
    private readonly List<(GoodsRow Row, TextBox Purchase, TextBox Selling, CheckBox Stock)> _goodsControls = [];
    private readonly GmPictureSlot _npcPicture;
    private readonly ShopWindowPreview _preview;
    private readonly TextBlock _previewNote = GmKit.Hint(string.Empty);
    private bool _refreshing;
    private int _mapsSeen = -1;
    private int _sellersSeen = -1;
    public const double StackBelow = 990;
    public const double ListColumn = 280;
    private Control _left = new Border();
    private Control _right = new Border();
    private bool _stacked;
    private int _goodsSeen = -1;
    private int _formSeen = -1;
    private int _itemsSeen = -1;

    public ShopsSellersPage(ShopsModel model)
    {
        _model = model ?? throw new ArgumentNullException(nameof(model));
        _npcPicture = new GmPictureSlot(() => _model.ArtLibrary, NpcBox, NpcZoom);
        _preview = new ShopWindowPreview(_model);
        _items.ItemTemplate = new FuncDataTemplate<ItemChoice>((choice, _) => choice is null ? new Avalonia.Controls.Panel() : ItemLine(choice), false);
        _scriptField = GmKit.Field(Loc.T(Str.ShopsSellersPageScript), _sellerScript);
        _sellerScript.Width = 420;
        _items.Background = Tokens.Surface0;
        _maps.Background = Tokens.Surface0;
        _sellers.Background = Tokens.Surface0;
        ColumnDefinitions.Add(new ColumnDefinition(new GridLength(ListColumn)));
        ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        RowDefinitions.Add(new RowDefinition(GridLength.Auto));

        var bar = BuildBar();
        SetColumnSpan(bar, 2);
        Children.Add(bar);

        var left = new StackPanel { Spacing = 6, Margin = new Thickness(0, 10, 14, 0) };
        left.Children.Add(Tokens.Caption(Loc.T(Str.ShopsSellersPageMapsThatHaveSellers)));
        left.Children.Add(_mapFilter);
        left.Children.Add(Framed(_maps));
        left.Children.Add(new TextBlock { Text = Loc.T(Str.ShopsSellersPageSellersWithoutAMapPoint), FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 10, 0, 0) });
        left.Children.Add(GmKit.Hint(Loc.T(Str.ShopsSellersPageTheClientOnlyShowsA)));
        left.Children.Add(_missing);
        SetRow(left, 1);
        Children.Add(left);

        var right = BuildRight();
        _left = left;
        _right = right;
        SetRow(right, 1);
        SetColumn(right, 1);
        Children.Add(right);
        SizeChanged += (_, e) => ApplyLayout(e.NewSize.Width);

        Wire();
        _model.Changed += Refresh;
        Refresh();
    }

    public bool Stacked => _stacked;

    public void ApplyLayout(double width)
    {
        var stack = width > 0 && width < StackBelow;
        if (stack == _stacked && RowDefinitions.Count > 0)
        {
            return;
        }

        _stacked = stack;
        ColumnDefinitions.Clear();
        RowDefinitions.Clear();
        RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        if (stack)
        {
            RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            SetRow(_left, 1);
            SetColumn(_left, 0);
            SetRow(_right, 2);
            SetColumn(_right, 0);
            _left.Margin = new Thickness(0, 10, 0, 10);
            return;
        }

        ColumnDefinitions.Add(new ColumnDefinition(new GridLength(ListColumn)));
        ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        SetRow(_left, 1);
        SetColumn(_left, 0);
        SetRow(_right, 1);
        SetColumn(_right, 1);
        _left.Margin = new Thickness(0, 10, 14, 0);
    }

    public ShopsModel Model => _model;

    public GmPictureSlot NpcPicture => _npcPicture;

    public Button ResetOrderButton => _resetOrder;

    public ShopWindowPreview Preview => _preview;

    public TextBox MapFilterBox => _mapFilter;

    public ListBox MapList => _maps;

    public TextBox RateBox => _rate;

    public Button ApplyRateButton => _applyRate;

    public ListBox SellerList => _sellers;

    public Button RemoveSellerButton => _removeSeller;

    public Button RestoreSellerButton => _restoreSeller;

    public TextBox SellerTableBox => _sellerTable;

    public TextBox SellerPurchaseBox => _sellerPurchase;

    public TextBox SellerSellingBox => _sellerSelling;

    public TextBox SellerScriptBox => _sellerScript;

    public Button ApplySellerButton => _applySeller;

    public ComboBox NewKindChoice => _newKind;

    public TextBox NewNpcBox => _newNpc;

    public ComboBox NewPointChoice => _newPoint;

    public TextBox NewTableBox => _newTable;

    public Button AddSellerButton => _addSeller;

    public TextBlock NewNote => _newNote;

    public StackPanel GoodsRows => _goods;

    public Button ApplyGoodsButton => _applyGoods;

    public TextBox ItemSearchBox => _itemSearch;

    public ListBox ItemList => _items;

    public Button AddItemButton => _addItem;

    public StackPanel MissingList => _missing;

    public TextBlock StatusText => _status;

    public TextBlock ProblemText => _problem;

    public Button SaveButton => _save;

    public Button DiscardButton => _discard;

    public Button ReloadButton => _reload;

    private static Border Framed(Control child) =>
        new() { Background = Tokens.Surface0, BorderBrush = Tokens.BorderSubtle, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Child = child };

    private Border BuildBar()
    {
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        buttons.Children.Add(_save);
        buttons.Children.Add(_discard);
        buttons.Children.Add(_reload);
        var dock = new DockPanel();
        DockPanel.SetDock(buttons, Dock.Left);
        buttons.Margin = new Thickness(0, 0, 14, 0);
        dock.Children.Add(buttons);
        dock.Children.Add(_status);
        var stack = new StackPanel { Spacing = 6 };
        stack.Children.Add(_problem);
        stack.Children.Add(dock);
        return new Border { Background = Tokens.Surface1, BorderBrush = Tokens.BorderSubtle, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 8), Child = stack };
    }

    private StackPanel BuildRight()
    {
        var right = new StackPanel { Spacing = 10, Margin = new Thickness(0, 10, 0, 0) };
        right.Children.Add(GmKit.Section(
            Loc.T(Str.ShopsSellersPagePriceRateOfTheMap),
            null,
            _rateNote,
            GmKit.Line(GmKit.Field(Loc.T(Str.ShopsSellersPageRate), _rate), _applyRate)));

        var sellerForm = GmKit.Line(
            GmKit.Field(Loc.T(Str.ShopsSellersPageGoodsTable), _sellerTable),
            GmKit.Field(Loc.T(Str.ShopsSellersPagePurchaseRate), _sellerPurchase),
            GmKit.Field(Loc.T(Str.ShopsSellersPageSellingRate), _sellerSelling));
        right.Children.Add(GmKit.Section(
            Loc.T(Str.ShopsSellersPageSellersOnTheChosenMap),
            Loc.T(Str.ShopsSellersPageShopsAndSkillShopsFrom),
            Framed(_sellers),
            GmKit.Line(_restoreSeller, _removeSeller),
            sellerForm,
            _scriptField,
            GmKit.Line(_applySeller)));

        var npcFrame = new Border { Child = _npcPicture, Background = Tokens.Surface0, BorderBrush = Tokens.BorderSubtle, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 0, 14, 8) };
        var previewRow = new WrapPanel { Orientation = Orientation.Horizontal };
        previewRow.Children.Add(npcFrame);
        previewRow.Children.Add(_preview);
        right.Children.Add(GmKit.Section(
            Loc.T(Str.ShopsSellersPageTheSellerAndItsShop),
            Loc.T(Str.ShopsSellersPageTheNpcAsPlayersSee),
            previewRow,
            _previewNote,
            GmKit.Line(_resetOrder)));

        right.Children.Add(GmKit.Section(
            Loc.T(Str.ShopsSellersPageAddASeller),
            null,
            GmKit.Line(GmKit.Field(Loc.T(Str.GmBlocksPageKind), _newKind), GmKit.Field(Loc.T(Str.GmPickersNpcType), _newNpc), GmKit.Field(Loc.T(Str.ShopsSellersPageFreeMapPoint), _newPoint), GmKit.Field(Loc.T(Str.ShopsSellersPageGoodsTable), _newTable), _addSeller),
            _newNote));

        right.Children.Add(GmKit.Section(
            Loc.T(Str.ShopsSellersPageGoodsOfTheChosenSeller),
            null,
            _goodsNote,
            _goods,
            GmKit.Line(_applyGoods),
            new TextBlock { Text = Loc.T(Str.ShopsSellersPageAddAnItem), FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 6, 0, 0) },
            GmKit.Line(GmKit.Field(Loc.T(Str.ShopsSellersPageSearchByNameOrNumber), _itemSearch)),
            Framed(_items),
            GmKit.Line(_addItem)));
        return right;
    }

    private void Wire()
    {
        _mapFilter.TextChanged += (_, _) =>
        {
            if (!_refreshing)
            {
                _model.MapFilter = _mapFilter.Text ?? string.Empty;
            }
        };
        _maps.SelectionChanged += (_, _) =>
        {
            if (!_refreshing)
            {
                _model.ChooseMap(_maps.SelectedIndex >= 0 && _maps.SelectedIndex < _model.Maps.Count ? _model.Maps[_maps.SelectedIndex] : null);
            }
        };
        _sellers.SelectionChanged += (_, _) =>
        {
            if (!_refreshing)
            {
                _model.ChooseSeller(_sellers.SelectedIndex >= 0 && _sellers.SelectedIndex < _model.Sellers.Count ? _model.Sellers[_sellers.SelectedIndex] : null);
            }
        };
        _items.SelectionChanged += (_, _) =>
        {
            if (!_refreshing)
            {
                _model.SelectedItem = _items.SelectedIndex >= 0 && _items.SelectedIndex < _model.ItemResults.Count ? _model.ItemResults[_items.SelectedIndex] : null;
                RefreshEnabled();
            }
        };
        _itemSearch.TextChanged += (_, _) =>
        {
            if (!_refreshing)
            {
                _model.ItemSearch = _itemSearch.Text ?? string.Empty;
            }
        };
        _newKind.SelectionChanged += (_, _) =>
        {
            if (!_refreshing && _newKind.SelectedIndex >= 0)
            {
                _model.NewKind = _model.Kinds[_newKind.SelectedIndex];
            }
        };
        _newPoint.SelectionChanged += (_, _) =>
        {
            if (!_refreshing)
            {
                _model.NewPoint = _newPoint.SelectedIndex >= 0 && _newPoint.SelectedIndex < _model.FreePoints.Count ? _model.FreePoints[_newPoint.SelectedIndex] : null;
            }
        };
        _applyRate.Click += (_, _) => Act(_model.ApplyPriceRate);
        _applySeller.Click += (_, _) => Act(_model.ApplySeller);
        _removeSeller.Click += (_, _) => Act(_model.RemoveSeller);
        _restoreSeller.Click += (_, _) => Act(_model.RestoreSeller);
        _addSeller.Click += (_, _) => Act(_model.AddSeller);
        _applyGoods.Click += (_, _) => Act(_model.ApplyGoodsRows);
        _resetOrder.Click += (_, _) => Act(_model.ResetGoodsOrder);
        _addItem.Click += (_, _) => Act(_model.AddSelectedItem);
        _save.Click += async (_, _) =>
        {
            Push();
            await _model.SaveAsync().ConfigureAwait(true);
        };
        _discard.Click += (_, _) => Act(_model.Discard);
        _reload.Click += (_, _) => Act(_model.Reload);
    }

    private void Act(Action action)
    {
        Push();
        action();
    }

    private void Push()
    {
        _model.PriceRateText = _rate.Text ?? string.Empty;
        _model.SellerTable = _sellerTable.Text ?? string.Empty;
        _model.SellerPurchaseText = _sellerPurchase.Text ?? string.Empty;
        _model.SellerSellingText = _sellerSelling.Text ?? string.Empty;
        _model.SellerScript = _sellerScript.Text ?? string.Empty;
        _model.NewNpcTypeText = _newNpc.Text ?? string.Empty;
        _model.NewTable = _newTable.Text ?? string.Empty;
        foreach (var (row, purchase, selling, stock) in _goodsControls)
        {
            row.PurchaseText = purchase.Text ?? string.Empty;
            row.SellingText = selling.Text ?? string.Empty;
            row.OutOfStock = stock.IsChecked == true;
        }
    }

    private void Refresh()
    {
        _refreshing = true;
        try
        {
            if (_mapsSeen != _model.MapsVersion)
            {
                _mapsSeen = _model.MapsVersion;
                _maps.ItemsSource = _model.Maps.Select(row => row.Display).ToList();
            }

            _maps.SelectedIndex = _model.SelectedMap is { } map ? _model.Maps.FindIndex(row => row.Map.Id == map.Map.Id) : -1;

            if (_sellersSeen != _model.SellersVersion)
            {
                _sellersSeen = _model.SellersVersion;
                _sellers.ItemsSource = _model.Sellers.Select(row => row.Display).ToList();
            }

            _sellers.SelectedIndex = _model.SelectedSeller is { } seller ? _model.Sellers.FindIndex(row => row.View.Kind == seller.View.Kind && row.View.NpcType == seller.View.NpcType && row.View.PosId == seller.View.PosId) : -1;

            if (_itemsSeen != _model.ItemsVersion)
            {
                _itemsSeen = _model.ItemsVersion;
                _items.ItemsSource = _model.ItemResults.ToList();
            }

            if (_formSeen != _model.FormVersion)
            {
                _formSeen = _model.FormVersion;
                _rate.Text = _model.PriceRateText;
                _rateNote.Text = _model.PriceRateNote;
                _sellerTable.Text = _model.SellerTable;
                _sellerPurchase.Text = _model.SellerPurchaseText;
                _sellerSelling.Text = _model.SellerSellingText;
                _sellerScript.Text = _model.SellerScript;
                _newNpc.Text = _model.NewNpcTypeText;
                _newTable.Text = _model.NewTable;
                _newKind.SelectedIndex = _model.NewKind == SellerKind.Shop ? 0 : 1;
                _newPoint.ItemsSource = _model.FreePoints.Select(point => point.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToList();
                _newPoint.SelectedIndex = _model.NewPoint is { } point ? _model.FreePoints.IndexOf(point) : -1;
                _newNote.Text = _model.NewSellerNote;
            }

            if (_goodsSeen != _model.GoodsVersion)
            {
                _goodsSeen = _model.GoodsVersion;
                RebuildGoods();
                _npcPicture.Show(_model.SellerArt);
                _previewNote.Text = PreviewNote();
            }

            _itemSearch.Text = _model.ItemSearch;
            _mapFilter.Text = _model.MapFilter;
            _status.Text = _model.Status;
            _problem.Text = _model.Problem;
            _problem.IsVisible = _model.HasProblem;
            RebuildMissing();
            RefreshEnabled();
        }
        finally
        {
            _refreshing = false;
        }
    }

    private void RefreshEnabled()
    {
        var loaded = _model.Editor is not null;
        var map = loaded && _model.SelectedMap is not null;
        var seller = loaded && _model.SelectedSeller is not null;
        _save.IsEnabled = _model.CanSave;
        _discard.IsEnabled = _model.HasChanges && loaded;
        _applyRate.IsEnabled = map;
        _applySeller.IsEnabled = seller;
        _removeSeller.IsEnabled = seller;
        _restoreSeller.IsEnabled = seller;
        _applyGoods.IsEnabled = seller;
        _addItem.IsEnabled = seller && _model.SelectedItem is not null;
        _resetOrder.IsEnabled = seller && _model.Editor is { } editor && _model.SelectedSeller is { } chosen && editor.GoodsOrderEdited(chosen.View.ItemTable);
        _addSeller.IsEnabled = _model.CanAddSeller;
        _scriptField.IsVisible = _model.SellerIsShop;
        _goodsNote.IsVisible = !seller;
    }

    private void RebuildGoods()
    {
        _goods.Children.Clear();
        _goodsControls.Clear();
        if (_model.Goods.Count == 0)
        {
            return;
        }

        _goods.Children.Add(GoodsLine(
            Tokens.Caption(Loc.T(Str.ShopsSellersPageItem)),
            Tokens.Caption(Loc.T(Str.ShopsSellersPagePurchaseRate)),
            Tokens.Caption(Loc.T(Str.ShopsSellersPageSellingRate)),
            Tokens.Caption(Loc.T(Str.ShopsSellersPageOutOfStock)),
            Tokens.Caption(Loc.T(Str.ShopsSellersPageState)),
            Tokens.Caption(string.Empty),
            Tokens.Caption(string.Empty)));
        foreach (var row in _model.Goods)
        {
            var name = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            name.Children.Add(new GmPictureSlot(() => _model.ArtLibrary, GmPicker.IconRowBox, 1, row.Art));
            name.Children.Add(new TextBlock { Text = $"{row.ItemName}  ({row.ItemId})", TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center });
            var purchase = GmKit.Box(Loc.T(Str.ShopsSellersPageRate), 80, row.PurchaseText);
            var selling = GmKit.Box(Loc.T(Str.ShopsSellersPageRate), 80, row.SellingText);
            var stock = new CheckBox { IsChecked = row.OutOfStock, VerticalAlignment = VerticalAlignment.Center };
            var state = new TextBlock { Text = row.State, Foreground = Tokens.Accent, VerticalAlignment = VerticalAlignment.Center };
            var remove = GmKit.Plain(Loc.T(Str.ChannelNewsPageRemove));
            remove.Click += (_, _) => Act(() => _model.RemoveGoods(row));
            var restore = GmKit.Plain(Loc.T(Str.ShopsSellersPageRestore));
            restore.Click += (_, _) => Act(() => _model.RestoreGoods(row));
            _goodsControls.Add((row, purchase, selling, stock));
            _goods.Children.Add(GoodsLine(name, purchase, selling, stock, state, remove, restore));
        }
    }

    private StackPanel ItemLine(ItemChoice choice)
    {
        var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        line.Children.Add(new GmPictureSlot(() => _model.ArtLibrary, GmPicker.IconRowBox, 1, choice.Art));
        line.Children.Add(new TextBlock { Text = choice.Display, VerticalAlignment = VerticalAlignment.Center });
        return line;
    }

    private string PreviewNote()
    {
        if (_model.SelectedSeller is null)
        {
            return string.Empty;
        }

        var source = _model.Layout.FromClient ? Loc.T(Str.ShopsSellersPageTheWindowSizeComesFrom) : Loc.T(Str.ShopsSellersPageTheClientFolderIsNot);
        var prices = _model.PreviewPriced ? Loc.T(Str.ShopsSellersPagePricesUseTheMapPrice) : Loc.T(Str.ShopsSellersPageASkillShopHasIts);
        return $"{source} {prices}";
    }

    private static Grid GoodsLine(params Control[] cells)
    {
        var grid = new Grid { MinWidth = 676, ColumnDefinitions = new ColumnDefinitions("*,88,88,84,56,80,80"), Margin = new Thickness(0, 1) };
        for (var i = 0; i < cells.Length; i++)
        {
            cells[i].Margin = new Thickness(0, 0, 8, 0);
            Grid.SetColumn(cells[i], i);
            grid.Children.Add(cells[i]);
        }

        return grid;
    }

    private void RebuildMissing()
    {
        if (_missing.Children.Count == _model.MissingPoints.Count && _model.MissingPoints.Select((line, index) => (_missing.Children[index] as TextBlock)?.Text == line).All(same => same))
        {
            return;
        }

        _missing.Children.Clear();
        if (_model.MissingPoints.Count == 0)
        {
            _missing.Children.Add(Tokens.Caption(Loc.T(Str.ShopsSellersPageEverySellerHasItsMap)));
            return;
        }

        foreach (var line in _model.MissingPoints)
        {
            _missing.Children.Add(new TextBlock { Text = line, FontSize = Tokens.FontSizeCaption, Foreground = Tokens.Warning, TextWrapping = TextWrapping.Wrap });
        }
    }
}
