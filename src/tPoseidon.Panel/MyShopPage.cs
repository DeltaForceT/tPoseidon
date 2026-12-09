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
    private readonly TextBox _code = GmKit.Box("Number", 90);
    private readonly TextBox _name = GmKit.Box("Name players see", 240);
    private readonly TextBox _description = GmKit.Box("Description", 360);
    private readonly TextBox _items = GmKit.Box("38001, 64321x2", 300);
    private readonly TextBox _price = GmKit.Box("Cash", 90);
    private readonly TextBox _hours = GmKit.Box("0 for permanent", 120, "0");
    private readonly CheckBox _camp = new() { Content = "My Camp item", VerticalAlignment = VerticalAlignment.Center };
    private readonly Button _save = GmKit.Plain("Save goods", primary: true);
    private readonly Button _remove = GmKit.Plain("Remove the goods");
    private readonly Button _toggle = GmKit.Plain("Put on or take off sale");
    private readonly Button _refresh = GmKit.Plain("Load again");
    private readonly Button _build = GmKit.Plain("Build the client file", primary: true);
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, Foreground = Tokens.TextSecondary };
    private readonly Button _saveLayout = GmKit.Plain("Save the layout");
    private readonly Button _resetLayout = GmKit.Plain("Back to the database order");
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
        _list.ItemTemplate = new FuncDataTemplate<MyShopRow>((row, _) => row is null ? new Avalonia.Controls.Panel() : GoodsLine(row), false);
        Spacing = 10;
        Children.Add(new TextBlock { Text = "The goods players buy with cash in the My Shop window. They live in the database, so the database must run. After a change, build the client file and publish the launcher update so players see it.", Foreground = Tokens.TextSecondary, TextWrapping = TextWrapping.Wrap });
        Children.Add(GmKit.Section(
            "Goods in the My Shop",
            null,
            new Border { Background = Tokens.Surface0, BorderBrush = Tokens.BorderSubtle, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Child = _list },
            GmKit.Line(_toggle, _remove, _refresh)));
        Children.Add(GmKit.Section(
            "The My Shop window",
            "How the goods sit in the game's My Shop window: the group, the tab and the sub-tab, and the order inside them. Drag a goods onto another goods to put it there, hold Ctrl to swap the two, or drop it on a tab or sub-tab button to move it there. Save the layout, then build the client file so players see it. The layout is kept in the server data folder, not in the database. Only the goods in this list can be moved; the goods of the client's own file keep their places. Where the client sorts a tab by itself, its own sort wins.",
            _preview,
            GmKit.Line(_saveLayout, _resetLayout)));
        Children.Add(GmKit.Section(
            "Add or change goods",
            "A goods code that already exists is changed. Items are item numbers, with an optional count (x2) and class (@1 normal, @2 shop item).",
            GmKit.Line(GmKit.Field("Goods code", _code), GmKit.Field("Name", _name), GmKit.Field("Description", _description)),
            GmKit.Line(GmKit.Field("Items", _items), GmKit.Field("Price in cash", _price), GmKit.Field("Hours (0 permanent)", _hours), _camp),
            GmKit.Line(_save)));
        Children.Add(GmKit.Section(
            "Client file",
            "Builds data\\libcmgds.dat from the client's own file and the goods on sale, into the updates folder.",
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
            }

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
