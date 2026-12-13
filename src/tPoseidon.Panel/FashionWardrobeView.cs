using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using tPoseidon.Core.ClientArt.Outfits;

namespace tPoseidon.Panel;

public sealed class FashionWardrobeView : StackPanel
{
    private const double TileBox = 42;

    private readonly FashionModel _model;
    private readonly Dictionary<int, ToggleButton> _types = [];
    private readonly TextBox _search = GmKit.Box(Loc.T(Str.FashionSearch), 200);
    private readonly CheckBox _mine = new() { Content = Loc.T(Str.FashionOnlyMine) };
    private readonly Button _previous = GmKit.Plain("‹");
    private readonly Button _next = GmKit.Plain("›");
    private readonly TextBlock _pages = new() { VerticalAlignment = VerticalAlignment.Center, FontSize = Tokens.FontSizeCaption, Foreground = Tokens.TextSecondary };
    private readonly WrapPanel _tiles = new() { Orientation = Orientation.Horizontal, MinHeight = TileBox + 4 };
    private readonly TextBlock _chosen = new() { FontSize = Tokens.FontSizeCaption, Foreground = Tokens.TextSecondary };
    private IReadOnlyList<FashionChoice> _shown = [];
    private Task _icons = Task.CompletedTask;

    public FashionWardrobeView(FashionModel model)
    {
        _model = model ?? throw new ArgumentNullException(nameof(model));
        Spacing = 6;
        var chips = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var type in FashionModel.Types)
        {
            var chip = new ToggleButton { Content = NameOf(type), Height = GameSkin.ControlHeight + 4, MinHeight = 0, Padding = new Thickness(10, 0), Margin = new Thickness(0, 0, 4, 4), VerticalContentAlignment = VerticalAlignment.Center, Foreground = Tokens.TextPrimary };
            chip.Classes.Add("chip");
            chip.Click += (_, _) =>
            {
                _model.SelectType(type);
                chip.IsChecked = true;
            };
            chips.Children.Add(chip);
            _types[type] = chip;
        }

        Children.Add(chips);
        var pager = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(0, 0, 0, 6) };
        pager.Children.Add(_previous);
        pager.Children.Add(_pages);
        pager.Children.Add(_next);
        _search.Margin = new Thickness(0, 0, 10, 6);
        _mine.Margin = new Thickness(0, 0, 14, 6);
        var line = new WrapPanel { Orientation = Orientation.Horizontal };
        line.Children.Add(_search);
        line.Children.Add(_mine);
        line.Children.Add(pager);
        Children.Add(line);
        Children.Add(_tiles);
        Children.Add(_chosen);
        _search.TextChanged += (_, _) => _model.Filter(search: _search.Text ?? string.Empty);
        _mine.IsCheckedChanged += (_, _) => _model.Filter(onlyMine: _mine.IsChecked == true);
        _previous.Click += (_, _) => _model.TurnPage(-1);
        _next.Click += (_, _) => _model.TurnPage(1);
    }

    public Task IconsReady => _icons;

    public IReadOnlyDictionary<int, ToggleButton> TypeChips => _types;

    public TextBox SearchBox => _search;

    public CheckBox MineBox => _mine;

    public IReadOnlyList<Button> Tiles => _tiles.Children.OfType<Button>().ToList();

    public static string NameOf(int type) => Loc.T(type switch
    {
        OutfitRules.Top => Str.FashionKindTop,
        OutfitRules.Jacket => Str.FashionKindJacket,
        OutfitRules.Bottom => Str.FashionKindBottom,
        OutfitRules.Belt => Str.FashionKindBelt,
        OutfitRules.Gloves => Str.FashionKindGloves,
        OutfitRules.Shoes => Str.FashionKindShoes,
        OutfitRules.HeadSide => Str.FashionKindHairpiece,
        OutfitRules.Hat => Str.FashionKindHat,
        OutfitRules.Head => Str.FashionKindHead,
        OutfitRules.Face => Str.FashionKindFace,
        OutfitRules.Cape => Str.FashionKindCape,
        OutfitRules.Weapon => Str.FashionKindWeapon,
        _ => Str.FashionKindShield,
    });

    public void Refresh()
    {
        foreach (var (type, chip) in _types)
        {
            chip.IsChecked = type == _model.SelectedType;
            chip.FontWeight = _model.Worn.ContainsKey(type) ? FontWeight.SemiBold : FontWeight.Normal;
        }

        var all = _model.Choices();
        var pages = Math.Max(1, (all.Count + FashionModel.PageSize - 1) / FashionModel.PageSize);
        _pages.Text = Loc.F(Str.FashionPages, (_model.Page + 1).ToString(CultureInfo.InvariantCulture), pages.ToString(CultureInfo.InvariantCulture), all.Count.ToString(CultureInfo.InvariantCulture));
        _previous.IsEnabled = _model.Page > 0;
        _next.IsEnabled = _model.Page < pages - 1;
        var shown = all.Skip(_model.Page * FashionModel.PageSize).Take(FashionModel.PageSize).ToList();
        if (!shown.SequenceEqual(_shown))
        {
            _shown = shown;
            _tiles.Children.Clear();
            var slots = new List<(FashionChoice Choice, Image Image)>();
            foreach (var choice in shown)
            {
                var image = new Image { Width = 32, Height = 32, Stretch = Stretch.Uniform };
                RenderOptions.SetBitmapInterpolationMode(image, BitmapInterpolationMode.None);
                _tiles.Children.Add(Tile(choice, image));
                slots.Add((choice, image));
            }

            _icons = FillAsync(slots);
        }

        var worn = _model.Selected;
        for (var index = 0; index < _tiles.Children.Count; index++)
        {
            var choice = _shown[index];
            var on = worn is not null && (choice.Mine is { } mine ? mine.ItemId == worn.ItemId : worn.IsNew && choice.Base.Key == worn.Base.Key);
            ((Button)_tiles.Children[index]).BorderBrush = on ? Tokens.Accent : choice.Mine is null ? Tokens.BorderSubtle : Tokens.Success;
        }

        _chosen.Text = worn is null ? Loc.F(Str.FashionWearsNothing, NameOf(_model.SelectedType)) : Loc.F(Str.FashionWears, worn.Name, worn.IsNew && worn.Name != worn.Base.Name ? worn.Base.Name : Loc.F(Str.FashionItemNumber, (worn.IsNew ? worn.Base.Id : worn.ItemId).ToString(CultureInfo.InvariantCulture)));
    }

    private Button Tile(FashionChoice choice, Image image)
    {
        var tile = new Button { Width = TileBox, Height = TileBox, MinHeight = 0, MinWidth = 0, Padding = new Thickness(0), Margin = new Thickness(0, 0, 4, 4), Background = Tokens.Surface0, BorderThickness = new Thickness(1), Content = image, HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center };
        ToolTip.SetTip(tile, choice.Name);
        tile.Click += (_, _) => _model.PutOn(choice);
        PreviewDrag.Source(tile, () => choice.Key, PreviewDrag.FashionFormat);
        return tile;
    }

    private async Task FillAsync(List<(FashionChoice Choice, Image Image)> slots)
    {
        foreach (var (choice, image) in slots)
        {
            if (_shown.Count == 0 || !_shown.Contains(choice)) return;
            if (await Task.Run(() => _model.Icon(choice)).ConfigureAwait(true) is { } picture) image.Source = GmBitmaps.Of(picture);
        }
    }
}
