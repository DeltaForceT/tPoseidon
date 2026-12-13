using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using tPoseidon.Core.ClientArt;
using tPoseidon.Core.ClientArt.Outfits;
using tPoseidon.Core.ClientArt.Studio;

namespace tPoseidon.Panel;

public sealed class FashionDrawWindow : GameWindow
{
    private const int MostPieceColors = 30;
    private const int ThumbnailSide = 60;

    private static readonly (DrawingTool Tool, Str Name, Key Key)[] ToolList =
    [
        (DrawingTool.Pen, Str.DrawPen, Key.B),
        (DrawingTool.Eraser, Str.DrawEraser, Key.E),
        (DrawingTool.Line, Str.DrawLine, Key.L),
        (DrawingTool.Fill, Str.DrawFill, Key.G),
        (DrawingTool.Lighter, Str.DrawLighter, Key.W),
        (DrawingTool.Darker, Str.DrawDarker, Key.S),
        (DrawingTool.Pick, Str.DrawPick, Key.I),
        (DrawingTool.Select, Str.DrawSelect, Key.M),
    ];

    private readonly FashionDrawing _drawing;
    private readonly Dictionary<DrawingTool, ToggleButton> _tools = [];
    private readonly Dictionary<int, (Button Button, Image Image)> _views = [];
    private readonly List<(ColorSet Set, Rgb Color, Border Box)> _tones = [];
    private readonly ComboBox _size = GmKit.Choice(Enumerable.Range(1, DrawingBoard.MaxSize).Select(size => size.ToString(CultureInfo.InvariantCulture)), 52);
    private readonly CheckBox _mirror = new() { Content = Loc.T(Str.DrawMirror), Margin = new Thickness(0, 0, 12, 6) };
    private readonly CheckBox _character = new() { Content = Loc.T(Str.DrawShowCharacter), IsChecked = true, Margin = new Thickness(0, 0, 12, 0) };
    private readonly CheckBox _original = new() { Content = Loc.T(Str.DrawShowOriginal), Margin = new Thickness(0, 0, 12, 0) };
    private readonly CheckBox _grid = new() { Content = Loc.T(Str.DrawShowGrid), IsChecked = true, Margin = new Thickness(0, 0, 12, 0) };
    private readonly Button _undo = GmKit.Plain(Loc.T(Str.DrawUndo));
    private readonly Button _redo = GmKit.Plain(Loc.T(Str.DrawRedo));
    private readonly Button _copy = GmKit.Plain(Loc.T(Str.DrawCopy));
    private readonly Button _paste = GmKit.Plain(Loc.T(Str.DrawPaste));
    private readonly Button _flip = GmKit.Plain(Loc.T(Str.DrawFlip));
    private readonly Button _outline = GmKit.Plain(Loc.T(Str.DrawOutline));
    private readonly Button _clear = GmKit.Plain(Loc.T(Str.DrawClear));
    private readonly Button _empty = GmKit.Plain(Loc.T(Str.DrawStartEmpty));
    private readonly Button _parts = GmKit.Plain(Loc.T(Str.DrawParts));
    private readonly Button _out = GmKit.Plain("−");
    private readonly Button _in = GmKit.Plain("+");
    private readonly TextBlock _zoom = new() { Width = 36, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center, FontSize = Tokens.FontSizeCaption };
    private readonly Button _done = GmKit.Plain(Loc.T(Str.DrawDone), primary: true);
    private readonly Button _discard = GmKit.Plain(Loc.T(Str.DrawDiscard));
    private readonly Border _now = new() { Width = 34, Height = 34, CornerRadius = new CornerRadius(6), BorderBrush = Tokens.BorderSubtle, BorderThickness = new Thickness(1) };
    private readonly TextBox _hex = GmKit.Box("#RRGGBB", 90);
    private readonly WrapPanel _pieceColors = new() { Orientation = Orientation.Horizontal };
    private readonly WrapPanel _sets = new() { Orientation = Orientation.Horizontal };
    private readonly TextBlock _learning = GmKit.Hint(Loc.T(Str.DrawLearning));
    private readonly TextBlock _note = new() { FontSize = Tokens.FontSizeCaption, Foreground = Tokens.TextSecondary, TextWrapping = TextWrapping.Wrap };
    private readonly ScrollViewer _desk = new() { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    private ColorSets? _shownSets;
    private int _shownView = -1;
    private bool _filling;

    public FashionDrawWindow(FashionDrawing drawing)
    {
        _drawing = drawing ?? throw new ArgumentNullException(nameof(drawing));
        Title = Loc.F(Str.DrawTitle, drawing.Name);
        Width = 1200;
        Height = 780;
        MinWidth = 900;
        MinHeight = 560;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        FontFamily = Tokens.UiFont;
        FontSize = Tokens.FontSizeBody;
        Foreground = Tokens.TextPrimary;
        Background = Tokens.Surface0;
        UseLayoutRounding = true;
        Icon = PanelAssets.WindowIcon();
        Canvas = new DrawingCanvas(drawing);
        Stage = new FashionStage(drawing.Model, zoom: 2, interactive: false);
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("118,10,*,10,274"), RowDefinitions = new RowDefinitions("*,Auto"), Margin = new Thickness(12) };
        ViewList = Left();
        grid.Children.Add(ViewList);
        var middle = Middle();
        Grid.SetColumn(middle, 2);
        grid.Children.Add(middle);
        var right = Right();
        Grid.SetColumn(right, 4);
        grid.Children.Add(right);
        var footer = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
        var ends = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _discard, _done } };
        DockPanel.SetDock(ends, Dock.Right);
        footer.Children.Add(ends);
        footer.Children.Add(_note);
        Grid.SetRow(footer, 1);
        Grid.SetColumnSpan(footer, 5);
        grid.Children.Add(footer);
        Content = grid;
        Wire();
        Refresh();
        RefreshPictures();
    }

    public FashionDrawing Drawing => _drawing;

    public DrawingCanvas Canvas { get; }

    public FashionStage Stage { get; }

    public Control ViewList { get; }

    public IReadOnlyDictionary<DrawingTool, ToggleButton> Tools => _tools;

    public IReadOnlyList<Button> ViewButtons => _drawing.Views.Select(view => _views[view.Index].Button).ToList();

    public Control ColorList => _sets;

    public int ShownTones => _tones.Count;

    public Button UndoButton => _undo;

    public Button EmptyButton => _empty;

    public Button PartsButton => _parts;

    public Button DoneButton => _done;

    public Button DiscardButton => _discard;

    public bool Press(Key key, KeyModifiers modifiers = KeyModifiers.None)
    {
        var board = _drawing.Board;
        if (modifiers.HasFlag(KeyModifiers.Control))
        {
            switch (key)
            {
                case Key.Z when modifiers.HasFlag(KeyModifiers.Shift):
                case Key.Y:
                    board.Redo();
                    return true;
                case Key.Z:
                    board.Undo();
                    return true;
                case Key.C:
                    board.Copy();
                    return true;
                case Key.V:
                    board.Paste();
                    return true;
                case Key.A:
                    board.SelectAll();
                    return true;
                default:
                    return false;
            }
        }

        var every = modifiers.HasFlag(KeyModifiers.Shift);
        switch (key)
        {
            case Key.Left:
                board.Nudge(-1, 0, every);
                return true;
            case Key.Right:
                board.Nudge(1, 0, every);
                return true;
            case Key.Up:
                board.Nudge(0, -1, every);
                return true;
            case Key.Down:
                board.Nudge(0, 1, every);
                return true;
            case Key.Delete:
                board.Clear();
                return true;
            case Key.PageUp:
                _drawing.Step(-1);
                return true;
            case Key.PageDown:
                _drawing.Step(1);
                return true;
        }

        if (Array.FindIndex(ToolList, tool => tool.Key == key) is var found && found < 0) return false;
        board.ChooseTool(ToolList[found].Tool);
        return true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        if (e.Source is not TextBox && Press(e.Key, e.KeyModifiers)) e.Handled = true;
        base.OnKeyDown(e);
    }

    protected override async void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        Canvas.Focus();
        Center();
        await _drawing.LearnColorsAsync().ConfigureAwait(true);
        _learning.IsVisible = false;
    }

    private static Border Card(Control child) => new()
    {
        Background = Tokens.Surface1,
        BorderBrush = Tokens.BorderSubtle,
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(8),
        Padding = new Thickness(8),
        Child = child,
    };

    private static Border Swatch(Rgb color, double width, double height) => new()
    {
        Width = width,
        Height = height,
        Background = new SolidColorBrush(Color.FromRgb(color.Red, color.Green, color.Blue)),
        BorderThickness = new Thickness(2),
        BorderBrush = Brushes.Transparent,
        Cursor = new Cursor(StandardCursorType.Hand),
    };

    private Border Left()
    {
        var list = new StackPanel { Spacing = 6 };
        foreach (var view in _drawing.Views)
        {
            var image = new Image { Width = ThumbnailSide, Height = ThumbnailSide, Stretch = Stretch.Uniform };
            RenderOptions.SetBitmapInterpolationMode(image, BitmapInterpolationMode.HighQuality);
            var stack = new StackPanel { Spacing = 2, HorizontalAlignment = HorizontalAlignment.Center };
            stack.Children.Add(image);
            stack.Children.Add(new TextBlock { Text = view.Label, FontSize = Tokens.FontSizeCaption, Foreground = Tokens.TextPrimary, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap });
            var button = new Button { Content = stack, Padding = new Thickness(2), MinHeight = 0, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center, BorderThickness = new Thickness(2), Background = Tokens.Surface0, CornerRadius = new CornerRadius(6) };
            button.Click += (_, _) => _drawing.Choose(view);
            _views[view.Index] = (button, image);
            list.Children.Add(button);
        }

        return Card(new ScrollViewer { Content = list, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });
    }

    private Grid Middle()
    {
        var tools = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var (tool, name, key) in ToolList)
        {
            var button = new ToggleButton { Content = Loc.T(name), Height = GameSkin.ControlHeight + 4, MinHeight = 0, Padding = new Thickness(10, 0), Margin = new Thickness(0, 0, 4, 6), VerticalContentAlignment = VerticalAlignment.Center, Foreground = Tokens.TextPrimary };
            button.Classes.Add("chip");
            ToolTip.SetTip(button, Loc.F(Str.DrawKey, key.ToString()));
            button.Click += (_, _) =>
            {
                _drawing.Board.ChooseTool(tool);
                button.IsChecked = true;
            };
            _tools[tool] = button;
            tools.Children.Add(button);
        }

        var size = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(8, 0, 12, 6) };
        size.Children.Add(new TextBlock { Text = Loc.T(Str.DrawSize), VerticalAlignment = VerticalAlignment.Center });
        size.Children.Add(_size);
        tools.Children.Add(size);
        tools.Children.Add(_mirror);
        var top = new StackPanel { Children = { tools, GmKit.Line(_undo, _redo, _copy, _paste, _flip, _outline, _clear, _parts, _empty) } };
        var desk = new Border { Background = Tokens.Surface2, BorderBrush = Tokens.BorderSubtle, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), ClipToBounds = true };
        Canvas.HorizontalAlignment = HorizontalAlignment.Center;
        Canvas.VerticalAlignment = VerticalAlignment.Center;
        _desk.Content = Canvas;
        desk.Child = _desk;
        var shown = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
        foreach (var part in new Control[] { _character, _original, _grid, _out, _zoom, _in }) shown.Children.Add(part);
        var grid = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto") };
        grid.Children.Add(top);
        Grid.SetRow(desk, 1);
        grid.Children.Add(desk);
        Grid.SetRow(shown, 2);
        grid.Children.Add(shown);
        return grid;
    }

    private Grid Right()
    {
        var left = GmKit.Plain("⟲");
        var right = GmKit.Plain("⟳");
        var walk = GmKit.Choice([Loc.T(Str.FashionStand), Loc.T(Str.FashionWalk), Loc.T(Str.FashionRun), Loc.T(Str.FashionSit), Loc.T(Str.FashionGlad)], 120);
        walk.SelectedIndex = (int)_drawing.Model.Action;
        left.Click += (_, _) => _drawing.Model.Turn(1);
        right.Click += (_, _) => _drawing.Model.Turn(-1);
        walk.SelectionChanged += (_, _) => _drawing.Model.ChooseAction((OutfitAction)Math.Max(0, walk.SelectedIndex));
        Stage.HorizontalAlignment = HorizontalAlignment.Center;
        var turn = GmKit.Line(left, right, walk);
        turn.HorizontalAlignment = HorizontalAlignment.Center;
        turn.Margin = new Thickness(0, 8, 0, 0);
        var now = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 0, 0, 6), Children = { _now, _hex } };
        var colors = new StackPanel { Spacing = 4 };
        colors.Children.Add(now);
        colors.Children.Add(new TextBlock { Text = Loc.T(Str.DrawPieceColors), FontWeight = FontWeight.SemiBold });
        colors.Children.Add(_pieceColors);
        colors.Children.Add(new TextBlock { Text = Loc.T(Str.DrawSets), FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 6, 0, 0) });
        colors.Children.Add(GmKit.Hint(Loc.T(Str.DrawSetsNote)));
        colors.Children.Add(_learning);
        colors.Children.Add(_sets);
        var card = Card(new ScrollViewer { Content = colors, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });
        var grid = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,*") };
        grid.Children.Add(Stage);
        Grid.SetRow(turn, 1);
        grid.Children.Add(turn);
        Grid.SetRow(card, 2);
        grid.Children.Add(card);
        return grid;
    }

    private void Wire()
    {
        var board = _drawing.Board;
        board.Changed += Refresh;
        board.Edited += RefreshPictures;
        Canvas.ZoomChanged += () =>
        {
            Refresh();
            Center();
        };
        _size.SelectionChanged += (_, _) =>
        {
            if (!_filling) board.ChooseSize(_size.SelectedIndex + 1);
        };
        _mirror.IsCheckedChanged += (_, _) =>
        {
            if (!_filling) board.ChooseMirror(_mirror.IsChecked == true);
        };
        _character.IsCheckedChanged += (_, _) => Canvas.ShowCharacter = _character.IsChecked == true;
        _original.IsCheckedChanged += (_, _) => Canvas.ShowOriginal = _original.IsChecked == true;
        _grid.IsCheckedChanged += (_, _) => Canvas.ShowGrid = _grid.IsChecked == true;
        _undo.Click += (_, _) => board.Undo();
        _redo.Click += (_, _) => board.Redo();
        _copy.Click += (_, _) => board.Copy();
        _paste.Click += (_, _) => board.Paste();
        _flip.Click += (_, _) => board.Flip();
        _outline.Click += (_, _) => board.Outline();
        _clear.Click += (_, _) => board.Clear();
        _empty.Click += (_, _) => board.Clear(everyView: true);
        _out.Click += (_, _) => Canvas.Zoom--;
        _in.Click += (_, _) => Canvas.Zoom++;
        _parts.Click += async (_, _) => await new FashionPartsWindow(_drawing).ShowDialog(this).ConfigureAwait(true);
        _hex.TextChanged += (_, _) =>
        {
            if (!_filling && _hex.IsFocused && Rgb.TryParse(_hex.Text?.Trim(), out var color)) board.ChooseColor(color);
        };
        _done.Click += (_, _) => Close();
        _discard.Click += (_, _) =>
        {
            _drawing.Discard();
            Close();
        };
    }

    private void Center()
    {
        _desk.UpdateLayout();
        _desk.Offset = new Vector(Math.Max(0, (_desk.Extent.Width - _desk.Viewport.Width) / 2), Math.Max(0, (_desk.Extent.Height - _desk.Viewport.Height) / 2));
    }

    private void Refresh()
    {
        _filling = true;
        try
        {
            var board = _drawing.Board;
            foreach (var (tool, button) in _tools) button.IsChecked = board.Tool == tool;
            foreach (var (index, view) in _views) view.Button.BorderBrush = index == board.View ? Tokens.Accent : Brushes.Transparent;
            if (_shownView != board.View) _views[_shownView = board.View].Button.BringIntoView();
            _size.SelectedIndex = board.Size - 1;
            _mirror.IsChecked = board.Mirror;
            _undo.IsEnabled = board.CanUndo;
            _redo.IsEnabled = board.CanRedo;
            _paste.IsEnabled = board.CanPaste;
            _zoom.Text = Canvas.Zoom.ToString(CultureInfo.InvariantCulture) + "×";
            _now.Background = new SolidColorBrush(Color.FromRgb(board.Color.Red, board.Color.Green, board.Color.Blue));
            if (!_hex.IsFocused) _hex.Text = board.Color.ToString();
            _note.Text = _drawing.View.Degrees is null ? Loc.T(Str.DrawNoteExtra) : _drawing.View.BehindBody ? Loc.T(Str.DrawNoteBehind) : Loc.T(Str.DrawNote);
            if (!ReferenceEquals(_shownSets, board.Sets)) ShowSets(board.Sets);
            foreach (var (set, color, box) in _tones) box.BorderBrush = ReferenceEquals(set, board.ChosenSet) && color == board.Color ? Tokens.TextPrimary : Brushes.Transparent;
        }
        finally
        {
            _filling = false;
        }
    }

    private void RefreshPictures()
    {
        foreach (var (index, view) in _views) view.Image.Source = GmBitmaps.Of(ArtRoom.Crop(_drawing.Board.Pictures[index]));
        _pieceColors.Children.Clear();
        foreach (var color in _drawing.PieceColors(MostPieceColors))
        {
            var box = Swatch(color, 22, 22);
            box.PointerPressed += (_, _) => _drawing.Board.ChooseColor(color, _drawing.Board.Sets.All.FirstOrDefault(set => set.Tones.Contains(color)));
            _pieceColors.Children.Add(box);
        }
    }

    private void ShowSets(ColorSets sets)
    {
        _shownSets = sets;
        _tones.Clear();
        _sets.Children.Clear();
        foreach (var set in sets.All)
        {
            var strip = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 8, 5) };
            ToolTip.SetTip(strip, set.Source);
            foreach (var color in set.Tones)
            {
                var box = Swatch(color, 18, 20);
                box.PointerPressed += (_, _) => _drawing.Board.ChooseColor(color, set);
                strip.Children.Add(box);
                _tones.Add((set, color, box));
            }

            _sets.Children.Add(strip);
        }
    }
}
