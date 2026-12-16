using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using tPoseidon.Core.ClientArt;

namespace tPoseidon.Panel;

public sealed class MyShopPage : StackPanel
{
    private readonly MyShopModel _model;
    private readonly ListBox _list = new() { MinHeight = 120, MaxHeight = 260, Background = Tokens.Surface0, SelectionMode = SelectionMode.Multiple };
    private readonly TextBox _code = GmKit.Box(Loc.T(Str.MyShopPageNumber), 90);
    private readonly TextBox _name = GmKit.Box(Loc.T(Str.LauncherWizardWindowNamePlayersSee), 240);
    private readonly TextBox _description = GmKit.Box(Loc.T(Str.MyShopPageDescription), 360);
    private readonly TextBox _items = GmKit.Box(Loc.T(Str.MyShopPageX2), 300);
    private readonly TextBox _price = GmKit.Box(Loc.T(Str.MyShopPageCash), 90);
    private readonly TextBox _hours = GmKit.Box(Loc.T(Str.MyShopPageForPermanent), 120, "0");
    private readonly CheckBox _camp = new() { Content = Loc.T(Str.MyShopPageMyCampItem), VerticalAlignment = VerticalAlignment.Center };
    private readonly CheckBox _onSale = new() { Content = Loc.T(Str.MyShopPageOnSale), IsChecked = true, VerticalAlignment = VerticalAlignment.Center };
    private readonly Button _save = GmKit.Plain(Loc.T(Str.MyShopPageSaveGoods));
    private readonly Button _saveSell = GmKit.Plain(Loc.T(Str.MyShopPageSaveAndPutOnSale), primary: true);
    private readonly TextBlock _emptyHint = new() { Text = Loc.T(Str.MyShopPageNothingIsOnSaleYet), Foreground = Tokens.TextSecondary, TextWrapping = TextWrapping.Wrap };
    private readonly MyShopCatalogView _catalog;
    private readonly MyShopItemPicker _itemPicker;
    private readonly Button _remove = GmKit.Plain(Loc.T(Str.MyShopPageRemoveTheGoods));
    private readonly Button _toggle = GmKit.Plain(Loc.T(Str.MyShopPagePutOnOrTakeOff));
    private readonly Button _putGoods = GmKit.Plain(Loc.T(Str.MyShopPickerPutOnSale), primary: true);
    private readonly Button _takeGoods = GmKit.Plain(Loc.T(Str.MyShopPickerTakeOffSale));
    private readonly TextBlock _listHint = new() { Text = Loc.T(Str.MyShopBulkListHint), FontSize = Tokens.FontSizeCaption, Foreground = Tokens.TextMuted, TextWrapping = TextWrapping.Wrap };
    private readonly Button _refresh = GmKit.Plain(Loc.T(Str.MyShopPageLoadAgain));
    private readonly Button _build = GmKit.Plain(Loc.T(Str.MyShopPageBuildTheClientFile), primary: true);
    private readonly StackPanel _boxes = new() { Spacing = 6 };
    private readonly Dictionary<int, Button> _boxOpens = [];
    private string _boxStamp = string.Empty;
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, Foreground = Tokens.TextSecondary };
    private readonly Button _saveLayout = GmKit.Plain(Loc.T(Str.MyShopPageSaveTheLayout));
    private readonly Button _resetLayout = GmKit.Plain(Loc.T(Str.MyShopPageBackToTheDatabaseOrder));
    private readonly MyShopWindowPreview _preview;
    private readonly Func<ClientArtLibrary?> _library;
    private List<MyShopRow> _pressedSelection = [];
    private MyShopRow? _pressedRow;
    private bool _refreshing;
    private int _goodsSeen = -1;
    private int _formSeen = -1;

    public MyShopPage(MyShopModel model, Func<ClientArtLibrary?>? library = null)
    {
        _model = model ?? throw new ArgumentNullException(nameof(model));
        _library = library ?? (() => null);
        _preview = new MyShopWindowPreview(_model, _library);
        _catalog = new MyShopCatalogView(_model, _library);
        _itemPicker = new MyShopItemPicker(_model, _library);
        _list.ItemTemplate = new FuncDataTemplate<MyShopRow>((row, _) => row is null ? new Avalonia.Controls.Panel() : GoodsLine(row), false);
        Spacing = 10;
        Children.Add(new TextBlock { Text = Loc.T(Str.MyShopPageTheGoodsPlayersBuyWith), Foreground = Tokens.TextSecondary, TextWrapping = TextWrapping.Wrap });
        Children.Add(GmKit.Section(Loc.T(Str.MyShopPickerTitle), Loc.T(Str.MyShopPickerHint), _catalog));
        Children.Add(GmKit.Section(
            Loc.T(Str.MyShopPageGoodsInTheMyShop),
            null,
            _emptyHint,
            new Border { Background = Tokens.Surface0, BorderBrush = Tokens.BorderSubtle, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Child = _list },
            _listHint,
            GmKit.Line(_putGoods, _takeGoods, _toggle, _remove, _refresh)));
        Children.Add(GmKit.Section(
            Loc.T(Str.MyShopPageTheMyShopWindow),
            Loc.T(Str.MyShopPageHowTheGoodsSitIn),
            _preview,
            GmKit.Line(_saveLayout, _resetLayout)));
        Children.Add(GmKit.Section(
            Loc.T(Str.MyShopPageAddOrChangeGoods),
            Loc.T(Str.MyShopPageAGoodsCodeThatAlready),
            GmKit.Line(GmKit.Field(Loc.T(Str.MyShopPageGoodsCode), _code), GmKit.Field(Loc.T(Str.GmBlocksPageName), _name), GmKit.Field(Loc.T(Str.MyShopPageDescription), _description)),
            GmKit.Line(GmKit.Field(Loc.T(Str.MyShopPageItems), _items), GmKit.Field(Loc.T(Str.MyShopPagePriceInCash), _price), GmKit.Field(Loc.T(Str.MyShopPageHoursPermanent), _hours), _camp, _onSale),
            GmKit.Line(_saveSell, _save)));
        Children.Add(GmKit.Section(Loc.T(Str.MyShopBoxesCard), Loc.T(Str.MyShopBoxesNote), _boxes));
        Children.Add(GmKit.Section(Loc.T(Str.MyShopItemPickerTitle), Loc.T(Str.MyShopItemPickerHint), _itemPicker));
        Children.Add(GmKit.Section(
            Loc.T(Str.MyShopPageClientFile),
            Loc.T(Str.MyShopPageBuildsDataLibcmgdsDatFrom),
            GmKit.Line(_build)));
        Children.Add(_status);
        Wire();
        _model.Changed += Refresh;
        Refresh();
    }

    public MyShopModel Model => _model;

    public ListBox GoodsList => _list;

    public MyShopWindowPreview Preview => _preview;

    public Button SaveLayoutButton => _saveLayout;

    public Button ResetLayoutButton => _resetLayout;

    public TextBox CodeBox => _code;

    public TextBox NameBox => _name;

    public TextBox DescriptionBox => _description;

    public TextBox ItemsBox => _items;

    public TextBox PriceBox => _price;

    public TextBox HoursBox => _hours;

    public CheckBox CampBox => _camp;

    public Button SaveButton => _save;

    public Button SaveSellButton => _saveSell;

    public CheckBox OnSaleBox => _onSale;

    public TextBlock EmptyHint => _emptyHint;

    public MyShopCatalogView Catalog => _catalog;

    public MyShopItemPicker ItemPicker => _itemPicker;

    public Button RemoveButton => _remove;

    public Button ToggleButton => _toggle;

    public Button PutGoodsButton => _putGoods;

    public Button TakeGoodsButton => _takeGoods;

    public Func<int, Task<bool>>? ConfirmRemove { get; set; }

    public Button RefreshButton => _refresh;

    public Button BuildButton => _build;

    public StackPanel BoxesPanel => _boxes;

    public IReadOnlyDictionary<int, Button> BoxOpens => _boxOpens;

    public TextBlock StatusText => _status;

    private void Wire()
    {
        _list.SelectionChanged += (_, e) =>
        {
            if (!_refreshing)
            {
                var picked = Picked();
                var last = e.AddedItems.OfType<MyShopRow>().LastOrDefault(picked.Contains) ?? picked.LastOrDefault();
                _model.ChooseRows(picked, last);
            }
        };
        _list.AddHandler(InputElement.PointerPressedEvent, (_, e) =>
        {
            _pressedSelection = Picked();
            _pressedRow = (e.Source as Visual)?.FindAncestorOfType<ListBoxItem>(true)?.DataContext as MyShopRow;
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        PreviewDrag.Source(_list, DragPayload, PreviewDrag.ListedFormat, afterSelection: true);
        PreviewDrag.Target(_list, (text, _) => DropStock(text), null, PreviewDrag.StockFormat);
        _save.Click += (_, _) => Act(_model.SaveGoods);
        _saveSell.Click += (_, _) =>
        {
            _onSale.IsChecked = true;
            Act(_model.SaveGoodsAndBuild);
        };
        _remove.Click += async (_, _) => await RemoveSelectedAsync().ConfigureAwait(true);
        _toggle.Click += (_, _) => _model.ToggleSale();
        _putGoods.Click += (_, _) => _model.Sale(_model.SelectedRows.Where(row => !row.Goods.OnSale).ToList(), true);
        _takeGoods.Click += (_, _) => _model.Sale(_model.SelectedRows.Where(row => row.Goods.OnSale).ToList(), false);
        _refresh.Click += (_, _) => _model.Refresh();
        _build.Click += (_, _) => _model.BuildClientFile();
        _saveLayout.Click += (_, _) => _model.SaveLayout();
        _resetLayout.Click += (_, _) => _model.ResetLayout();
    }

    public void DropStock(string payload)
    {
        ArgumentNullException.ThrowIfNull(payload);
        _model.DropStocks(PreviewDrag.Split(payload));
    }

    public async Task RemoveSelectedAsync()
    {
        var rows = _model.SelectedRows.ToList();
        if (rows.Count == 0)
        {
            return;
        }

        if (rows.Count > 1 && !await (ConfirmRemove ?? AskRemoveAsync)(rows.Count).ConfigureAwait(true))
        {
            return;
        }

        _model.Remove(rows);
    }

    private Task<bool> AskRemoveAsync(int count) =>
        AskWindow.ConfirmAsync(TopLevel.GetTopLevel(this) as Window, Loc.F(Str.MyShopBulkRemoveQuestion, count), Loc.T(Str.MyShopBulkRemoveDetail), Loc.F(Str.MyShopBulkRemoveCount, count));

    private List<MyShopRow> Picked() => _list.SelectedItems?.OfType<MyShopRow>().ToList() ?? [];

    private string? DragPayload()
    {
        var rows = _pressedRow is not null && _pressedSelection.Any(row => row.Goods.GoodsCode == _pressedRow.Goods.GoodsCode) ? _pressedSelection : Picked();
        return rows.Count == 0 ? null : PreviewDrag.Join(rows.Select(row => row.Goods.GoodsCode));
    }

    private StackPanel GoodsLine(MyShopRow row)
    {
        var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        line.Children.Add(new GmPictureSlot(_library, GmPicker.IconRowBox, 1, _model.IconOf(row.Goods)));
        line.Children.Add(new TextBlock { Text = row.Display, VerticalAlignment = VerticalAlignment.Center });
        return line;
    }

    private void ShowBoxes()
    {
        var boxes = _model.SpecialBoxes;
        var stamp = string.Join('|', boxes.Select(box => box.ItemId + box.Name));
        if (stamp == _boxStamp)
        {
            return;
        }

        _boxStamp = stamp;
        _boxes.Children.Clear();
        _boxOpens.Clear();
        if (boxes.Count == 0)
        {
            _boxes.Children.Add(new TextBlock { Text = Loc.T(Str.MyShopBoxesNone), Foreground = Tokens.TextMuted, TextWrapping = TextWrapping.Wrap });
            return;
        }

        foreach (var box in boxes)
        {
            var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
            line.Children.Add(new TextBlock { Text = Loc.F(Str.MyShopBoxLine, box.Name, box.ItemId), VerticalAlignment = VerticalAlignment.Center });
            var open = PageParts.Action(Loc.T(Str.BoxEdOpenBox));
            var id = box.ItemId;
            open.Click += (_, _) => _model.OpenBox(id);
            _boxOpens[id] = open;
            line.Children.Add(open);
            _boxes.Children.Add(line);
        }
    }

    private void Act(Action action)
    {
        _model.CodeText = _code.Text ?? string.Empty;
        _model.NameText = _name.Text ?? string.Empty;
        _model.DescriptionText = _description.Text ?? string.Empty;
        _model.ItemsText = _items.Text ?? string.Empty;
        _model.PriceText = _price.Text ?? string.Empty;
        _model.HoursText = _hours.Text ?? string.Empty;
        _model.CampCategory = _camp.IsChecked == true;
        _model.OnSaleChecked = _onSale.IsChecked == true;
        action();
    }

    private void Refresh()
    {
        _refreshing = true;
        try
        {
            if (_goodsSeen != _model.GoodsVersion)
            {
                _goodsSeen = _model.GoodsVersion;
                _list.ItemsSource = _model.Goods.ToList();
            }

            var wanted = _model.SelectedRows.Select(row => row.Goods.GoodsCode).ToHashSet();
            var current = Picked();
            if (current.Count != wanted.Count || !current.Select(row => row.Goods.GoodsCode).ToHashSet().SetEquals(wanted))
            {
                _list.SelectedItems?.Clear();
                foreach (var row in (_list.ItemsSource as List<MyShopRow> ?? []).Where(row => wanted.Contains(row.Goods.GoodsCode)))
                {
                    _list.SelectedItems?.Add(row);
                }
            }

            if (_formSeen != _model.FormVersion)
            {
                _formSeen = _model.FormVersion;
                _code.Text = _model.CodeText;
                _name.Text = _model.NameText;
                _description.Text = _model.DescriptionText;
                _items.Text = _model.ItemsText;
                _price.Text = _model.PriceText;
                _hours.Text = _model.HoursText;
                _camp.IsChecked = _model.CampCategory;
                _onSale.IsChecked = _model.OnSaleChecked;
            }

            _emptyHint.IsVisible = _model.Goods.Count == 0;
            ShowBoxes();

            _status.Text = _model.Status;
            _saveLayout.IsEnabled = _model.CanArrange && _model.LayoutDirty;
            _resetLayout.IsEnabled = _model.CanArrange && _model.Goods.Count > 0;
            var rows = _model.SelectedRows;
            var puttable = rows.Count(row => !row.Goods.OnSale);
            var takeable = rows.Count(row => row.Goods.OnSale);
            _remove.IsEnabled = rows.Count > 0;
            _toggle.IsEnabled = rows.Count > 0;
            _putGoods.IsEnabled = puttable > 0;
            _takeGoods.IsEnabled = takeable > 0;
            _putGoods.Content = puttable > 1 ? Loc.F(Str.MyShopBulkPutCount, puttable) : Loc.T(Str.MyShopPickerPutOnSale);
            _takeGoods.Content = takeable > 1 ? Loc.F(Str.MyShopBulkTakeCount, takeable) : Loc.T(Str.MyShopPickerTakeOffSale);
            _remove.Content = rows.Count > 1 ? Loc.F(Str.MyShopBulkRemoveCount, rows.Count) : Loc.T(Str.MyShopPageRemoveTheGoods);
        }
        finally
        {
            _refreshing = false;
        }
    }
}
