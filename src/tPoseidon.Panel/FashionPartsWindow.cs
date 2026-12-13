using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using tPoseidon.Core.ClientArt.Studio;
using tPoseidon.Core.Content;

namespace tPoseidon.Panel;

public sealed class FashionPartsWindow : GameWindow
{
    public const int Shown = 60;
    private const int TileSide = 72;

    private readonly FashionDrawing _drawing;
    private readonly TextBox _search = GmKit.Box(Loc.T(Str.FashionSearch), 240);
    private readonly Button _previous = GmKit.Plain("‹");
    private readonly Button _next = GmKit.Plain("›");
    private readonly TextBlock _pages = new() { VerticalAlignment = VerticalAlignment.Center, FontSize = Tokens.FontSizeCaption, Foreground = Tokens.TextSecondary };
    private readonly WrapPanel _tiles = new() { Orientation = Orientation.Horizontal };
    private readonly Button _onTop = GmKit.Plain(Loc.T(Str.DrawPartsOnTop), primary: true);
    private readonly Button _behind = GmKit.Plain(Loc.T(Str.DrawPartsBehind));
    private readonly Button _here = GmKit.Plain(Loc.T(Str.DrawPartsHere));
    private readonly TextBlock _chosenName = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 6) };
    private IReadOnlyList<FashionBase> _found = [];
    private FashionBase? _chosen;
    private int _page;

    public FashionPartsWindow(FashionDrawing drawing)
    {
        _drawing = drawing ?? throw new ArgumentNullException(nameof(drawing));
        Title = Loc.T(Str.DrawPartsTitle);
        Width = 720;
        Height = 620;
        MinWidth = 520;
        MinHeight = 400;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        FontFamily = Tokens.UiFont;
        FontSize = Tokens.FontSizeBody;
        Foreground = Tokens.TextPrimary;
        Background = Tokens.Surface0;
        UseLayoutRounding = true;
        Icon = PanelAssets.WindowIcon();
        _search.Margin = new Thickness(0, 0, 10, 6);
        var top = new StackPanel { Children = { GmKit.Hint(Loc.T(Str.DrawPartsNote)), GmKit.Line(_search, _previous, _next, _pages) } };
        var grid = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto"), Margin = new Thickness(12) };
        grid.Children.Add(top);
        var list = new ScrollViewer { Content = _tiles, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        Grid.SetRow(list, 1);
        grid.Children.Add(list);
        var bottom = GmKit.Line(_chosenName, _onTop, _behind, _here);
        bottom.Margin = new Thickness(0, 10, 0, 0);
        Grid.SetRow(bottom, 2);
        grid.Children.Add(bottom);
        Content = grid;
        _search.TextChanged += (_, _) => Find();
        _previous.Click += (_, _) => Turn(-1);
        _next.Click += (_, _) => Turn(1);
        _onTop.Click += (_, _) => Use(part => _drawing.Add(part, behind: false));
        _behind.Click += (_, _) => Use(part => _drawing.Add(part, behind: true));
        _here.Click += (_, _) => Use(part => _drawing.AddHere(part));
        Find();
    }

    public IReadOnlyList<Button> Tiles => _tiles.Children.OfType<Button>().ToList();

    public Button OnTopButton => _onTop;

    public Button HereButton => _here;

    private void Use(Action<FashionBase> add)
    {
        if (_chosen is not { } part) return;
        add(part);
        Close();
    }

    private void Find()
    {
        _found = _drawing.Parts(_search.Text ?? string.Empty);
        _page = 0;
        Show();
    }

    private void Turn(int steps)
    {
        _page = Math.Clamp(_page + steps, 0, Math.Max(0, (_found.Count - 1) / Shown));
        Show();
    }

    private new void Show()
    {
        _tiles.Children.Clear();
        foreach (var part in _found.Skip(_page * Shown).Take(Shown))
        {
            if (_drawing.Look(part) is not { IsBlank: false } worn) continue;
            var picture = ArtRoom.Crop(worn);
            var image = new Image { Source = GmBitmaps.Of(picture), Width = TileSide, Height = TileSide, Stretch = picture is { Width: <= TileSide, Height: <= TileSide } ? Stretch.None : Stretch.Uniform };
            RenderOptions.SetBitmapInterpolationMode(image, BitmapInterpolationMode.None);
            var tile = new Button { Content = image, Padding = new Thickness(2), MinHeight = 0, Margin = new Thickness(0, 0, 6, 6), BorderThickness = new Thickness(2), Background = Tokens.Surface1, BorderBrush = Tokens.BorderSubtle, CornerRadius = new CornerRadius(6) };
            ToolTip.SetTip(tile, part.Name);
            tile.Click += (_, _) => Choose(part, tile);
            _tiles.Children.Add(tile);
        }

        _pages.Text = Loc.F(Str.FashionPages, _page + 1, Math.Max(1, (_found.Count + Shown - 1) / Shown), _found.Count);
        Choose(null, null);
    }

    private void Choose(FashionBase? part, Button? tile)
    {
        _chosen = part;
        _chosenName.Text = part?.Name ?? Loc.T(Str.DrawPartsChoose);
        foreach (var other in Tiles) other.BorderBrush = ReferenceEquals(other, tile) ? Tokens.Accent : Tokens.BorderSubtle;
        _onTop.IsEnabled = _behind.IsEnabled = _here.IsEnabled = part is not null;
    }
}
