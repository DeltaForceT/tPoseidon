using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using tPoseidon.Hosting;

namespace tPoseidon.Panel;

public enum ShopsSection
{
    Sellers,
    MyShop,
}

public sealed class ShopsWindow : Window
{
    private readonly Dictionary<ShopsSection, (Button Button, Control Page)> _sections = [];
    private readonly IDisposable? _owned;

    public ShopsWindow(PanelHost host)
        : this(host, new ShopsBackend((host ?? throw new ArgumentNullException(nameof(host))).Paths, () => host.Settings))
    {
    }

    private ShopsWindow(PanelHost host, ShopsBackend backend)
        : this(Models(backend, new PanelShopsApply(host)), backend)
    {
    }

    public ShopsWindow(ShopsModel sellers, MyShopModel myShop, IDisposable? owned = null)
        : this((sellers, myShop), owned)
    {
    }

    private ShopsWindow((ShopsModel Sellers, MyShopModel MyShop) models, IDisposable? owned)
    {
        Sellers = models.Sellers ?? throw new ArgumentNullException(nameof(models));
        MyShop = models.MyShop ?? throw new ArgumentNullException(nameof(models));
        _owned = owned;
        SellersPage = new ShopsSellersPage(Sellers);
        MyShopPage = new MyShopPage(MyShop, () => Sellers.ArtLibrary);
        Title = "tPoseidon shops";
        Width = 1180;
        Height = 780;
        MinWidth = 900;
        MinHeight = 520;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        FontFamily = Tokens.UiFont;
        FontSize = Tokens.FontSizeBody;
        Foreground = Tokens.TextPrimary;
        Background = Tokens.Surface0;
        UseLayoutRounding = true;
        Icon = PanelAssets.WindowIcon();
        _sections[ShopsSection.Sellers] = (NavButton("NPC sellers and goods", ShopsSection.Sellers), SellersPage);
        _sections[ShopsSection.MyShop] = (NavButton("My Shop", ShopsSection.MyShop), MyShopPage);
        Content = BuildLayout();
        ShowSection(ShopsSection.Sellers);
        Opened += (_, _) => Sellers.EnsureLoaded();
        Closed += (_, _) => _owned?.Dispose();
        Activated += (_, _) => Motion.Shared.SetFocused(true);
        Deactivated += (_, _) => Motion.Shared.SetFocused(false);
    }

    public ShopsModel Sellers { get; }

    public MyShopModel MyShop { get; }

    public ShopsSellersPage SellersPage { get; }

    public MyShopPage MyShopPage { get; }

    public ShopsSection Current { get; private set; }

    public IReadOnlyList<string> Sections => _sections.Values.Select(entry => entry.Button.Content as string ?? string.Empty).ToList();

    public bool PageVisible(ShopsSection section) => _sections[section].Page.IsVisible;

    public void ShowSection(ShopsSection section)
    {
        Current = section;
        foreach (var (key, entry) in _sections)
        {
            entry.Page.IsVisible = key == section;
            entry.Button.FontWeight = key == section ? FontWeight.Bold : FontWeight.Normal;
        }

        if (section == ShopsSection.MyShop && MyShop.Goods.Count == 0)
        {
            MyShop.Refresh();
        }
    }

    private static (ShopsModel, MyShopModel) Models(ShopsBackend backend, IShopsApply apply)
    {
        var sellers = new ShopsModel(backend.LoadSource, backend.OverridesPath, apply, backend.ClientFolderPath);
        return (sellers, new MyShopModel(backend.OpenStore, backend.PublishTarget, apply.Log, backend.LayoutPath, () => ClientGoodsCategories.Load(backend.ClientFolderPath), () => sellers.Art));
    }

    private Button NavButton(string title, ShopsSection section)
    {
        var button = new Button { Content = title, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left, Height = 34, MinHeight = 0 };
        button.Classes.Add("flat");
        button.Click += (_, _) => ShowSection(section);
        return button;
    }

    private Grid BuildLayout()
    {
        var nav = new StackPanel { Spacing = 4, Margin = new Thickness(16, 20) };
        nav.Children.Add(new TextBlock { Text = "Shops", FontSize = 16, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 0, 0, 8) });
        foreach (var (button, _) in _sections.Values)
        {
            nav.Children.Add(button);
        }

        nav.Children.Add(new TextBlock { Text = "Edit what every NPC seller on every map sells, at which prices, and the goods of the My Shop. Changes reach the running game servers when you save.", FontSize = Tokens.FontSizeCaption, Foreground = Tokens.TextMuted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 16, 0, 0) });
        var content = new StackPanel { Margin = new Thickness(24, 16, 24, 16) };
        foreach (var (_, page) in _sections.Values)
        {
            content.Children.Add(page);
        }

        var scroll = new ScrollViewer { Content = content, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(200)));
        grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        Grid.SetColumn(scroll, 1);
        grid.Children.Add(new Border { Background = Tokens.Surface1, BorderBrush = Tokens.BorderSubtle, BorderThickness = new Thickness(0, 0, 1, 0), Child = nav });
        grid.Children.Add(scroll);
        return grid;
    }
}
