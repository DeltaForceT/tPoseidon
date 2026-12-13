using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using tPoseidon.Core.ClientArt;

namespace tPoseidon.Panel;

public sealed class MyShopItemPicker : StackPanel
{
    private readonly MyShopModel _model;
    private readonly Func<ClientArtLibrary?> _library;
    private readonly ComboBox _kind = GmKit.Choice([Loc.T(Str.MyShopItemPickerCharacterItems), Loc.T(Str.MyShopItemPickerCampItems)], 150);
    private readonly TextBox _search = GmKit.Box(Loc.T(Str.MyShopItemPickerSearch), 260);
    private readonly TextBox _count = GmKit.Box(Loc.T(Str.MyShopItemPickerHowMany), 70, "1");
    private readonly ListBox _list = new() { Height = 200, Background = Tokens.Surface0, BorderBrush = Tokens.BorderSubtle, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), FontSize = Tokens.FontSizeBody };
    private readonly Button _add = GmKit.Plain(Loc.T(Str.MyShopItemPickerAddToTheItems), primary: true);
    private readonly TextBlock _note = new() { Foreground = Tokens.TextSecondary, TextWrapping = TextWrapping.Wrap };
    private bool _refreshing;
    private int _seen = -1;

    public MyShopItemPicker(MyShopModel model, Func<ClientArtLibrary?> library)
    {
        _model = model ?? throw new ArgumentNullException(nameof(model));
        _library = library ?? throw new ArgumentNullException(nameof(library));
        Spacing = 6;
        _list.ItemTemplate = new FuncDataTemplate<ItemPick>((pick, _) => pick is null ? new Avalonia.Controls.Panel() : Line(pick), false);
        Children.Add(GmKit.Line(GmKit.Field(Loc.T(Str.MyShopItemPickerKind), _kind), GmKit.Field(Loc.T(Str.MyShopItemPickerSearchLabel), _search), GmKit.Field(Loc.T(Str.MyShopItemPickerCountLabel), _count), _add));
        Children.Add(_note);
        Children.Add(_list);
        _kind.SelectionChanged += (_, _) =>
        {
            if (!_refreshing)
            {
                _model.ShowItemKind(_kind.SelectedIndex == 1);
            }
        };
        _search.TextChanged += (_, _) =>
        {
            if (!_refreshing)
            {
                _model.SearchItems(_search.Text ?? string.Empty);
            }
        };
        _count.TextChanged += (_, _) => _model.ItemCount = _count.Text ?? string.Empty;
        _list.SelectionChanged += (_, _) =>
        {
            if (!_refreshing)
            {
                _model.ItemChosen = _list.SelectedItem as ItemPick;
                _add.IsEnabled = _model.ItemChosen is not null;
            }
        };
        _add.Click += (_, _) => _model.AddChosenItem();
        _model.Changed += Refresh;
        AttachedToVisualTree += (_, _) =>
        {
            if (_model.HasItemCatalog && _model.ItemResultsVersion == 0)
            {
                _model.SearchItems(_search.Text ?? string.Empty);
            }
        };
        Refresh();
    }

    public ComboBox KindBox => _kind;

    public TextBox SearchBox => _search;

    public TextBox CountBox => _count;

    public ListBox List => _list;

    public Button AddButton => _add;

    public TextBlock Note => _note;

    private StackPanel Line(ItemPick pick)
    {
        var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        line.Children.Add(new GmPictureSlot(_library, GmPicker.IconRowBox, 1, pick.Art));
        line.Children.Add(new TextBlock { Text = Loc.F(Str.MyShopItemPickerLine, pick.Name, pick.Id.ToString(CultureInfo.InvariantCulture)), VerticalAlignment = VerticalAlignment.Center });
        return line;
    }

    private void Refresh()
    {
        _refreshing = true;
        try
        {
            _kind.SelectedIndex = _model.ItemCamp ? 1 : 0;
            _note.IsVisible = !_model.HasItemCatalog;
            _note.Text = Loc.T(Str.MyShopItemPickerNoGameData);
            if (_seen != _model.ItemResultsVersion)
            {
                _seen = _model.ItemResultsVersion;
                _list.ItemsSource = _model.ItemResults.ToList();
            }

            if (_model.ItemChosen is null)
            {
                _list.SelectedIndex = -1;
            }

            _add.IsEnabled = _model.ItemChosen is not null;
        }
        finally
        {
            _refreshing = false;
        }
    }
}
