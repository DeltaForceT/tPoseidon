using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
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
    private readonly ListBox _list = new() { Height = 300, Background = Tokens.Surface0, BorderBrush = Tokens.BorderSubtle, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), FontSize = Tokens.FontSizeBody };
    private readonly TextBlock _count = new() { FontSize = Tokens.FontSizeCaption, Foreground = Tokens.TextMuted, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _message = new() { Foreground = Tokens.TextSecondary, TextWrapping = TextWrapping.Wrap, IsVisible = false };
    private readonly Button _put = GmKit.Plain(Loc.T(Str.MyShopPickerPutOnSale), primary: true);
    private readonly Button _take = GmKit.Plain(Loc.T(Str.MyShopPickerTakeOffSale));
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
        _list.SelectionChanged += (_, _) =>
        {
            if (!_refreshing && _list.SelectedItem is CatalogRow row)
            {
                _model.PickStock(row.Entry);
            }
        };
        _put.Click += (_, _) => _model.SetStockSale(true);
        _take.Click += (_, _) => _model.SetStockSale(false);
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

            var stockCode = _model.Stock?.GoodsCode;
            var rowsNow = _list.ItemsSource as List<CatalogRow> ?? [];
            _list.SelectedIndex = stockCode is { } code ? rowsNow.FindIndex(row => row.Entry.GoodsCode == code) : -1;
            var selected = _list.SelectedItem as CatalogRow;
            _put.IsEnabled = selected is { OnSale: false };
            _take.IsEnabled = selected is { OnSale: true };
        }
        finally
        {
            _refreshing = false;
        }
    }
}
