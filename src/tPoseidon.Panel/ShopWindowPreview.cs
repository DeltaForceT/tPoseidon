using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace tPoseidon.Panel;

public static class ShopPreviewOrder
{
    public static IReadOnlyList<ShopPreviewRow> ByPrice(IReadOnlyList<ShopPreviewRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        return rows.Any(row => row.Price is null) ? rows : rows.OrderBy(row => row.Price).ToList();
    }
}

public sealed class ShopWindowPreview : Border
{
    public static string[] TabCaptions => [Loc.T(Str.ShopWindowPreviewUse), Loc.T(Str.ShopWindowPreviewEquip), Loc.T(Str.ShopWindowPreviewDrill), Loc.T(Str.ShopWindowPreviewPet), Loc.T(Str.ShopWindowPreviewCard), Loc.T(Str.ShopWindowPreviewOthers)];
    public static string[] HeaderCaptions => [Loc.T(Str.ShopWindowPreviewView), Loc.T(Str.GmBlocksPageName), Loc.T(Str.ShopWindowPreviewPrice), Loc.T(Str.ShopWindowPreviewOwn), Loc.T(Str.MyShopPageNumber)];
    public static string[] StatCaptions => [Loc.T(Str.ShopWindowPreviewRemainingWt), Loc.T(Str.ShopWindowPreviewWeight), Loc.T(Str.ShopWindowPreviewCurGalder), Loc.T(Str.ShopWindowPreviewGalder)];

    private static readonly IBrush Paper = new SolidColorBrush(Color.Parse("#F1EDE4"));
    private static readonly IBrush Ink = new SolidColorBrush(Color.Parse("#575757"));
    private static readonly IBrush Dim = new SolidColorBrush(Color.Parse("#9A9A9A"));
    private static readonly IBrush DropMark = new SolidColorBrush(Color.Parse("#3C7DDB"));
    private static readonly IBrush Zebra = new SolidColorBrush(Color.Parse("#E8E3D8"));

    private readonly ShopsModel _model;
    private readonly ClientPieceSurface _surface;
    private readonly StackPanel _rows = new();
    private readonly ScrollViewer _scroll;
    private readonly TextBlock _empty = new() { Text = Loc.T(Str.ShopWindowPreviewPickASellerToSee), Foreground = Dim, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(12), HorizontalAlignment = HorizontalAlignment.Center };
    private readonly TextBlock _noClient = new() { Text = Loc.T(Str.MyShopWindowPreviewSetTheClientFolderTo), Foreground = Dim, TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Center };
    private readonly Canvas _canvas = new();

    public ShopWindowPreview(ShopsModel model)
    {
        _model = model ?? throw new ArgumentNullException(nameof(model));
        var layout = _model.Layout;
        Width = layout.Width;
        Height = layout.Height;
        ClipToBounds = true;
        _surface = new ClientPieceSurface(() => _model.ArtLibrary) { Width = layout.Width, Height = layout.Height };
        _scroll = new ScrollViewer { Content = _rows, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        PreviewDrag.Target(_scroll, (text, _) => DropAtEnd(text));
        _canvas.Width = layout.Width;
        _canvas.Height = layout.Height;
        Child = _canvas;
        _model.Changed += Refresh;
        Build();
        Refresh();
    }

    public StackPanel Rows => _rows;

    public int RowCount => _model.Preview.Count;

    public ClientPieceSurface Surface => _surface;

    public Canvas Window => _canvas;

    public PieceRect ListArea => ShopPreviewSpec.NpcList((int)Width, (int)Height);

    public IReadOnlyList<Control> Captions => _canvas.Children.OfType<TextBlock>().Cast<Control>().ToList();

    public void Refresh()
    {
        Build();
        _rows.Children.Clear();
        var rows = ShopPreviewOrder.ByPrice(_model.Preview);
        if (rows.Count == 0)
        {
            _rows.Children.Add(_empty);
            return;
        }

        for (var index = 0; index < rows.Count; index++)
        {
            _rows.Children.Add(RowFor(rows[index], index));
        }
    }

    private void Build()
    {
        var width = (int)Width;
        var height = (int)Height;
        _canvas.Children.Clear();
        _surface.Clear();
        _canvas.Children.Add(_surface);
        var common = ShopPreviewSpec.CommonSheet;
        var client = ShopPreviewSpec.NpcClient(width, height);
        _surface.Slice9(common, ShopPreviewSpec.ActiveFrame, new PieceRect(0, 0, width, height));
        _surface.Slice9(common, ShopPreviewSpec.FormBody, client);
        _surface.Slice3(common, ShopPreviewSpec.TabStripPieces, ShopPreviewSpec.NpcTabStrip(width, height));
        var tabWidth = client.Width / ShopPreviewSpec.NpcTabCount;
        for (var tab = 0; tab < ShopPreviewSpec.NpcTabCount; tab++)
        {
            var cell = new PieceRect(client.X + tabWidth * tab, client.Y, tabWidth, ShopPreviewSpec.NpcTabHeight);
            if (tab == 0)
            {
                _surface.PlaceAt(common, ShopPreviewSpec.TabMarkerImage, cell.X + ShopPreviewSpec.TabMarkerOffsetX, cell.Y);
            }

            Caption(TabCaptions[tab], cell, tab == 0 ? Ink : Dim, HorizontalAlignment.Center);
        }

        var list = ListArea;
        var left = list.X;
        for (var column = 0; column < ShopPreviewSpec.NpcColumnWidths.Length; column++)
        {
            var cell = new PieceRect(left, list.Y, ShopPreviewSpec.NpcColumnWidths[column], ShopPreviewSpec.NpcHeaderHeight);
            _surface.Slice3(common, ShopPreviewSpec.HeaderPieces, cell);
            Caption(HeaderCaptions[column], cell, Ink, HorizontalAlignment.Center);
            left += cell.Width;
        }

        var soft = ShopPreviewSpec.NpcSoft(width, height);
        _surface.Slice9(common, ShopPreviewSpec.SoftPieces, soft);
        for (var stat = 0; stat < ShopPreviewSpec.NpcStatCaptionAt.Length; stat++)
        {
            var caption = ShopPreviewSpec.NpcStatCaptionAt[stat];
            var number = ShopPreviewSpec.NpcStatNumberAt[stat];
            Caption(StatCaptions[stat], new PieceRect(soft.X + caption.X, soft.Y + caption.Y, number.X - caption.X, ShopPreviewSpec.NpcStatNumberHeight), Ink, HorizontalAlignment.Left, 10);
            _surface.Slice3(common, ShopPreviewSpec.StatPieces, new PieceRect(soft.X + number.X, soft.Y + number.Y, Math.Min(ShopPreviewSpec.NpcStatNumberWidth, soft.Width - number.X), ShopPreviewSpec.NpcStatNumberHeight));
        }

        Caption(Loc.T(Str.ShopWindowPreviewBuy), new PieceRect(0, 0, width, ShopPreviewSpec.FrameTop), Brushes.White, HorizontalAlignment.Center);
        var body = new PieceRect(list.X, list.Y + ShopPreviewSpec.NpcHeaderHeight, list.Width, list.Height - ShopPreviewSpec.NpcHeaderHeight);
        _surface.Slice9(common, ShopPreviewSpec.ListViewPieces, body);
        if (_surface.HasArt)
        {
            var barX = body.X + body.Width - ShopPreviewSpec.NpcScrollBarWidth;
            _surface.PlaceAt(common, ShopPreviewSpec.ScrollUpImage, barX, body.Y);
            _surface.PlaceAt(common, ShopPreviewSpec.ScrollDownImage, barX, body.Y + body.Height - 10);
        }

        Canvas.SetLeft(_scroll, body.X);
        Canvas.SetTop(_scroll, body.Y);
        _scroll.Width = body.Width - ShopPreviewSpec.NpcScrollBarWidth;
        _scroll.Height = body.Height;
        _canvas.Children.Add(_scroll);
        if (!_surface.HasArt)
        {
            Canvas.SetLeft(_noClient, body.X);
            Canvas.SetTop(_noClient, body.Y + body.Height / 2 - 20);
            _noClient.Width = body.Width;
            _canvas.Children.Add(_noClient);
        }
    }

    private void Caption(string text, PieceRect cell, IBrush brush, HorizontalAlignment alignment, double size = Tokens.FontSizeCaption)
    {
        var block = new TextBlock { Text = text, Foreground = brush, FontSize = size, Width = cell.Width, Height = cell.Height, TextAlignment = alignment == HorizontalAlignment.Center ? TextAlignment.Center : TextAlignment.Left, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false, LineHeight = cell.Height };
        Canvas.SetLeft(block, cell.X);
        Canvas.SetTop(block, cell.Y);
        _canvas.Children.Add(block);
    }

    private static Grid Columns() => new()
    {
        ColumnDefinitions = new ColumnDefinitions(string.Join(",", ShopPreviewSpec.NpcColumnWidths)),
        HorizontalAlignment = HorizontalAlignment.Left,
    };

    private Border RowFor(ShopPreviewRow row, int index)
    {
        var grid = Columns();
        grid.Height = ShopPreviewSpec.NpcRowHeight;
        var picture = new GmPictureSlot(() => _model.ArtLibrary, 32, 1, row.Art) { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var ink = row.Sold ? Ink : Dim;
        var name = new TextBlock { Text = row.Name, Foreground = ink, FontSize = Tokens.FontSizeCaption, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        var price = new TextBlock
        {
            Text = row.Sold ? row.Price is { } value ? value.ToString("N0", CultureInfo.InvariantCulture) : string.Empty : Loc.T(Str.ShopWindowPreviewNotSold),
            Foreground = ink,
            FontSize = Tokens.FontSizeCaption,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 6, 0),
        };
        Grid.SetColumn(name, 1);
        Grid.SetColumn(price, 2);
        grid.Children.Add(picture);
        grid.Children.Add(name);
        grid.Children.Add(price);
        var border = new Border { Background = _surface.HasArt ? Brushes.Transparent : index % 2 == 0 ? Paper : Zebra, BorderBrush = Brushes.Transparent, BorderThickness = new Thickness(0, 2, 0, 0), Child = grid, Cursor = new Cursor(StandardCursorType.Hand), Tag = row.ItemId };
        ToolTip.SetTip(border, $"{row.Name} ({row.ItemId})");
        PreviewDrag.Source(border, () => row.ItemId.ToString(CultureInfo.InvariantCulture));
        PreviewDrag.Target(
            border,
            (text, swap) =>
            {
                if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var source))
                {
                    _model.DropGoods(source, row.ItemId, swap);
                }
            },
            over => border.BorderBrush = over ? DropMark : Brushes.Transparent);
        return border;
    }

    private void DropAtEnd(string text)
    {
        if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var source) && _model.Preview.Count > 0)
        {
            _model.MoveGoods(source, _model.Preview.Count - 1);
        }
    }
}
