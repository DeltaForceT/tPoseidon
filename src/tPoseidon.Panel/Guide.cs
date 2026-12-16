using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace tPoseidon.Panel;

public sealed record GuideStep(Str Title, Str Text, Func<Control?>? Target = null, Func<bool>? Done = null, Func<Control?>? To = null);

public sealed class Guide : Avalonia.Controls.Panel
{
    public const double CardWidth = 330;
    private const double Gap = 14;
    private const double Edge = 12;
    private const double Low = 60;

    private readonly GameWindow _window;
    private string _key;
    private Func<string> _name;
    private readonly PanelPreferences _preferences;
    private readonly GuideShade _shade = new() { IsHitTestVisible = false };
    private readonly Border _card = new()
    {
        Width = CardWidth,
        Padding = new Thickness(14, 12),
        Background = Tokens.Surface0,
        BorderBrush = Tokens.Accent,
        BorderThickness = new Thickness(2),
        CornerRadius = new CornerRadius(8),
        BoxShadow = BoxShadows.Parse("0 4 16 0 #39316380"),
    };

    private readonly DispatcherTimer _watch = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private Rect? _hole;
    private bool _doneBefore;

    public Guide(GameWindow window, string key, Func<string> name, IReadOnlyList<GuideStep> steps, PanelPreferences preferences)
    {
        ArgumentNullException.ThrowIfNull(window);
        _window = window;
        _key = key ?? throw new ArgumentNullException(nameof(key));
        _name = name ?? throw new ArgumentNullException(nameof(name));
        Steps = steps ?? throw new ArgumentNullException(nameof(steps));
        _preferences = preferences ?? throw new ArgumentNullException(nameof(preferences));
        IsVisible = false;
        Children.Add(_shade);
        Children.Add(_card);
        window.Cover = this;
        window.HelpButton.IsVisible = true;
        ToolTip.SetTip(window.HelpButton, Loc.T(Str.GuideHelpTip));
        window.HelpButton.Clicked += Start;
        window.LayoutUpdated += OnLayoutUpdated;
        Loc.Changed += Rebuild;
        _watch.Tick += (_, _) => Check();
        window.Closed += (_, _) =>
        {
            _watch.Stop();
            window.LayoutUpdated -= OnLayoutUpdated;
            Loc.Changed -= Rebuild;
        };
    }

    public IReadOnlyList<GuideStep> Steps { get; private set; }

    public string Key => _key;

    public int Step { get; private set; } = -1;

    public bool Asking { get; private set; }

    public bool Running => Step >= 0;

    public Rect? Hole => _hole;

    public Border Card => _card;

    public Button? Forward { get; private set; }

    public Button? Other { get; private set; }

    public void Use(string key, Func<string> name, IReadOnlyList<GuideStep> steps)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(steps);
        Asking = false;
        Step = -1;
        _hole = null;
        _watch.Stop();
        IsVisible = false;
        _key = key;
        _name = name;
        Steps = steps;
        _window.HelpButton.IsVisible = steps.Count > 0;
    }

    public bool OfferOnce()
    {
        if (Steps.Count == 0 || _preferences.GuidesAnswered.Contains(_key, StringComparer.Ordinal)) return false;
        Asking = true;
        Step = -1;
        IsVisible = true;
        Rebuild();
        return true;
    }

    public void Start()
    {
        Remember();
        Asking = false;
        Go(0);
    }

    public void Stop()
    {
        Remember();
        Asking = false;
        Step = -1;
        _hole = null;
        _watch.Stop();
        IsVisible = false;
    }

    public void Next()
    {
        if (Step + 1 >= Steps.Count) Stop();
        else Go(Step + 1);
    }

    public void Back()
    {
        if (Step > 0) Go(Step - 1);
    }

    public void Check()
    {
        if (Running && !_doneBefore && Steps[Step].Done is { } done && done()) Next();
    }

    private void Go(int step)
    {
        Step = step;
        IsVisible = true;
        var current = Steps[step];
        _doneBefore = current.Done?.Invoke() ?? false;
        if (current.Done is null) _watch.Stop();
        else _watch.Start();
        current.Target?.Invoke()?.BringIntoView();
        Rebuild();
        Follow();
    }

    private void Remember()
    {
        if (_preferences.GuidesAnswered.Contains(_key, StringComparer.Ordinal)) return;
        _preferences.GuidesAnswered.Add(_key);
        _preferences.TrySave();
    }

    private void Rebuild()
    {
        if (Asking) BuildOffer();
        else if (Running) BuildStep();
    }

    private void BuildOffer()
    {
        _shade.Show(null, false);
        _hole = null;
        var yes = GmKit.Plain(Loc.T(Str.GuideYes), primary: true);
        yes.Click += (_, _) => Start();
        var no = GmKit.Plain(Loc.T(Str.GuideNo));
        no.Click += (_, _) => Stop();
        Forward = yes;
        Other = no;
        _card.Child = Stack(
            Heading(Loc.T(Str.GuideOfferTitle)),
            Body(Loc.F(Str.GuideOfferText, _name())),
            new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 4, 0, 2), Children = { yes, no } },
            Small(Loc.T(Str.GuideOfferLater)));
        InvalidateArrange();
    }

    private void BuildStep()
    {
        var step = Steps[Step];
        var next = GmKit.Plain(Loc.T(Step + 1 == Steps.Count ? Str.GuideDone : Str.GuideNext), primary: true);
        next.Click += (_, _) => Next();
        var back = GmKit.Plain(Loc.T(Str.GuideBack));
        back.IsEnabled = Step > 0;
        back.Click += (_, _) => Back();
        var stop = GmKit.Plain(Loc.T(Str.GuideStop));
        stop.HorizontalAlignment = HorizontalAlignment.Right;
        stop.Click += (_, _) => Stop();
        Forward = next;
        Other = stop;
        var buttons = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,8,Auto,*"), Margin = new Thickness(0, 4, 0, 0) };
        buttons.Children.Add(back);
        Grid.SetColumn(next, 2);
        buttons.Children.Add(next);
        Grid.SetColumn(stop, 3);
        buttons.Children.Add(stop);
        var stack = Stack(Small(Loc.F(Str.GuideStepOf, Step + 1, Steps.Count)), Heading(Loc.T(step.Title)), Body(Loc.T(step.Text)));
        if (step.Done is not null && !_doneBefore)
        {
            var hint = Body(Loc.T(Str.GuideTry));
            hint.Foreground = Tokens.Accent;
            stack.Children.Add(hint);
        }

        stack.Children.Add(buttons);
        _card.Child = stack;
        InvalidateArrange();
    }

    private static StackPanel Stack(params Control[] rows)
    {
        var stack = new StackPanel { Spacing = 6 };
        stack.Children.AddRange(rows);
        return stack;
    }

    private static TextBlock Heading(string text) => new() { Text = text, FontSize = 15, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap, Foreground = Tokens.TextPrimary };

    private static TextBlock Body(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap, Foreground = Tokens.TextPrimary };

    private static TextBlock Small(string text) => new() { Text = text, FontSize = Tokens.FontSizeCaption, TextWrapping = TextWrapping.Wrap, Foreground = Tokens.TextSecondary };

    private void OnLayoutUpdated(object? sender, EventArgs e)
    {
        if (Running) Follow();
    }

    private void Follow()
    {
        var hole = Measure(Steps[Step].Target?.Invoke());
        if (hole is { } first && Measure(Steps[Step].To?.Invoke()) is { } last) hole = first.Union(last);
        if (hole == _hole && _shade.Active) return;
        _hole = hole;
        _shade.Show(hole, true);
        InvalidateArrange();
    }

    private Rect? Measure(Control? target)
    {
        if (target is null || !target.IsEffectivelyVisible || target.Bounds.Width < 1 || target.TransformToVisual(this) is not { } matrix) return null;
        var area = new Rect(target.Bounds.Size).TransformToAABB(matrix).Intersect(new Rect(Bounds.Size));
        foreach (var scroll in target.GetVisualAncestors().OfType<ScrollViewer>())
        {
            if (scroll.TransformToVisual(this) is { } outer) area = area.Intersect(new Rect(scroll.Bounds.Size).TransformToAABB(outer));
        }

        return area.Width < 4 || area.Height < 4 ? null : new Rect(Math.Round(area.X), Math.Round(area.Y), Math.Round(area.Width), Math.Round(area.Height));
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        _card.Measure(new Size(CardWidth, double.PositiveInfinity));
        _shade.Measure(availableSize);
        return default;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        _shade.Arrange(new Rect(finalSize));
        var card = _card.DesiredSize;
        var place = Asking ? new Point(finalSize.Width - card.Width - Edge, finalSize.Height - card.Height - Edge) : Place(_hole, card, finalSize);
        _card.Arrange(new Rect(place, card));
        return finalSize;
    }

    public static Point Place(Rect? hole, Size card, Size area)
    {
        if (hole is not { } target) return new Point(Math.Round(Math.Max(0, (area.Width - card.Width) / 2)), Math.Round(Math.Max(0, (area.Height - card.Height) / 2)));
        var y = Clamp(target.Y, card.Height, area.Height);
        var x = Clamp(target.X, card.Width, area.Width);
        var fitsBelow = target.Bottom + Gap + card.Height + Edge <= area.Height;
        if (target.Height < Low && fitsBelow) return new Point(x, target.Bottom + Gap);
        if (target.Right + Gap + card.Width + Edge <= area.Width) return new Point(target.Right + Gap, y);
        if (fitsBelow) return new Point(x, target.Bottom + Gap);
        if (target.X - Gap - card.Width >= Edge) return new Point(target.X - Gap - card.Width, y);
        if (target.Y - Gap - card.Height >= Edge) return new Point(x, target.Y - Gap - card.Height);
        return new Point(Math.Max(0, Math.Min(target.Right, area.Width) - card.Width - Edge), Math.Max(0, Math.Min(target.Bottom, area.Height) - card.Height - Edge));

        static double Clamp(double value, double size, double room) => Math.Max(Edge, Math.Min(value, room - size - Edge));
    }
}

public sealed class GuideShade : Control
{
    private static readonly IBrush Dim = new SolidColorBrush(Color.FromArgb(105, 41, 33, 74));
    private Rect? _hole;

    public bool Active { get; private set; }

    public void Show(Rect? hole, bool active)
    {
        _hole = hole;
        Active = active;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        if (!Active) return;
        var all = new Rect(Bounds.Size);
        if (_hole is not { } hole)
        {
            context.FillRectangle(Dim, all);
            return;
        }

        context.FillRectangle(Dim, new Rect(0, 0, all.Width, hole.Y));
        context.FillRectangle(Dim, new Rect(0, hole.Bottom, all.Width, Math.Max(0, all.Height - hole.Bottom)));
        context.FillRectangle(Dim, new Rect(0, hole.Y, hole.X, hole.Height));
        context.FillRectangle(Dim, new Rect(hole.Right, hole.Y, Math.Max(0, all.Width - hole.Right), hole.Height));
        context.DrawRectangle(null, new Pen(Tokens.Orange, 3), hole.Deflate(1.5), 4, 4);
    }
}
