using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using tPoseidon.Core.ClientArt;
using tPoseidon.Hosting;

namespace tPoseidon.Panel;

public sealed class MyShopCatalogView : StackPanel
{
    private readonly MyShopModel _model;
    private readonly Func<ClientArtLibrary?> _library;
    private readonly ComboBox _group = GmKit.Choice([Loc.T(Str.MyShopModelCharacter), Loc.T(Str.GmBlocksPageMyCamp)], 130);
    private readonly ComboBox _tab = GmKit.Choice([Loc.T(Str.MyShopPickerAllTabs)], 190);
    private readonly ComboBox _sub = GmKit.Choice([Loc.T(Str.MyShopPickerAllSubTabs)], 190);
    private readonly ComboBox _state = GmKit.Choice([Loc.T(Str.MyShopPickerAnyState), Loc.T(Str.MyShopPickerOnSale), Loc.T(Str.MyShopPickerNotOnSale)], 130);
    private readonly TextBox _search = GmKit.Box(Loc.T(Str.MyShopPickerSearch), 260);
    private readonly ListBox _list = new() { Height = 300, Background = Tokens.Surface0, BorderBrush = Tokens.BorderSubtle, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), FontSize = Tokens.FontSizeBody, SelectionMode = SelectionMode.Multiple };
    private readonly TextBlock _hint = new() { Text = Loc.T(Str.MyShopBulkSelectHint), FontSize = Tokens.FontSizeCaption, Foreground = Tokens.TextMuted, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _count = new() { FontSize = Tokens.FontSizeCaption, Foreground = Tokens.TextMuted, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _message = new() { Foreground = Tokens.TextSecondary, TextWrapping = TextWrapping.Wrap, IsVisible = false };
    private readonly Button _put = GmKit.Plain(Loc.T(Str.MyShopPickerPutOnSale), primary: true);
    private readonly Button _take = GmKit.Plain(Loc.T(Str.MyShopPickerTakeOffSale));
    private List<CatalogRow> _pressedSelection = [];
    private CatalogRow? _pressedRow;
    private bool _refreshing;
    private (int Catalog, int Goods) _seen = (-1, -1);
    private (byte Group, int Tab) _tabsFor = (255, -1);

    public MyShopCatalogView(MyShopModel model, Func<ClientArtLibrary?> library)
    {
        _model = model ?? throw new ArgumentNullException(nameof(model));
        _library = library ?? throw new ArgumentNullException(nameof(library));
        Spacing = 6;
        _list.ItemTemplate = new FuncDataTemplate<CatalogRow>((row, _) => row is null ? new Avalonia.Controls.Panel() : RowLine(row), false);
        Children.Add(GmKit.Line(GmKit.Field(Loc.T(Str.MyShopPickerGroup), _group), GmKit.Field(Loc.T(Str.MyShopPickerTab), _tab), GmKit.Field(Loc.T(Str.MyShopPickerSubTab), _sub), GmKit.Field(Loc.T(Str.MyShopPickerState), _state), GmKit.Field(Loc.T(Str.MyShopPickerSearchLabel), _search)));
        Children.Add(_message);
        Children.Add(_hint);
        Children.Add(_list);
        Children.Add(_count);
        Children.Add(GmKit.Line(_put, _take));
        Wire();
        _model.Changed += Refresh;
        AttachedToVisualTree += async (_, _) =>
        {
            await _model.LoadCatalogAsync().ConfigureAwait(true);
        };
        Refresh();
    }

    public ComboBox GroupBox => _group;

    public ComboBox TabBox => _tab;

    public ComboBox SubTabBox => _sub;

    public ComboBox StateBox => _state;

    public TextBox SearchBox => _search;

    public ListBox List => _list;

    public TextBlock Count => _count;

    public TextBlock Message => _message;

    public Button PutButton => _put;

    public Button TakeButton => _take;

    private void Wire()
    {
        _group.SelectionChanged += (_, _) =>
        {
            if (!_refreshing)
            {
                _model.FilterCatalog(group: _group.SelectedIndex == 1 ? ClientGoodsCatalog.CampCategory : ClientGoodsCatalog.CharacterCategory);
            }
        };
        _tab.SelectionChanged += (_, _) =>
        {
            if (!_refreshing && _tab.SelectedIndex >= 0)
            {
                var tabs = _model.Categories.Group(_model.CatalogGroup).Tabs;
                _model.FilterCatalog(tab: _tab.SelectedIndex == 0 || _tab.SelectedIndex > tabs.Count ? 0 : tabs[_tab.SelectedIndex - 1].Code);
            }
        };
        _sub.SelectionChanged += (_, _) =>
        {
            if (!_refreshing && _sub.SelectedIndex >= 0)
            {
                var subs = _model.Categories.TabOf(_model.CatalogTab)?.SubTabs ?? [];
                _model.FilterCatalog(sub: _sub.SelectedIndex == 0 || _sub.SelectedIndex > subs.Count ? 0 : subs[_sub.SelectedIndex - 1].Code);
            }
        };
        _state.SelectionChanged += (_, _) =>
        {
            if (!_refreshing && _state.SelectedIndex >= 0)
            {
                _model.FilterCatalog(state: (CatalogState)_state.SelectedIndex);
            }
        };
        _search.TextChanged += (_, _) =>
        {
            if (!_refreshing)
            {
                _model.FilterCatalog(text: _search.Text ?? string.Empty);
            }
        };
        _list.SelectionChanged += (_, e) =>
        {
            if (_refreshing)
            {
                return;
            }

            var picked = Picked();
            var last = e.AddedItems.OfType<CatalogRow>().LastOrDefault(picked.Contains) ?? picked.LastOrDefault();
            _model.PickStocks(picked.Select(row => row.Entry).ToList(), last?.Entry);
        };
        _put.Click += (_, _) => _model.SetStockSale(_model.StockPicked.Where(entry => !OnSaleNow(entry)).ToList(), true);
        _take.Click += (_, _) => _model.SetStockSale(_model.StockPicked.Where(OnSaleNow).ToList(), false);
        _list.AddHandler(InputElement.PointerPressedEvent, (_, e) =>
        {
            _pressedSelection = Picked();
            _pressedRow = (e.Source as Visual)?.FindAncestorOfType<ListBoxItem>(true)?.DataContext as CatalogRow;
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        PreviewDrag.Source(_list, DragPayload, PreviewDrag.StockFormat, afterSelection: true);
        PreviewDrag.Target(this, (text, _) => DropListed(text), over => _list.BorderBrush = over ? Tokens.Accent : Tokens.BorderSubtle, PreviewDrag.ListedFormat);
    }

    public void DropListed(string payload)
    {
        ArgumentNullException.ThrowIfNull(payload);
        _model.TakeOffListed(PreviewDrag.Split(payload));
    }

    private bool OnSaleNow(ClientGoodsEntry entry) => _model.ShopGoodsOf(entry.GoodsCode)?.OnSale == true;

    private List<CatalogRow> Picked() => _list.SelectedItems?.OfType<CatalogRow>().ToList() ?? [];

    private string? DragPayload()
    {
        var rows = _pressedRow is not null && _pressedSelection.Any(row => row.Entry.GoodsCode == _pressedRow.Entry.GoodsCode) ? _pressedSelection : Picked();
        return rows.Count == 0 ? null : PreviewDrag.Join(rows.Select(row => row.Entry.GoodsCode));
    }

    private StackPanel RowLine(CatalogRow row)
    {
        var entry = row.Entry;
        var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        line.Children.Add(new GmPictureSlot(_library, GmPicker.IconRowBox, 1, _model.IconOf(entry)));
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var head = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        head.Children.Add(new TextBlock { Text = entry.Name, FontWeight = FontWeight.SemiBold });
        if (row.OnSale)
        {
            head.Children.Add(new TextBlock { Text = Loc.T(Str.MyShopPickerOnSale), Foreground = Tokens.TextSecondary });
        }
        else if (row.InShop)
        {
            head.Children.Add(new TextBlock { Text = Loc.T(Str.MyShopPickerOffSale), Foreground = Tokens.TextMuted });
        }

        text.Children.Add(head);
        text.Children.Add(new TextBlock { Text = Detail(entry), FontSize = Tokens.FontSizeCaption, Foreground = Tokens.TextMuted });
        line.Children.Add(text);
        return line;
    }

    public string Detail(ClientGoodsEntry entry)
    {
        var period = entry.Hours > 0 ? Loc.F(Str.MyShopModelHours, entry.Hours.ToString(CultureInfo.InvariantCulture)) : Loc.T(Str.MyShopModelPermanent);
        var items = string.Join(", ", entry.Items.Select(item => Loc.F(Str.MyShopModelX, item.ItemIndex.ToString(CultureInfo.InvariantCulture), item.ItemCount.ToString(CultureInfo.InvariantCulture))));
        return Loc.F(Str.MyShopPickerLine, entry.GoodsCode, Loc.F(Str.MyShopModelCash, entry.Price.ToString(CultureInfo.InvariantCulture)), period, items, _model.Categories.NameOf(entry.Tab, entry.Sub));
    }

    private void Refresh()
    {
        _refreshing = true;
        try
        {
            _group.SelectedIndex = _model.CatalogGroup == ClientGoodsCatalog.CampCategory ? 1 : 0;
            var group = _model.Categories.Group(_model.CatalogGroup);
            if (_tabsFor != (_model.CatalogGroup, _model.CatalogTab) || _tab.ItemCount != group.Tabs.Count + 1)
            {
                _tabsFor = (_model.CatalogGroup, _model.CatalogTab);
                _tab.ItemsSource = new[] { Loc.T(Str.MyShopPickerAllTabs) }.Concat(group.Tabs.Select(tab => tab.Name)).ToList();
                var subs = _model.Categories.TabOf(_model.CatalogTab)?.SubTabs ?? [];
                _sub.ItemsSource = new[] { Loc.T(Str.MyShopPickerAllSubTabs) }.Concat(subs.Select(sub => sub.Name)).ToList();
            }

            var tabIndex = group.Tabs.ToList().FindIndex(tab => tab.Code == _model.CatalogTab);
            _tab.SelectedIndex = tabIndex < 0 ? 0 : tabIndex + 1;
            var subList = _model.Categories.TabOf(_model.CatalogTab)?.SubTabs ?? [];
            var subIndex = subList.ToList().FindIndex(sub => sub.Code == _model.CatalogSub);
            _sub.SelectedIndex = subIndex < 0 ? 0 : subIndex + 1;
            _state.SelectedIndex = (int)_model.CatalogFilterState;
            if ((_search.Text ?? string.Empty) != _model.CatalogText)
            {
                _search.Text = _model.CatalogText;
            }

            var key = (_model.CatalogVersion, _model.GoodsVersion);
            if (key != _seen)
            {
                _seen = key;
                var rows = _model.CatalogRows.ToList();
                _list.ItemsSource = rows;
                _count.Text = Loc.F(Str.MyShopPickerCount, rows.Count, _model.Catalog.Count);
                _message.IsVisible = !_model.CatalogLoaded || rows.Count == 0;
                _message.Text = !_model.CatalogLoaded
                    ? (_model.CatalogProblem.Length > 0 ? _model.CatalogProblem : Loc.T(Str.MyShopPickerReading))
                    : Loc.T(Str.MyShopPickerNoMatch);
            }

            var wanted = _model.StockPicked.Select(entry => entry.GoodsCode).ToHashSet();
            var rowsNow = _list.ItemsSource as List<CatalogRow> ?? [];
            var current = Picked();
            if (!current.Select(row => row.Entry.GoodsCode).ToHashSet().SetEquals(wanted) || current.Count != wanted.Count)
            {
                _list.SelectedItems?.Clear();
                foreach (var row in rowsNow.Where(row => wanted.Contains(row.Entry.GoodsCode)))
                {
                    _list.SelectedItems?.Add(row);
                }
            }

            var chosen = Picked();
            var puttable = chosen.Count(row => !row.OnSale);
            var takeable = chosen.Count(row => row.OnSale);
            _put.IsEnabled = puttable > 0;
            _take.IsEnabled = takeable > 0;
            _put.Content = puttable > 1 ? Loc.F(Str.MyShopBulkPutCount, puttable) : Loc.T(Str.MyShopPickerPutOnSale);
            _take.Content = takeable > 1 ? Loc.F(Str.MyShopBulkTakeCount, takeable) : Loc.T(Str.MyShopPickerTakeOffSale);
        }
        finally
        {
            _refreshing = false;
        }
    }
}
