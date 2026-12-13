using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace tPoseidon.Ui;

public enum PieceGlyph
{
    Close,
    Minimize,
    Maximize,
    Restore,
    Help,
}

public sealed class PieceButton : Control
{
    private readonly PieceGlyph _glyph;
    private bool _over;
    private bool _down;

    public PieceButton(PieceGlyph glyph)
    {
        _glyph = glyph;
        Width = GameSkin.PieceHit;
        Height = GameWindow.TitleHeight;
        Cursor = new Cursor(StandardCursorType.Arrow);
        Focusable = false;
    }

    public event Action? Clicked;

    public bool IsOver => _over;

    public void Click() => Clicked?.Invoke();

    public override void Render(DrawingContext context)
    {
        var face = _down ? Tokens.Surface3 : _over ? Brushes.White : Tokens.Cream;
        var size = GameSkin.PieceSize;
        var box = new Rect(Math.Floor((Width - size) / 2), Math.Floor((Height - size) / 2), size, size);
        context.FillRectangle(Brushes.Transparent, new Rect(0, 0, Width, Height));
        context.FillRectangle(face, box);
        context.DrawRectangle(null, new Pen(Tokens.FrameShade, 1), new Rect(box.X + 0.5, box.Y + 0.5, size - 1, size - 1));
        context.DrawLine(new Pen(Brushes.White, 1), new Point(box.X + 1.5, box.Y + 1.5), new Point(box.Right - 1.5, box.Y + 1.5));
        var ink = new Pen(Tokens.TextPrimary, 2.2) { LineCap = PenLineCap.Square };
        var o = _down ? 1 : 0;
        var x = box.X + o;
        var y = box.Y + o;
        switch (_glyph)
        {
            case PieceGlyph.Close:
                context.DrawLine(ink, new Point(x + 6.5, y + 6.5), new Point(x + 15.5, y + 15.5));
                context.DrawLine(ink, new Point(x + 15.5, y + 6.5), new Point(x + 6.5, y + 15.5));
                break;
            case PieceGlyph.Minimize:
                context.DrawLine(ink, new Point(x + 6, y + 15), new Point(x + 16, y + 15));
                break;
            case PieceGlyph.Maximize:
                context.DrawRectangle(null, ink, new Rect(x + 6, y + 6, 10, 10));
                context.DrawLine(ink, new Point(x + 6, y + 6.2), new Point(x + 16, y + 6.2));
                break;
            case PieceGlyph.Help:
                context.DrawLine(ink, new Point(x + 7.5, y + 8), new Point(x + 7.5, y + 6.5));
                context.DrawLine(ink, new Point(x + 8, y + 6), new Point(x + 14, y + 6));
                context.DrawLine(ink, new Point(x + 14.5, y + 6.5), new Point(x + 14.5, y + 9.5));
                context.DrawLine(ink, new Point(x + 14, y + 10.5), new Point(x + 11.5, y + 10.5));
                context.DrawLine(ink, new Point(x + 11, y + 11), new Point(x + 11, y + 12.5));
                context.FillRectangle(Tokens.TextPrimary, new Rect(x + 10, y + 15, 2.2, 2.2));
                break;
            default:
                context.DrawRectangle(null, ink, new Rect(x + 5.5, y + 8.5, 8, 8));
                context.DrawLine(ink, new Point(x + 8.5, y + 5.5), new Point(x + 16.5, y + 5.5));
                context.DrawLine(ink, new Point(x + 16.5, y + 5.5), new Point(x + 16.5, y + 13.5));
                break;
        }
    }

    protected override void OnPointerEntered(PointerEventArgs e)
    {
        _over = true;
        InvalidateVisual();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        _over = false;
        _down = false;
        InvalidateVisual();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            _down = true;
            e.Handled = true;
            InvalidateVisual();
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        var fire = _down && _over;
        _down = false;
        InvalidateVisual();
        if (fire)
        {
            e.Handled = true;
            Clicked?.Invoke();
        }
    }
}

public class GameWindow : Window
{
    public const double TitleHeight = 28;
    public const double SideWidth = 4;
    public const double GripWidth = 4;

    private readonly TextBlock _title = new() { VerticalAlignment = VerticalAlignment.Center, FontSize = 14, Foreground = Brushes.White, FontWeight = FontWeight.Bold, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock _shadow = new() { VerticalAlignment = VerticalAlignment.Center, FontSize = 14, FontWeight = FontWeight.Bold, TextTrimming = TextTrimming.CharacterEllipsis, IsHitTestVisible = false };
    private readonly PieceButton _help = new(PieceGlyph.Help) { IsVisible = false };
    private readonly Border _cover = new() { ClipToBounds = true };
    private readonly PieceButton _minimize = new(PieceGlyph.Minimize);
    private readonly PieceButton _maximize = new(PieceGlyph.Maximize);
    private readonly PieceButton _close = new(PieceGlyph.Close);
    private readonly Border _root = new();
    private readonly Border _body = new();
    private readonly Grid _bar = new();
    private readonly Control[] _grips;

    public GameWindow()
    {
        ExtendClientAreaToDecorationsHint = true;
        ExtendClientAreaChromeHints = Avalonia.Platform.ExtendClientAreaChromeHints.NoChrome;
        ExtendClientAreaTitleBarHeightHint = -1;
        FontFamily = Tokens.UiFont;
        FontSize = Tokens.FontSizeBody;
        Foreground = Tokens.TextPrimary;
        Background = Tokens.Surface0;
        UseLayoutRounding = true;
        _shadow.Foreground = new SolidColorBrush(Color.Parse("#393163"), 0.55);
        _grips = BuildGrips();
        Template = new FuncControlTemplate<GameWindow>(BuildFrame);
        _close.Clicked += Close;
        _minimize.Clicked += () => WindowState = WindowState.Minimized;
        _maximize.Clicked += ToggleMaximize;
        ScalingChanged += (_, _) => ApplyTextMode();
        Opened += (_, _) =>
        {
            ApplyTextMode();
            Sync();
        };
        LocBinding.Attach(this);
        ApplyTextMode();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == TitleProperty)
        {
            _title.Text = Title;
            _shadow.Text = Title;
        }
        else if (change.Property == WindowStateProperty || change.Property == CanResizeProperty || change.Property == OffScreenMarginProperty || change.Property == IsActiveProperty || change.Property == SizeToContentProperty)
        {
            Sync();
        }
    }

    public string TitleText => _title.Text ?? string.Empty;

    public PieceButton HelpButton => _help;

    public Control? Cover
    {
        get => _cover.Child;
        set => _cover.Child = value;
    }

    public PieceButton CloseButton => _close;

    public PieceButton MinimizeButton => _minimize;

    public PieceButton MaximizeButton => _maximize;

    public Control TitleBar => _bar;

    public IReadOnlyList<Control> Grips => _grips;

    public static bool CrispText(double renderScaling) => renderScaling <= 1.0;

    public void ApplyTextMode() =>
        RenderOptions.SetTextRenderingMode(this, CrispText(RenderScaling) ? TextRenderingMode.Alias : TextRenderingMode.Antialias);

    public void ToggleMaximize()
    {
        if (CanResize)
        {
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        }
    }

    private Border BuildFrame(GameWindow owner, INameScope scope)
    {
        var presenter = new ContentPresenter { Name = "PART_ContentPresenter" };
        presenter.Bind(ContentPresenter.ContentProperty, new Avalonia.Data.Binding(nameof(Content)) { Source = owner });
        presenter.Bind(ContentPresenter.ContentTemplateProperty, new Avalonia.Data.Binding(nameof(ContentTemplate)) { Source = owner });
        scope.Register("PART_ContentPresenter", presenter);

        _bar.ColumnDefinitions = new ColumnDefinitions("*,Auto");
        _bar.Height = TitleHeight;
        _bar.Background = Brushes.Transparent;
        var titleHost = new Grid { Margin = new Thickness(8, 0, 4, 0), IsHitTestVisible = false };
        _shadow.Margin = new Thickness(1, 1, 0, 0);
        titleHost.Children.Add(_shadow);
        titleHost.Children.Add(_title);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 0, Margin = new Thickness(0, 0, 2, 0), VerticalAlignment = VerticalAlignment.Stretch };
        buttons.Children.Add(_help);
        buttons.Children.Add(_minimize);
        buttons.Children.Add(_maximize);
        buttons.Children.Add(_close);
        Grid.SetColumn(buttons, 1);
        _bar.Children.Add(titleHost);
        _bar.Children.Add(buttons);
        _bar.PointerPressed += OnBarPressed;

        _body.Background = Tokens.Surface0;
        _body.BorderBrush = Tokens.FrameShade;
        _body.BorderThickness = new Thickness(1, 1, 0, 0);
        _body.BoxShadow = BoxShadows.Parse("inset 0 3 4 -1 #39316340");
        _body.Child = presenter;
        _body.ClipToBounds = true;

        var face = new Grid { RowDefinitions = new RowDefinitions("Auto,*") };
        face.Children.Add(_bar);
        Grid.SetRow(_body, 1);
        face.Children.Add(_body);
        Grid.SetRow(_cover, 1);
        face.Children.Add(_cover);

        var frame = new Border
        {
            Background = Tokens.Frame,
            BorderBrush = Tokens.Outline,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(SideWidth - 1, 0, SideWidth - 1, SideWidth - 1),
            Child = face,
        };
        var layer = new Grid();
        layer.Children.Add(frame);
        foreach (var grip in _grips)
        {
            layer.Children.Add(grip);
        }

        _root.Child = new VisualLayerManager { Child = layer };
        _root.Background = Tokens.Outline;
        return _root;
    }

    private Control[] BuildGrips()
    {
        Control Grip(WindowEdge edge, HorizontalAlignment h, VerticalAlignment v, StandardCursorType cursor)
        {
            var width = h == HorizontalAlignment.Stretch ? double.NaN : GripWidth;
            var height = v == VerticalAlignment.Stretch ? double.NaN : GripWidth;
            var grip = new Border { HorizontalAlignment = h, VerticalAlignment = v, Width = width, Height = height, Background = Brushes.Transparent, Cursor = new Cursor(cursor), Tag = edge };
            grip.PointerPressed += (_, e) =>
            {
                if (CanResize && WindowState == WindowState.Normal && e.GetCurrentPoint(grip).Properties.IsLeftButtonPressed)
                {
                    BeginResizeDrag(edge, e);
                }
            };
            return grip;
        }

        return
        [
            Grip(WindowEdge.West, HorizontalAlignment.Left, VerticalAlignment.Stretch, StandardCursorType.SizeWestEast),
            Grip(WindowEdge.East, HorizontalAlignment.Right, VerticalAlignment.Stretch, StandardCursorType.SizeWestEast),
            Grip(WindowEdge.North, HorizontalAlignment.Stretch, VerticalAlignment.Top, StandardCursorType.SizeNorthSouth),
            Grip(WindowEdge.South, HorizontalAlignment.Stretch, VerticalAlignment.Bottom, StandardCursorType.SizeNorthSouth),
            Grip(WindowEdge.NorthWest, HorizontalAlignment.Left, VerticalAlignment.Top, StandardCursorType.TopLeftCorner),
            Grip(WindowEdge.NorthEast, HorizontalAlignment.Right, VerticalAlignment.Top, StandardCursorType.TopRightCorner),
            Grip(WindowEdge.SouthWest, HorizontalAlignment.Left, VerticalAlignment.Bottom, StandardCursorType.BottomLeftCorner),
            Grip(WindowEdge.SouthEast, HorizontalAlignment.Right, VerticalAlignment.Bottom, StandardCursorType.BottomRightCorner),
        ];
    }

    private void OnBarPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(_bar).Properties.IsLeftButtonPressed || e.Source is PieceButton)
        {
            return;
        }

        if (e.ClickCount == 2)
        {
            ToggleMaximize();
            return;
        }

        BeginMoveDrag(e);
    }

    private void Sync()
    {
        var resizable = CanResize && SizeToContent == SizeToContent.Manual;
        _maximize.IsVisible = resizable;
        _minimize.IsVisible = resizable || ShowInTaskbar;
        var maximized = WindowState == WindowState.Maximized;
        _root.Padding = maximized ? OffScreenMargin : default;
        foreach (var grip in _grips)
        {
            grip.IsVisible = resizable && !maximized;
        }

        _title.Opacity = IsActive ? 1.0 : 0.85;
    }
}
