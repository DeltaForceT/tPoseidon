using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using tPoseidon.Core.ClientArt;

namespace tPoseidon.Panel;

public sealed class MyShopPage : StackPanel
{
    private readonly MyShopModel _model;
    private readonly ListBox _list = new() { MinHeight = 120, MaxHeight = 260, Background = Tokens.Surface0 };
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
    private readonly Button _refresh = GmKit.Plain(Loc.T(Str.MyShopPageLoadAgain));
    private readonly Button _build = GmKit.Plain(Loc.T(Str.MyShopPageBuildTheClientFile), primary: true);
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, Foreground = Tokens.TextSecondary };
    private readonly Button _saveLayout = GmKit.Plain(Loc.T(Str.MyShopPageSaveTheLayout));
    private readonly Button _resetLayout = GmKit.Plain(Loc.T(Str.MyShopPageBackToTheDatabaseOrder));
    private readonly MyShopWindowPreview _preview;
    private readonly Func<ClientArtLibrary?> _library;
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
            GmKit.Line(_toggle, _remove, _refresh)));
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

    public Button RefreshButton => _refresh;

    public Button BuildButton => _build;

    public TextBlock StatusText => _status;

    private void Wire()
    {
        _list.SelectionChanged += (_, _) =>
        {
            if (!_refreshing)
            {
                _model.Choose(_list.SelectedIndex >= 0 && _list.SelectedIndex < _model.Goods.Count ? _model.Goods[_list.SelectedIndex] : null);
            }
        };
        _save.Click += (_, _) => Act(_model.SaveGoods);
        _saveSell.Click += (_, _) =>
        {
            _onSale.IsChecked = true;
            Act(_model.SaveGoodsAndBuild);
        };
        _remove.Click += (_, _) => _model.RemoveGoods();
        _toggle.Click += (_, _) => _model.ToggleSale();
        _refresh.Click += (_, _) => _model.Refresh();
        _build.Click += (_, _) => _model.BuildClientFile();
        _saveLayout.Click += (_, _) => _model.SaveLayout();
        _resetLayout.Click += (_, _) => _model.ResetLayout();
    }

    private StackPanel GoodsLine(MyShopRow row)
    {
        var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        line.Children.Add(new GmPictureSlot(_library, GmPicker.IconRowBox, 1, _model.IconOf(row.Goods)));
        line.Children.Add(new TextBlock { Text = row.Display, VerticalAlignment = VerticalAlignment.Center });
        return line;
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

            _list.SelectedIndex = _model.Selected is { } chosen ? _model.Goods.FindIndex(row => row.Goods.GoodsCode == chosen.Goods.GoodsCode) : -1;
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

            _status.Text = _model.Status;
            _saveLayout.IsEnabled = _model.CanArrange && _model.LayoutDirty;
            _resetLayout.IsEnabled = _model.CanArrange && _model.Goods.Count > 0;
            _remove.IsEnabled = _model.Selected is not null;
            _toggle.IsEnabled = _model.Selected is not null;
        }
        finally
        {
            _refreshing = false;
        }
    }
}
