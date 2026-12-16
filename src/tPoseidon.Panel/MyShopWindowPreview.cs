using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using tPoseidon.Core.ClientArt;

namespace tPoseidon.Panel;

public sealed class MyShopWindowPreview : Border
{
    public const double PreviewWidth = ShopPreviewSpec.MyShopSceneWidth;
    public const double PreviewHeight = ShopPreviewSpec.MyShopSceneHeight;

    private static readonly IBrush Paper = new SolidColorBrush(Color.Parse("#F1EDE4"));
    private static readonly IBrush Line = new SolidColorBrush(Color.Parse("#B9B2A1"));
    private static readonly IBrush Ink = new SolidColorBrush(Color.Parse("#575757"));
    private static readonly IBrush Light = new SolidColorBrush(Color.Parse("#FFFFFF"));
    private static readonly IBrush Dim = new SolidColorBrush(Color.Parse("#9A9A9A"));
    private static readonly IBrush Veil = new SolidColorBrush(Color.Parse("#B0F1EDE4"));
    private static readonly IBrush Chosen = new SolidColorBrush(Color.Parse("#3C7DDB"));

    private static readonly string[] SubFormats = [PreviewDrag.Format, PreviewDrag.StockFormat];

    private readonly MyShopModel _model;
    private readonly Func<ClientArtLibrary?> _library;
    private readonly ClientPieceSurface _surface;
    private readonly Canvas _scene = new() { Width = ShopPreviewSpec.MyShopSceneWidth, Height = ShopPreviewSpec.MyShopSceneHeight };
    private readonly Canvas _groups = new();
    private readonly Canvas _tabs = new();
    private readonly Canvas _subs = new();
    private readonly Canvas _cards = new();
    private readonly Canvas _pager = new();
    private readonly TextBlock _empty = new() { Text = Loc.T(Str.MyShopWindowPreviewNoGoodsInThisTab), Foreground = Dim, TextWrapping = TextWrapping.Wrap, Width = 400 };
    private readonly TextBlock _noClient = new() { Text = Loc.T(Str.MyShopWindowPreviewSetTheClientFolderTo), Foreground = Dim, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, Width = 400, FontSize = 16 };
    private (byte Group, int Tab, int Sub) _seen = (255, -1, -1);
    private int _page;

    public MyShopWindowPreview(MyShopModel model, Func<ClientArtLibrary?> library)
    {
        _model = model ?? throw new ArgumentNullException(nameof(model));
        _library = library ?? throw new ArgumentNullException(nameof(library));
        Width = PreviewWidth;
        Height = PreviewHeight;
        ClipToBounds = true;
        _surface = new ClientPieceSurface(_library) { Width = ShopPreviewSpec.MyShopSceneWidth, Height = ShopPreviewSpec.MyShopSceneHeight };
        RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.None);
        Background = Brushes.Transparent;
        Child = new Viewbox { Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, Child = _scene };
        PreviewDrag.Target(this, (_, text, _) => DropStock(text), null, [PreviewDrag.StockFormat]);
        _model.Changed += Refresh;
        Refresh();
    }

    public Canvas Cards => _cards;

    public Canvas TabStrip => _tabs;

    public Canvas SubTabStrip => _subs;

    public Canvas GroupStrip => _groups;

    public Canvas Pager => _pager;

    public Canvas Scene => _scene;

    public ClientPieceSurface Surface => _surface;

    public int Page => _page;

    public int PageCount => Math.Max(1, (_model.ViewRows.Count + ShopPreviewSpec.MyShopCardsPerPage - 1) / ShopPreviewSpec.MyShopCardsPerPage);

    public void ShowPage(int page)
    {
        _page = Math.Clamp(page, 0, PageCount - 1);
        Refresh();
    }

    public void Refresh()
    {
        var key = (_model.ViewGroup, _model.ViewTab, _model.ViewSub);
        if (key != _seen)
        {
            _seen = key;
            _page = 0;
        }

        _page = Math.Clamp(_page, 0, PageCount - 1);
        _scene.Children.Clear();
        _surface.Clear();
        _groups.Children.Clear();
        _tabs.Children.Clear();
        _subs.Children.Clear();
        _cards.Children.Clear();
        _pager.Children.Clear();
        DrawBackdrop();
        _scene.Children.Add(_surface);
        BuildStrips();
        BuildCards();
        BuildPager();
        foreach (var layer in new Control[] { _groups, _tabs, _subs, _cards, _pager })
        {
            _scene.Children.Add(layer);
        }

        if (!_surface.HasArt)
        {
            Canvas.SetLeft(_noClient, 200);
            Canvas.SetTop(_noClient, 300);
            _scene.Children.Add(_noClient);
        }
    }

    private void DrawBackdrop()
    {
        if (!_surface.HasArt)
        {
            _scene.Background = Paper;
            return;
        }

        _scene.Background = null;
        var back = ShopPreviewSpec.MyShopBackSheet;
        var library = _library()!;
        var top = library.Image(back, ShopPreviewSpec.MyShopBackSliceTop);
        var upper = library.Image(back, ShopPreviewSpec.MyShopBackSliceUpper);
        var bottom = library.Image(back, ShopPreviewSpec.MyShopBackSliceBottom);
        if (top is not null && upper is not null && bottom is not null)
        {
            var topY = ShopPreviewSpec.MyShopBackSliceTopOffset;
            var upperY = topY + top.Height;
            var stretchY = upperY + upper.Height;
            _surface.Place(back, ShopPreviewSpec.MyShopBackSliceTop, new PieceRect(ShopPreviewSpec.MyShopBackSliceX, topY, top.Width, top.Height));
            _surface.Place(back, ShopPreviewSpec.MyShopBackSliceUpper, new PieceRect(ShopPreviewSpec.MyShopBackSliceX, upperY, upper.Width, upper.Height));
            _surface.Place(back, ShopPreviewSpec.MyShopBackSliceStretch, new PieceRect(ShopPreviewSpec.MyShopBackSliceX, stretchY, upper.Width, ShopPreviewSpec.MyShopSceneHeight - bottom.Height - stretchY));
            _surface.Place(back, ShopPreviewSpec.MyShopBackSliceBottom, new PieceRect(ShopPreviewSpec.MyShopBackSliceX, ShopPreviewSpec.MyShopSceneHeight - bottom.Height, bottom.Width, bottom.Height));
        }

        var sheet = ShopPreviewSpec.MyShopSheet;
        _surface.PlaceAt(sheet, ShopPreviewSpec.MyShopFrameMainMenuImage, 0, ShopPreviewSpec.MyShopFrameMainMenuY);
        _surface.PlaceAt(sheet, ShopPreviewSpec.MyShopFrameMenuImage, 0, ShopPreviewSpec.MyShopFrameMenuY);
        _surface.PlaceAt(sheet, ShopPreviewSpec.MyShopPageBackImage, ShopPreviewSpec.MyShopPageBackX, ShopPreviewSpec.MyShopPagerTop);
        _surface.PlaceAt(sheet, ShopPreviewSpec.MyShopInventoryImage, ShopPreviewSpec.MyShopBackdropRightX, ShopPreviewSpec.MyShopBackdropRightY);
    }

    private void BuildStrips()
    {
        var categories = _model.Categories;
        var modeAt = new[] { (ShopPreviewSpec.MyShopModeCharacterX, ShopPreviewSpec.MyShopModeCharacterImage, ShopPreviewSpec.MyShopModeCharacterOffsetY), (ShopPreviewSpec.MyShopModeCampX, ShopPreviewSpec.MyShopModeCampImage, ShopPreviewSpec.MyShopModeCampOffsetY) };
        for (var index = 0; index < categories.Groups.Count; index++)
        {
            var group = categories.Groups[index];
            var (x, image, offset) = modeAt[Math.Min(index, modeAt.Length - 1)];
            var button = ModeButton(group.Name, group.Category == _model.ViewGroup, image, offset);
            var kind = group.Category;
            button.PointerPressed += (_, _) => _model.ShowGroup(kind);
            Canvas.SetLeft(button, x);
            Canvas.SetTop(button, 0);
            _groups.Children.Add(button);
        }

        var current = categories.Group(_model.ViewGroup);
        for (var index = 0; index < current.Tabs.Count && index < ShopPreviewSpec.MyShopMainCount; index++)
        {
            var tab = current.Tabs[index];
            var at = ShopPreviewSpec.MyShopMainAt(index);
            var chosen = tab.Code == _model.ViewTab;
            var button = MainButton(tab.Name, index, chosen);
            var code = tab.Code;
            button.PointerPressed += (_, _) => _model.ShowTab(code);
            var first = tab.SubTabs.Count > 0 ? tab.SubTabs[0].Code : 0;
            PreviewDrag.Target(button, (format, text, _) => DropOnSub(format, text, code, first), null, SubFormats);
            Canvas.SetLeft(button, at.X);
            Canvas.SetTop(button, at.Y);
            _tabs.Children.Add(button);
        }

        if (_model.ViewTabInfo is { } info)
        {
            var slot = 0;
            var all = SubButton(Loc.T(Str.LogWindowAll), slot++, _model.ViewSub == 0);
            all.PointerPressed += (_, _) => _model.ShowSubTab(0);
            _subs.Children.Add(all);
            foreach (var sub in info.SubTabs)
            {
                var button = SubButton(sub.Name, slot++, sub.Code == _model.ViewSub);
                var code = sub.Code;
                var tab = info.Code;
                button.PointerPressed += (_, _) => _model.ShowSubTab(code);
                PreviewDrag.Target(button, (format, text, _) => DropOnSub(format, text, tab, code), null, SubFormats);
                _subs.Children.Add(button);
            }
        }
    }

    private Border MainButton(string text, int index, bool chosen)
    {
        var box = new Border { Width = 127, Height = 22, Cursor = new Cursor(StandardCursorType.Hand), Background = Brushes.Transparent };
        var boxButton = index == ShopPreviewSpec.MyShopMainImages.Length - 1;
        var image = _library() is { } library ? library.Image(ShopPreviewSpec.MyShopSheet, ShopPreviewSpec.MyShopMainImages[index] + (chosen && !boxButton ? 1 : 0)) : null;
        var grid = new Grid();
        if (image is not null)
        {
            var margin = boxButton ? new Thickness(ShopPreviewSpec.MyShopBoxOffsetX, ShopPreviewSpec.MyShopBoxOffsetY, 0, 0) : new Thickness(0, chosen ? ShopPreviewSpec.MyShopHoverOffsetY : 0, 0, 0);
            grid.Children.Add(new Image { Source = GmBitmaps.Of(image), Width = image.Width, Height = image.Height, Stretch = Stretch.None, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = margin });
        }
        else
        {
            box.Background = chosen ? Light : Paper;
            box.BorderBrush = Line;
            box.BorderThickness = new Thickness(1);
        }

        if (image is null)
        {
            grid.Children.Add(Label(text, chosen, Ink));
        }

        box.Child = grid;
        ToolTip.SetTip(box, text);
        return box;
    }

    private Border SubButton(string text, int slot, bool chosen)
    {
        var at = ShopPreviewSpec.MyShopSubAt(slot);
        var box = new Border { Width = ShopPreviewSpec.MyShopSubWidth, Height = ShopPreviewSpec.MyShopSubHeight, Cursor = new Cursor(StandardCursorType.Hand), Background = Brushes.Transparent };
        var image = _library() is { } library ? library.Image(ShopPreviewSpec.MyShopSheet, ShopPreviewSpec.MyShopSubImage) : null;
        var grid = new Grid();
        if (image is not null)
        {
            grid.Children.Add(new Image { Source = GmBitmaps.Of(image), Width = image.Width, Height = image.Height, Stretch = Stretch.None });
        }
        else
        {
            box.Background = Paper;
            box.BorderBrush = Line;
            box.BorderThickness = new Thickness(1);
        }

        if (chosen)
        {
            grid.Children.Add(new Border { BorderBrush = Chosen, BorderThickness = new Thickness(2), IsHitTestVisible = false });
        }

        grid.Children.Add(Label(text, chosen, image is null ? Ink : Light));
        box.Child = grid;
        Canvas.SetLeft(box, at.X);
        Canvas.SetTop(box, at.Y);
        ToolTip.SetTip(box, text);
        return box;
    }

    private static TextBlock Label(string text, bool bold, IBrush brush) => new()
    {
        Text = text,
        Foreground = brush,
        FontSize = 12,
        FontWeight = bold ? FontWeight.Bold : FontWeight.Normal,
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
        TextTrimming = TextTrimming.CharacterEllipsis,
        MaxWidth = 120,
        IsHitTestVisible = false,
    };

    private Border ModeButton(string text, bool chosen, int imageIndex, int offsetY)
    {
        var image = _library() is { } library && !chosen ? library.Image(ShopPreviewSpec.MyShopBackSheet, imageIndex) : null;
        var box = new Border { Width = image?.Width ?? 130, Height = image?.Height ?? 22, Cursor = new Cursor(StandardCursorType.Hand), Background = Brushes.Transparent };
        if (image is not null)
        {
            var grid = new Grid();
            grid.Children.Add(new Image { Source = GmBitmaps.Of(image), Width = image.Width, Height = image.Height, Stretch = Stretch.None, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, offsetY, 0, 0) });
            var label = Label(text, false, Light);
            label.Margin = new Thickness(ShopPreviewSpec.MyShopModeLabelLeft, ShopPreviewSpec.MyShopModeLabelTop, ShopPreviewSpec.MyShopModeLabelRight, 0);
            label.VerticalAlignment = VerticalAlignment.Top;
            label.Height = ShopPreviewSpec.MyShopModeLabelHeight;
            label.MaxWidth = Math.Max(0, image.Width - ShopPreviewSpec.MyShopModeLabelLeft - ShopPreviewSpec.MyShopModeLabelRight);
            grid.Children.Add(label);
            box.Child = grid;
        }
        else if (!_surface.HasArt)
        {
            box.Background = chosen ? Light : Veil;
            box.BorderBrush = chosen ? Chosen : Line;
            box.BorderThickness = new Thickness(chosen ? 2 : 1);
            box.Child = Label(text, chosen, Ink);
        }

        ToolTip.SetTip(box, text);
        return box;
    }

    private void BuildCards()
    {
        var rows = _model.ViewRows;
        if (rows.Count == 0)
        {
            Canvas.SetLeft(_empty, 30);
            Canvas.SetTop(_empty, ShopPreviewSpec.MyShopCardTop + 20);
            _cards.Children.Add(_empty);
            return;
        }

        var start = _page * ShopPreviewSpec.MyShopCardsPerPage;
        for (var slot = 0; slot < ShopPreviewSpec.MyShopCardsPerPage && start + slot < rows.Count; slot++)
        {
            var card = Card(rows[start + slot]);
            var at = ShopPreviewSpec.MyShopCardAt(slot);
            Canvas.SetLeft(card, at.X);
            Canvas.SetTop(card, at.Y);
            _cards.Children.Add(card);
            if (_surface.HasArt)
            {
                var goods = rows[start + slot].Goods;
                _surface.PlaceAt(ShopPreviewSpec.MyShopSheet, ShopPreviewSpec.MyShopCardImage, at.X, at.Y);
                _surface.PlaceAt(ShopPreviewSpec.MyShopSheet, ShopPreviewSpec.MyShopWonIconImage, at.X + ShopPreviewSpec.MyShopCardPriceUnitX, at.Y + ShopPreviewSpec.MyShopCardPeriodY);
                if (!goods.OnSale)
                {
                    _surface.PlaceAt(ShopPreviewSpec.MyShopSheet, ShopPreviewSpec.MyShopUnsalableFrameImage, at.X + ShopPreviewSpec.MyShopFrameInset, at.Y + ShopPreviewSpec.MyShopCardIconY + ShopPreviewSpec.MyShopFrameInset);
                }
                else if (goods.GoodsCode == _model.Selected?.Goods.GoodsCode)
                {
                    _surface.PlaceAt(ShopPreviewSpec.MyShopSheet, ShopPreviewSpec.MyShopSelectFrameImage, at.X + ShopPreviewSpec.MyShopFrameInset, at.Y + ShopPreviewSpec.MyShopCardIconY + ShopPreviewSpec.MyShopFrameInset);
                }
            }
        }
    }

    private void BuildPager()
    {
        var prev = PageButton("<", () => ShowPage(_page - 1));
        Canvas.SetLeft(prev, ShopPreviewSpec.MyShopPagePrevX);
        Canvas.SetTop(prev, ShopPreviewSpec.MyShopPagerTop);
        _pager.Children.Add(prev);
        var next = PageButton(">", () => ShowPage(_page + 1));
        Canvas.SetLeft(next, ShopPreviewSpec.MyShopPageNextX);
        Canvas.SetTop(next, ShopPreviewSpec.MyShopPagerTop);
        _pager.Children.Add(next);
        var first = Math.Clamp(_page - ShopPreviewSpec.MyShopPageButtons / 2, 0, Math.Max(0, PageCount - ShopPreviewSpec.MyShopPageButtons));
        for (var index = 0; index < ShopPreviewSpec.MyShopPageButtons && first + index < PageCount; index++)
        {
            var number = first + index;
            var button = PageButton((number + 1).ToString(CultureInfo.InvariantCulture), () => ShowPage(number), number == _page);
            var at = ShopPreviewSpec.MyShopPageButtonAt(index);
            Canvas.SetLeft(button, at.X);
            Canvas.SetTop(button, at.Y);
            _pager.Children.Add(button);
        }
    }

    private static Border PageButton(string text, Action pressed, bool chosen = false)
    {
        var button = new Border { Width = 40, Height = 23, Background = Brushes.Transparent, Cursor = new Cursor(StandardCursorType.Hand), Child = Label(text, chosen, Light) };
        button.PointerPressed += (_, _) => pressed();
        return button;
    }

    private static SolidColorBrush Argb(uint value) => new SolidColorBrush(Color.FromUInt32(value));

    private static TextBlock CardText(string text, int x, int y, int width, uint color, TextAlignment alignment = TextAlignment.Left, bool trim = true)
    {
        var block = new TextBlock { Text = text, Foreground = Argb(color), FontSize = 10, Width = width, Height = ShopPreviewSpec.MyShopCardTextHeight + 2, LineHeight = ShopPreviewSpec.MyShopCardTextHeight + 2, TextAlignment = alignment, TextTrimming = trim ? TextTrimming.CharacterEllipsis : TextTrimming.None, IsHitTestVisible = false };
        Canvas.SetLeft(block, x);
        Canvas.SetTop(block, y);
        return block;
    }

    private Border Card(MyShopRow row)
    {
        var option = row.Goods.Options.Count > 0 ? row.Goods.Options[0] : null;
        var art = _surface.HasArt;
        var chosen = row.Goods.GoodsCode == _model.Selected?.Goods.GoodsCode;
        var host = new Canvas();
        var picture = new GmPictureSlot(_library, 32, 1, _model.IconOf(row.Goods));
        Canvas.SetLeft(picture, (ShopPreviewSpec.MyShopCardIconSize - 32) / 2);
        Canvas.SetTop(picture, ShopPreviewSpec.MyShopCardIconY + (ShopPreviewSpec.MyShopCardIconSize - 32) / 2);
        host.Children.Add(picture);
        host.Children.Add(CardText(row.Goods.Name, ShopPreviewSpec.MyShopCardNameX, ShopPreviewSpec.MyShopCardNameY, ShopPreviewSpec.MyShopCardNameWidth, row.Goods.OnSale ? ShopPreviewSpec.MyShopCardNameColor : ShopPreviewSpec.MyShopCardPriceColor));
        if (option is { UseHours: > 0 })
        {
            var days = option.UseHours >= ShopPreviewSpec.MyShopHoursPerDay;
            host.Children.Add(CardText((days ? option.UseHours / ShopPreviewSpec.MyShopHoursPerDay : (int)option.UseHours).ToString(CultureInfo.InvariantCulture), ShopPreviewSpec.MyShopCardPeriodNumberX, ShopPreviewSpec.MyShopCardPeriodY, 20, ShopPreviewSpec.MyShopCardPeriodColor, TextAlignment.Right));
            host.Children.Add(CardText(days ? Loc.T(Str.MyShopWindowPreviewDay) : Loc.T(Str.MyShopWindowPreviewTime), ShopPreviewSpec.MyShopCardPeriodUnitX, ShopPreviewSpec.MyShopCardPeriodY, 20, ShopPreviewSpec.MyShopCardPeriodColor));
        }

        host.Children.Add(CardText(row.Goods.OnSale ? (option?.Price ?? 0).ToString("N0", CultureInfo.InvariantCulture) : Loc.T(Str.MyShopWindowPreviewOffSale), ShopPreviewSpec.MyShopCardPriceX, ShopPreviewSpec.MyShopCardPeriodY, ShopPreviewSpec.MyShopCardPriceWidth, ShopPreviewSpec.MyShopCardPriceColor, TextAlignment.Right, trim: false));
        var card = new Border
        {
            Width = ShopPreviewSpec.MyShopCardWidth,
            Height = ShopPreviewSpec.MyShopCardHeight,
            Background = art ? Brushes.Transparent : Paper,
            BorderBrush = chosen && !art ? Chosen : art ? Brushes.Transparent : Line,
            BorderThickness = new Thickness(chosen && !art ? 2 : 1),
            Child = host,
            Cursor = new Cursor(StandardCursorType.Hand),
            Tag = row.Goods.GoodsCode,
        };
        ToolTip.SetTip(card, $"{row.Goods.Name} ({row.Goods.GoodsCode})");
        var code = row.Goods.GoodsCode;
        card.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(card).Properties.IsLeftButtonPressed)
            {
                _model.Choose(row);
            }
        };
        PreviewDrag.Source(card, () => code.ToString(CultureInfo.InvariantCulture));
        PreviewDrag.Target(
            card,
            (format, text, swap) =>
            {
                if (format == PreviewDrag.StockFormat)
                {
                    DropStock(text);
                }
                else if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var source))
                {
                    _model.DropGoods(source, code, swap);
                }
            },
            over => card.BorderBrush = over ? Chosen : chosen && !art ? Chosen : art ? Brushes.Transparent : Line,
            SubFormats);
        return card;
    }

    public void DropStock(string payload, int? tab = null, int? sub = null)
    {
        ArgumentNullException.ThrowIfNull(payload);
        _model.DropStocks(PreviewDrag.Split(payload), tab, sub);
    }

    public void DropOnSub(string format, string text, int tab, int sub)
    {
        if (format == PreviewDrag.StockFormat)
        {
            DropStock(text, tab, sub);
        }
        else if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var source))
        {
            _model.DropOnSubTab(source, tab, sub);
        }
    }
}
