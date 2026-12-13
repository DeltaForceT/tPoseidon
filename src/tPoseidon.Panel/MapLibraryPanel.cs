using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using tPoseidon.Core.MapArt;
using tPoseidon.Core.MapEdit;

namespace tPoseidon.Panel;

public sealed record LibraryRow(IReadOnlyList<LibraryEntry> Entries);

public sealed class MapLibraryPanel : Border
{
    public const int Columns = 3;
    public const double RowHeight = 132;
    public const double PictureBox = 84;
    public const int TileColumns = 6;
    public const double TileRowHeight = 44;
    public const string TileClass = "tile";
    public const string ArmedClass = "armed";

    private readonly MapEditorModel _model;
    private readonly Dictionary<LibraryKind, ToggleButton> _tabs = [];
    private readonly TextBox _filter = GmKit.Box(Loc.T(MapStr.LibraryFilterPlaceholder));
    private readonly ListBox _list;
    private readonly TextBlock _empty = new() { Foreground = Tokens.TextMuted, FontSize = Tokens.FontSizeCaption, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(6) };
    private readonly TextBlock _heading = new() { FontWeight = FontWeight.SemiBold };
    private readonly StackPanel _tileBar = new() { Spacing = 4, Margin = new Thickness(0, 0, 0, 4), IsVisible = false };
    private readonly ComboBox _tileLayer = new() { MinHeight = 0, FontSize = Tokens.FontSizeCaption, HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly ComboBox _tileSet = new() { MinHeight = 0, FontSize = Tokens.FontSizeCaption, HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly ToggleButton _flipX = new() { Content = Loc.T(MapStr.TileFlipXShort), MinHeight = 0, Padding = new Thickness(8, 2), FontSize = Tokens.FontSizeCaption };
    private readonly ToggleButton _flipY = new() { Content = Loc.T(MapStr.TileFlipYShort), MinHeight = 0, Padding = new Thickness(8, 2), FontSize = Tokens.FontSizeCaption };
    private readonly Image _brush = new() { Width = 64, Height = 64, Stretch = Stretch.Uniform };
    private readonly TextBlock _brushText = new() { FontSize = Tokens.FontSizeCaption, Foreground = Tokens.TextMuted, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _hint = new() { FontSize = Tokens.FontSizeCaption, Foreground = Tokens.TextMuted, TextWrapping = TextWrapping.Wrap };
    private bool _syncingTiles;
    private Control? _libraryHint;
    private Point? _pressed;
    private LibraryEntry? _pressedEntry;
    private string? _armedKey;

    public MapLibraryPanel(MapEditorModel model)
    {
        _model = model ?? throw new ArgumentNullException(nameof(model));
        Background = Tokens.Surface1;
        BorderBrush = Tokens.BorderSubtle;
        BorderThickness = new Thickness(1);
        CornerRadius = new CornerRadius(6);
        Padding = new Thickness(8);
        _heading.Text = Loc.T(MapStr.LibraryHeading);
        _list = new ListBox
        {
            Background = Tokens.Surface0,
            Padding = new Thickness(0),
            SelectionMode = SelectionMode.Single,
            ItemTemplate = new FuncDataTemplate<LibraryRow>((row, _) => row is null ? new Border() : row.Entries.Count > 0 && row.Entries[0].Kind == LibraryKind.Tiles ? BuildTileRow(row) : BuildRow(row), false),
        };
        ScrollViewer.SetHorizontalScrollBarVisibility(_list, ScrollBarVisibility.Disabled);
        foreach (var state in new[] { ":pointerover", ":selected", ":pressed" })
        {
            var flat = new Style(x => x.OfType<ListBoxItem>().Class(state).Template().OfType<ContentPresenter>().Name("PART_ContentPresenter"));
            flat.Setters.Add(new Setter(ContentPresenter.BackgroundProperty, Brushes.Transparent));
            _list.Styles.Add(flat);
        }

        var over = new Style(x => x.OfType<Border>().Class(TileClass).Class(":pointerover"));
        over.Setters.Add(new Setter(BackgroundProperty, Tokens.Surface3));
        over.Setters.Add(new Setter(BorderBrushProperty, Tokens.Accent));
        _list.Styles.Add(over);
        var armed = new Style(x => x.OfType<Border>().Class(TileClass).Class(ArmedClass));
        armed.Setters.Add(new Setter(BackgroundProperty, Tokens.AccentSoft));
        armed.Setters.Add(new Setter(BorderBrushProperty, Tokens.Accent));
        _list.Styles.Add(armed);

        var tabs = new UniformGrid { Columns = 5, Margin = new Thickness(0, 6, 0, 6) };
        foreach (var (kind, key) in new[] { (LibraryKind.Npcs, MapStr.TabNpcs), (LibraryKind.Spawns, MapStr.TabSpawns), (LibraryKind.Objects, MapStr.TabObjects), (LibraryKind.Points, MapStr.TabPoints), (LibraryKind.Tiles, MapStr.TabTiles) })
        {
            var button = new ToggleButton { Content = Loc.T(key), HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center, Height = 24, MinHeight = 0, Padding = new Thickness(2, 0), Margin = new Thickness(1, 0), FontSize = Tokens.FontSizeCaption };
            button.Classes.Add("chip");
            var tab = kind;
            button.Click += (_, _) => _model.SetTab(tab);
            _tabs[kind] = button;
            tabs.Children.Add(button);
        }

        _filter.TextChanged += (_, _) =>
        {
            if (_model.LibraryFilter != (_filter.Text ?? string.Empty)) _model.SetLibraryFilter(_filter.Text ?? string.Empty);
        };
        var hint = GmKit.Hint(Loc.T(MapStr.LibraryHint));
        _hint.Text = Loc.T(MapStr.TileHint);
        BuildTileBar();
        var grid = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,Auto,Auto,*,Auto") };
        grid.Children.Add(_heading);
        Grid.SetRow(tabs, 1);
        grid.Children.Add(tabs);
        Grid.SetRow(_filter, 2);
        grid.Children.Add(_filter);
        Grid.SetRow(_tileBar, 3);
        grid.Children.Add(_tileBar);
        var body = new Grid();
        body.Children.Add(_list);
        body.Children.Add(_empty);
        _empty.VerticalAlignment = VerticalAlignment.Top;
        Grid.SetRow(body, 4);
        body.Margin = new Thickness(0, 6, 0, 6);
        grid.Children.Add(body);
        Grid.SetRow(hint, 5);
        grid.Children.Add(hint);
        _libraryHint = hint;
        Child = grid;
        _model.LibraryChanged += Refresh;
        _model.Changed += ShowArmed;
        _model.EditChanged += RefreshTileBar;
        _model.MapOpened += RefreshTileBar;
        Refresh();
    }

    public ListBox List => _list;

    public TextBox Filter => _filter;

    public IReadOnlyDictionary<LibraryKind, ToggleButton> Tabs => _tabs;

    public IReadOnlyList<LibraryRow> Rows => (IReadOnlyList<LibraryRow>)(_list.ItemsSource ?? Array.Empty<LibraryRow>());

    public static IReadOnlyList<LibraryRow> ToRows(IReadOnlyList<LibraryEntry> entries) => ToRows(entries, Columns);

    public static IReadOnlyList<LibraryRow> ToRows(IReadOnlyList<LibraryEntry> entries, int columns)
    {
        var rows = new List<LibraryRow>();
        for (var i = 0; i < entries.Count; i += columns)
        {
            rows.Add(new LibraryRow(entries.Skip(i).Take(columns).ToList()));
        }

        return rows;
    }

    public StackPanel TileBar => _tileBar;

    public ComboBox TileLayerBox => _tileLayer;

    public ComboBox TileSetBox => _tileSet;

    public ToggleButton FlipXButton => _flipX;

    public ToggleButton FlipYButton => _flipY;

    private void BuildTileBar()
    {
        ToolTip.SetTip(_flipX, Loc.T(MapStr.TileFlipX));
        ToolTip.SetTip(_flipY, Loc.T(MapStr.TileFlipY));
        RenderOptions.SetBitmapInterpolationMode(_brush, Avalonia.Media.Imaging.BitmapInterpolationMode.None);
        _tileLayer.SelectionChanged += (_, _) =>
        {
            if (_syncingTiles || _tileLayer.SelectedItem is not TileLayerChoice choice) return;
            _model.SetTileLayer(choice.Index);
        };
        _tileSet.SelectionChanged += (_, _) =>
        {
            if (_syncingTiles || _tileSet.SelectedItem is not TileSetChoice choice) return;
            _model.SetTileSetFilter(choice.Set);
        };
        _flipX.Click += (_, _) => _model.SetTileFlip(_flipX.IsChecked == true, _flipY.IsChecked == true);
        _flipY.Click += (_, _) => _model.SetTileFlip(_flipX.IsChecked == true, _flipY.IsChecked == true);
        var flips = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        flips.Children.Add(_flipX);
        flips.Children.Add(_flipY);
        var brush = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        brush.Children.Add(new Border { Background = Tokens.Surface2, CornerRadius = new CornerRadius(3), Padding = new Thickness(2), Child = _brush });
        var info = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        info.Children.Add(new TextBlock { Text = Loc.T(MapStr.TileBrushLabel), FontSize = Tokens.FontSizeCaption, FontWeight = FontWeight.SemiBold });
        info.Children.Add(_brushText);
        info.Children.Add(flips);
        brush.Children.Add(info);
        _tileBar.Children.Add(new TextBlock { Text = Loc.T(MapStr.TileLayerLabel), FontSize = Tokens.FontSizeCaption, Foreground = Tokens.TextMuted });
        _tileBar.Children.Add(_tileLayer);
        _tileBar.Children.Add(new TextBlock { Text = Loc.T(MapStr.TileSetLabel), FontSize = Tokens.FontSizeCaption, Foreground = Tokens.TextMuted });
        _tileBar.Children.Add(_tileSet);
        _tileBar.Children.Add(brush);
        _tileBar.Children.Add(_hint);
    }

    private sealed record TileLayerChoice(int Index, string Text)
    {
        public override string ToString() => Text;
    }

    private sealed record TileSetChoice(int Set, string Text)
    {
        public override string ToString() => Text;
    }

    private void RefreshTileBar()
    {
        if (_model.Tab != LibraryKind.Tiles) return;
        _syncingTiles = true;
        try
        {
            var layers = _model.TileLayers.Select(layer => new TileLayerChoice(layer.Index, layer.Index.ToString(System.Globalization.CultureInfo.InvariantCulture) + ": " + layer.Name)).ToList();
            if (_tileLayer.ItemCount != layers.Count || !_tileLayer.Items.OfType<TileLayerChoice>().SequenceEqual(layers)) _tileLayer.ItemsSource = layers;
            _tileLayer.SelectedItem = layers.FirstOrDefault(choice => choice.Index == _model.TileLayerIndex);
            var sets = new List<TileSetChoice> { new(-1, Loc.T(MapStr.TileSetAll)) };
            sets.AddRange(Enumerable.Range(0, _model.TileSetCount).Select(set => new TileSetChoice(set, Loc.T(MapStr.TileSetLabel) + " " + set.ToString(System.Globalization.CultureInfo.InvariantCulture))));
            if (_tileSet.ItemCount != sets.Count || !_tileSet.Items.OfType<TileSetChoice>().SequenceEqual(sets)) _tileSet.ItemsSource = sets;
            _tileSet.SelectedItem = sets.FirstOrDefault(choice => choice.Set == _model.TileSetFilter);
            _flipX.IsChecked = _model.TileFlipX;
            _flipY.IsChecked = _model.TileFlipY;
            var (set0, index0, _, _) = TileGrid.Split(_model.TileBrush);
            _brushText.Text = Loc.F(MapStr.StatusTileBrush, set0, index0);
            _brush.Source = _model.TilePicture(_model.TileBrush) is { } picture ? GmBitmaps.Of(picture) : null;
        }
        finally
        {
            _syncingTiles = false;
        }
    }

    private Grid BuildTileRow(LibraryRow row)
    {
        var grid = new Grid { Height = TileRowHeight };
        for (var i = 0; i < TileColumns; i++) grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        var (brushSet, brushIndex, _, _) = TileGrid.Split(_model.TileBrush);
        for (var i = 0; i < row.Entries.Count; i++)
        {
            var entry = row.Entries[i];
            var picture = new Image { Width = TileSet.TileSide, Height = TileSet.TileSide, Stretch = Stretch.None };
            RenderOptions.SetBitmapInterpolationMode(picture, Avalonia.Media.Imaging.BitmapInterpolationMode.None);
            if (_model.TilePicture((uint)entry.Id) is { } thumbnail) picture.Source = GmBitmaps.Of(thumbnail);
            var chosen = TileGrid.Split((uint)entry.Id) is var (set, index, _, _) && set == brushSet && index == brushIndex;
            var tile = new Border
            {
                Child = picture,
                Margin = new Thickness(1),
                Background = Tokens.Surface2,
                BorderThickness = new Thickness(2),
                BorderBrush = chosen ? Tokens.TextPrimary : Brushes.Transparent,
                CornerRadius = new CornerRadius(2),
                Cursor = new Cursor(StandardCursorType.Hand),
            };
            tile.PointerEntered += (_, _) => tile.BorderBrush = Tokens.Accent;
            tile.PointerExited += (_, _) => tile.BorderBrush = chosen ? Tokens.TextPrimary : Brushes.Transparent;
            ToolTip.SetTip(tile, Loc.F(MapStr.TileTooltip, entry.PointOrRegionType, entry.Id & 0xFFFF));
            var picked = entry;
            tile.PointerReleased += (_, _) =>
            {
                _model.SelectTile(picked);
                Refresh();
            };
            Grid.SetColumn(tile, i);
            grid.Children.Add(tile);
        }

        return grid;
    }

    private void Refresh()
    {
        foreach (var (kind, button) in _tabs)
        {
            button.IsChecked = kind == _model.Tab;
        }

        var entries = _model.LibraryEntries;
        var tiles = _model.Tab == LibraryKind.Tiles;
        _tileBar.IsVisible = tiles;
        if (_libraryHint is not null) _libraryHint.IsVisible = !tiles;
        _list.ItemsSource = ToRows(entries, tiles ? TileColumns : Columns);
        if (tiles) RefreshTileBar();
        _empty.IsVisible = entries.Count == 0;
        _empty.Text = Loc.T(MapStr.LibraryNoMatch);
        if ((_filter.Text ?? string.Empty) != _model.LibraryFilter) _filter.Text = _model.LibraryFilter;
    }

    private Grid BuildRow(LibraryRow row)
    {
        var grid = new Grid { Height = RowHeight };
        for (var i = 0; i < Columns; i++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        }

        for (var i = 0; i < row.Entries.Count; i++)
        {
            var tile = BuildTile(row.Entries[i]);
            Grid.SetColumn(tile, i);
            grid.Children.Add(tile);
        }

        return grid;
    }

    private Border BuildTile(LibraryEntry entry)
    {
        var picture = new Image { Stretch = Stretch.None, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        RenderOptions.SetBitmapInterpolationMode(picture, Avalonia.Media.Imaging.BitmapInterpolationMode.None);
        var frame = new Border { Height = PictureBox + 4, Background = Tokens.Surface2, CornerRadius = new CornerRadius(3), ClipToBounds = true, Child = picture };
        var name = new TextBlock { Text = entry.Name, FontSize = Tokens.FontSizeCaption, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = Tokens.TextPrimary };
        var detail = new TextBlock { Text = Loc.F(MapStr.LibraryId, entry.Id), FontSize = Tokens.FontSizeCaption, Foreground = Tokens.TextMuted, TextTrimming = TextTrimming.CharacterEllipsis };
        if (entry.Marker != LibraryMarker.None)
        {
            frame.Child = Marker(entry);
            detail.Text = Loc.F(MapStr.LibraryId, entry.PointOrRegionType);
        }
        else
        {
            LoadThumbnail(entry, picture, detail);
        }

        var stack = new StackPanel { Margin = new Thickness(3), Spacing = 1 };
        stack.Children.Add(frame);
        stack.Children.Add(name);
        stack.Children.Add(detail);
        var tile = new Border { Child = stack, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(3), Cursor = new Cursor(StandardCursorType.Hand), Margin = new Thickness(1), Tag = entry.Key };
        tile.Classes.Add(TileClass);
        tile.Classes.Set(ArmedClass, _armedKey is not null && _armedKey == entry.Key);
        var help = entry.Marker switch
        {
            LibraryMarker.Point => MapScene.PointHelp(entry.PointOrRegionType),
            LibraryMarker.Region => MapScene.RegionHelp(entry.PointOrRegionType),
            _ => null,
        };
        ToolTip.SetTip(tile, help is null ? entry.Name : entry.Name + "\n" + help);
        tile.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(tile).Properties.IsLeftButtonPressed) return;
            _pressed = e.GetPosition(tile);
            _pressedEntry = entry;
        };
        tile.PointerMoved += async (_, e) =>
        {
            if (_pressed is not { } start || _pressedEntry is null || !e.GetCurrentPoint(tile).Properties.IsLeftButtonPressed) return;
            var position = e.GetPosition(tile);
            if (Math.Abs(position.X - start.X) + Math.Abs(position.Y - start.Y) < 8) return;
            var dragged = _pressedEntry;
            _pressed = null;
            _pressedEntry = null;
            _model.BeginPlacement(dragged);
            var data = new DataObject();
            data.Set(DataFormats.Text, dragged.Key);
            var result = await DragDrop.DoDragDrop(e, data, DragDropEffects.Copy).ConfigureAwait(true);
            if (result == DragDropEffects.None) _model.ClearPlacement();
        };
        tile.PointerReleased += (_, _) =>
        {
            if (_pressedEntry is { } armed) _model.BeginPlacement(armed);
            _pressed = null;
            _pressedEntry = null;
        };
        return tile;
    }

    private void ShowArmed()
    {
        var key = _model.Ghost?.Entry.Key;
        if (key == _armedKey) return;
        _armedKey = key;
        foreach (var tile in _list.GetVisualDescendants().OfType<Border>().Where(border => border.Classes.Contains(TileClass)))
        {
            tile.Classes.Set(ArmedClass, key is not null && tile.Tag as string == key);
        }
    }

    private static Control Marker(LibraryEntry entry)
    {
        var colour = entry.Marker == LibraryMarker.Region ? Color.FromRgb(60, 200, 255) : Color.FromRgb(90, 220, 110);
        Control shape = entry.Marker == LibraryMarker.Region
            ? new Border { Width = 56, Height = 40, Background = new SolidColorBrush(colour, 0.25), BorderBrush = new SolidColorBrush(colour), BorderThickness = new Thickness(2) }
            : new Border { Width = 18, Height = 18, CornerRadius = new CornerRadius(9), Background = new SolidColorBrush(colour), BorderBrush = Brushes.Black, BorderThickness = new Thickness(1) };
        shape.HorizontalAlignment = HorizontalAlignment.Center;
        shape.VerticalAlignment = VerticalAlignment.Center;
        return shape;
    }

    private void LoadThumbnail(LibraryEntry entry, Image picture, TextBlock detail)
    {
        _ = Task.Run(() => _model.Thumbnail(entry)).ContinueWith(task =>
        {
            if (task.IsFaulted || task.Result is not { } frame) return;
            Dispatcher.UIThread.Post(() =>
            {
                picture.Source = GmBitmaps.Of(frame.Picture);
                picture.Stretch = frame.Picture.Width > PictureBox || frame.Picture.Height > PictureBox ? Stretch.Uniform : Stretch.None;
                picture.MaxWidth = PictureBox;
                picture.MaxHeight = PictureBox;
                detail.Text = Loc.F(MapStr.LibraryId, entry.Id) + "  " + Loc.F(MapStr.LibrarySize, frame.Picture.Width, frame.Picture.Height);
            });
        }, TaskScheduler.Default);
    }
}
