using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;

namespace tPoseidon.Panel;

public enum WhatsNewMode
{
    Latest,
    History,
}

public sealed class WhatsNewWindow : Window
{
    public const double LatestWidth = 640;
    public const double HistoryWidth = 960;
    public const double SheetHeight = 760;

    private const double InsetSide = ParchmentMetrics.HorizontalMargin + 36;
    private const double InsetEnd = ParchmentMetrics.VerticalMargin + ParchmentMetrics.RollHeight + 16;
    private static readonly TimeSpan FadeOutLength = TimeSpan.FromMilliseconds(110);
    private static readonly TimeSpan FadeInLength = TimeSpan.FromMilliseconds(170);

    private readonly IReadOnlyList<ReleaseNote> _notes;
    private readonly Motion _motion;
    private readonly bool _systemReduced;
    private readonly Action<Uri> _openLink;
    private readonly ParchmentScroll _scroll = new() { Openness = 0 };
    private readonly Grid _host = new();
    private readonly Grid _stage = new();
    private int _run;
    private int _selected;
    private double _fade = 1;
    private bool _closeAnimated;
    private WhatsNewMode _mode;

    public WhatsNewWindow(IReadOnlyList<ReleaseNote> notes, Motion motion, bool? systemReduced = null, Action<Uri>? openLink = null, WhatsNewMode mode = WhatsNewMode.Latest)
    {
        _notes = notes ?? throw new ArgumentNullException(nameof(notes));
        _motion = motion ?? throw new ArgumentNullException(nameof(motion));
        _systemReduced = systemReduced ?? SystemMotion.PrefersReduced();
        _openLink = openLink ?? LaunchLink;
        _mode = mode;
        Title = Loc.T(Str.PanelPagesWhatSNew);
        LocBinding.Attach(this);
        SystemDecorations = SystemDecorations.None;
        Background = Brushes.Transparent;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        CanResize = false;
        RequestedThemeVariant = ThemeVariant.Light;
        FontFamily = InkPalette.Body;
        Foreground = InkPalette.Ink;
        UseLayoutRounding = true;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Icon = PanelAssets.WindowIcon();
        Styles.AddRange(InkStyles());
        Resources["ScrollBarTrackFill"] = Brushes.Transparent;
        Resources["ScrollBarTrackFillPointerOver"] = Tokens.Brush("#20704A22");

        ApplySize();
        _host.Margin = new Thickness(InsetSide, InsetEnd, InsetSide, InsetEnd);
        _host.HorizontalAlignment = HorizontalAlignment.Left;
        _host.Children.Add(_stage);
        var root = new Grid();
        root.Children.Add(_scroll);
        root.Children.Add(_host);
        Content = root;
        BuildStage();
        _scroll.PointerPressed += OnDragStart;
        KeyDown += OnKeyDown;
        Opened += (_, _) => OnShown();
        Closing += OnClosingRequested;
        PropertyChanged += (_, e) =>
        {
            if (e.Property == ClientSizeProperty)
            {
                Remeasure();
            }
        };
        ApplyPose();
    }

    public WhatsNewMode Mode => _mode;

    public ParchmentScroll Scroll => _scroll;

    public bool IsOpen => _scroll.Openness >= 1;

    public Control Stage => _stage;

    public int SelectedIndex => _selected;

    public bool Reduced => _motion.Reduced || _systemReduced;

    public static double WindowWidth(WhatsNewMode mode) => (mode == WhatsNewMode.Latest ? LatestWidth : HistoryWidth) + 2 * ParchmentMetrics.HorizontalMargin;

    public static double StageWidth(WhatsNewMode mode) => WindowWidth(mode) - (2 * InsetSide);

    public void Seek(double openness)
    {
        _run++;
        _scroll.Openness = openness;
        ApplyPose();
    }

    public void ShowHistory() => Switch(WhatsNewMode.History);

    public void ShowLatest() => Switch(WhatsNewMode.Latest);

    public void Select(int index)
    {
        if (index < 0 || index >= _notes.Count || index == _selected)
        {
            return;
        }

        _selected = index;
        if (_mode == WhatsNewMode.History)
        {
            Rebuild();
        }
    }

    public void RequestClose()
    {
        if (_closeAnimated)
        {
            return;
        }

        if (Reduced || !IsOpen || TopLevel.GetTopLevel(this) is null)
        {
            _closeAnimated = true;
            Close();
            return;
        }

        Play(0, ScrollMotion.CloseLength, () =>
        {
            _closeAnimated = true;
            Close();
        });
    }

    private static IEnumerable<Style> InkStyles()
    {
        yield return ThumbStyle(null, "#848CD6");
        yield return ThumbStyle(":pointerover", "#5A6394");
        yield return ThumbStyle(":pressed", "#29214A");
        yield return ButtonStyle("ink", null, "#F7E7BD", "#E8D4A0", "#525273", "#393984");
        yield return ButtonStyle("ink", ":pointerover", "#FFF3D6", "#F2DFB0", "#29214A", "#393984");
        yield return ButtonStyle("ink", ":pressed", "#E8D4A0", "#F7E7BD", "#525273", "#393984");
        yield return ButtonStyle("ink", ":disabled", "#E8D9B2", "#E0CDA0", "#A08A60", "#9A8660");
        yield return ButtonStyle("wax", null, "#FF6B94", "#E8527F", "#29214A", "#FFFFFF");
        yield return ButtonStyle("wax", ":pointerover", "#FF85A6", "#F06A91", "#29214A", "#FFFFFF");
        yield return ButtonStyle("wax", ":pressed", "#E8527F", "#D94A78", "#29214A", "#FFFFFF");
        yield return ButtonStyle("leaf", null, "#00E4CB93", "#00E4CB93", "#00000000", "#3B2412");
        yield return ButtonStyle("leaf", ":pointerover", "#55E4CB93", "#55E4CB93", "#00000000", "#6B2A14");
        yield return ButtonStyle("leaf", ":pressed", "#88D9BD80", "#88D9BD80", "#00000000", "#3B2412");
    }

    private static Style ThumbStyle(string? pseudo, string color)
    {
        var style = new Style(x =>
        {
            var selector = x.OfType<ScrollBar>().Template().OfType<Thumb>();
            return pseudo is null ? selector : selector.Class(pseudo);
        });
        style.Setters.Add(new Setter(TemplatedControl.BackgroundProperty, Tokens.Brush(color)));
        return style;
    }

    private static Style ButtonStyle(string cls, string? pseudo, string top, string bottom, string border, string foreground)
    {
        var style = new Style(x =>
        {
            var selector = x.OfType<Button>().Class(cls);
            if (pseudo is not null)
            {
                selector = selector.Class(pseudo);
            }

            return selector.Template().OfType<ContentPresenter>().Name("PART_ContentPresenter");
        });
        style.Setters.Add(new Setter(ContentPresenter.BackgroundProperty, new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops = [new GradientStop(Color.Parse(top), 0), new GradientStop(Color.Parse(bottom), 1)],
        }));
        style.Setters.Add(new Setter(ContentPresenter.BorderBrushProperty, Tokens.Brush(border)));
        style.Setters.Add(new Setter(ContentPresenter.BorderThicknessProperty, new Thickness(cls == "leaf" ? 0 : 1.5)));
        style.Setters.Add(new Setter(ContentPresenter.CornerRadiusProperty, new CornerRadius(cls == "leaf" ? 2 : 4)));
        style.Setters.Add(new Setter(ContentPresenter.ForegroundProperty, Tokens.Brush(foreground)));
        return style;
    }

    private static Button InkButton(string text, string cls, Action click)
    {
        var button = new Button
        {
            Content = text,
            FontFamily = InkPalette.Body,
            FontSize = 17,
            FontWeight = FontWeight.Bold,
            Padding = new Thickness(20, 7, 20, 8),
            MinHeight = 0,
            MinWidth = 96,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
        };
        button.Classes.Add(cls);
        button.Click += (_, _) => click();
        return button;
    }

    private static Border Divider() =>
        new Border
        {
            Height = 1.5,
            Margin = new Thickness(0, 10, 0, 10),
            Background = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0.5, RelativeUnit.Relative),
                EndPoint = new RelativePoint(1, 0.5, RelativeUnit.Relative),
                GradientStops = [new GradientStop(Color.Parse("#008A6232"), 0), new GradientStop(Color.Parse("#B08A6232"), 0.5), new GradientStop(Color.Parse("#008A6232"), 1)],
            },
        };

    private static TextBlock Caption(string text) =>
        new()
        {
            Text = text,
            FontFamily = InkPalette.Heading,
            FontSize = 13,
            FontWeight = FontWeight.Bold,
            Foreground = Tokens.Brush("#6E4521"),
            HorizontalAlignment = HorizontalAlignment.Center,
            TextAlignment = TextAlignment.Center,
        };

    private void ApplySize()
    {
        Width = WindowWidth(_mode);
        Height = SheetHeight + 2 * ParchmentMetrics.VerticalMargin;
        _host.Width = StageWidth(_mode);
    }

    private void OnShown()
    {
        FitToScreen();
        if (Reduced)
        {
            Seek(1);
            return;
        }

        Play(1, ScrollMotion.OpenLength, null);
    }

    private void FitToScreen()
    {
        if (Screens.ScreenFromWindow(this) is not { } screen)
        {
            return;
        }

        var available = screen.WorkingArea.Height / screen.Scaling - 24;
        if (available < Height)
        {
            Height = Math.Max(480, available);
        }
    }

    private void Play(double target, TimeSpan length, Action? done)
    {
        var from = _scroll.Openness;
        var span = TimeSpan.FromTicks((long)(length.Ticks * Math.Abs(target - from)));
        var token = ++_run;
        if (span <= TimeSpan.Zero || TopLevel.GetTopLevel(this) is not { } top)
        {
            _scroll.Openness = target;
            ApplyPose();
            done?.Invoke();
            return;
        }

        TimeSpan? start = null;
        void Frame(TimeSpan now)
        {
            if (token != _run)
            {
                return;
            }

            start ??= now;
            var t = Math.Clamp((now - start.Value) / span, 0, 1);
            _scroll.Openness = from + (target - from) * t;
            ApplyPose();
            if (t < 1)
            {
                top.RequestAnimationFrame(Frame);
            }
            else
            {
                done?.Invoke();
            }
        }

        top.RequestAnimationFrame(Frame);
    }

    private void Fade(double target, TimeSpan length, Action? done)
    {
        var from = _fade;
        var span = TimeSpan.FromTicks((long)(length.Ticks * Math.Abs(target - from)));
        var token = ++_run;
        if (Reduced || span <= TimeSpan.Zero || TopLevel.GetTopLevel(this) is not { } top)
        {
            _fade = target;
            ApplyPose();
            done?.Invoke();
            return;
        }

        TimeSpan? start = null;
        void Frame(TimeSpan now)
        {
            if (token != _run)
            {
                return;
            }

            start ??= now;
            var t = Math.Clamp((now - start.Value) / span, 0, 1);
            _fade = from + (target - from) * ScrollMotion.Smooth(t);
            ApplyPose();
            if (t < 1)
            {
                top.RequestAnimationFrame(Frame);
            }
            else
            {
                done?.Invoke();
            }
        }

        top.RequestAnimationFrame(Frame);
    }

    private void ApplyPose()
    {
        var content = _scroll.Pose.Content;
        _host.Opacity = content * _fade;
        _host.IsHitTestVisible = content > 0.6;
    }

    private void Switch(WhatsNewMode mode)
    {
        if (mode == _mode)
        {
            return;
        }

        Fade(0, FadeOutLength, () =>
        {
            Resize(mode);
            _mode = mode;
            Rebuild();
            Fade(1, FadeInLength, null);
        });
    }

    private void Resize(WhatsNewMode mode)
    {
        var delta = WindowWidth(mode) - WindowWidth(_mode);
        if (IsVisible)
        {
            var shift = (int)Math.Round(delta * RenderScaling / 2);
            Position = new PixelPoint(Position.X - shift, Position.Y);
        }

        Width = WindowWidth(mode);
        _host.Width = StageWidth(mode);
    }

    private void Rebuild()
    {
        _stage.Children.Clear();
        _stage.RowDefinitions.Clear();
        _stage.ColumnDefinitions.Clear();
        BuildStage();
        Remeasure();
    }

    private void Remeasure()
    {
        _host.InvalidateMeasure();
        foreach (var layoutable in _host.GetVisualDescendants().OfType<Layoutable>())
        {
            layoutable.InvalidateMeasure();
        }
    }

    private void BuildStage()
    {
        _stage.RowDefinitions.Add(new RowDefinition(GridLength.Star));
        _stage.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        var body = _mode == WhatsNewMode.Latest ? LatestPage() : HistoryPage();
        _stage.Children.Add(body);
        var footer = Footer();
        Grid.SetRow(footer, 1);
        _stage.Children.Add(footer);
    }

    private StackPanel Footer()
    {
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        row.Children.Add(_mode == WhatsNewMode.Latest
            ? Left(InkButton(Loc.T(Str.PanelPagesChangelogHistory), "ink", ShowHistory), _notes.Count > 0)
            : Left(InkButton(Loc.T(Str.WhatsNewWindowBackToWhatSNew), "ink", ShowLatest), true));
        var close = InkButton(Loc.T(Str.GmPlayersPageClose), "wax", RequestClose);
        Grid.SetColumn(close, 1);
        row.Children.Add(close);
        var stack = new StackPanel();
        stack.Children.Add(Divider());
        stack.Children.Add(row);
        return stack;

        static Button Left(Button button, bool enabled)
        {
            button.IsEnabled = enabled;
            button.HorizontalAlignment = HorizontalAlignment.Left;
            return button;
        }
    }

    private StackPanel Header(string caption, string title, double titleSize)
    {
        var seal = new WaxSeal { Width = 64, Height = 64, VerticalAlignment = VerticalAlignment.Top };
        var text = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(Caption(caption));
        text.Children.Add(new TextBlock
        {
            Text = title,
            FontFamily = InkPalette.Heading,
            FontWeight = FontWeight.Bold,
            FontSize = titleSize,
            LineHeight = titleSize * 1.28,
            Foreground = InkPalette.Title,
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
        });
        Grid.SetColumn(text, 1);
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("72,*,72"), Background = Brushes.Transparent };
        grid.Children.Add(seal);
        grid.Children.Add(text);
        grid.PointerPressed += OnDragStart;
        var stack = new StackPanel { Spacing = 8 };
        stack.Children.Add(grid);
        stack.Children.Add(new Flourish { HorizontalAlignment = HorizontalAlignment.Center });
        return stack;
    }

    private Grid LatestPage()
    {
        var grid = new Grid { RowDefinitions = new RowDefinitions("Auto,*") };
        if (_notes.Count == 0)
        {
            grid.Children.Add(Header(Loc.T(Str.WhatsNewWindowWhatSNew), "tPoseidon", 26));
            var empty = new InkText { Text = Loc.T(Str.WhatsNewWindowThereIsNothingToShow), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 40, 0, 0) };
            Grid.SetRow(empty, 1);
            grid.Children.Add(empty);
            return grid;
        }

        var note = _notes[0];
        grid.Children.Add(Header(Loc.T(Str.WhatsNewWindowWhatSNew), note.Title, 26));
        var page = Reader(NoteBody(note, includeChanges: note.Post is null));
        Grid.SetRow(page, 1);
        grid.Children.Add(page);
        return grid;
    }

    private Grid HistoryPage()
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("236,Auto,*") };
        grid.Children.Add(VersionList());
        var line = new Border { Width = 1.5, Margin = new Thickness(12, 4, 12, 4), Background = Tokens.Brush("#668A6232") };
        Grid.SetColumn(line, 1);
        grid.Children.Add(line);
        var right = new Grid { RowDefinitions = new RowDefinitions("Auto,*") };
        Grid.SetColumn(right, 2);
        grid.Children.Add(right);
        if (_notes.Count == 0)
        {
            right.Children.Add(Header(Loc.T(Str.WhatsNewWindowChangelogHistory), "tPoseidon", 22));
            return grid;
        }

        var note = _notes[Math.Clamp(_selected, 0, _notes.Count - 1)];
        right.Children.Add(Header(Loc.T(Str.WhatsNewWindowChangelogHistory), note.Title, 22));
        var page = Reader(NoteBody(note, includeChanges: true));
        Grid.SetRow(page, 1);
        right.Children.Add(page);
        return grid;
    }

    private Grid VersionList()
    {
        var list = new StackPanel { Spacing = 3 };
        for (var i = 0; i < _notes.Count; i++)
        {
            list.Children.Add(VersionRow(_notes[i], i));
        }

        var grid = new Grid { RowDefinitions = new RowDefinitions("Auto,*") };
        var head = new StackPanel { Spacing = 6, Margin = new Thickness(0, 0, 0, 10) };
        head.Children.Add(Caption(Loc.T(Str.WhatsNewWindowVersions)));
        head.Children.Add(new Flourish { HorizontalAlignment = HorizontalAlignment.Center, Width = 190 });
        grid.Children.Add(head);
        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = list, Padding = new Thickness(0, 0, 8, 0), OpacityMask = EdgeFade() };
        Grid.SetRow(scroll, 1);
        grid.Children.Add(scroll);
        return grid;
    }

    private Grid VersionRow(ReleaseNote note, int index)
    {
        var selected = index == _selected;
        var label = new StackPanel { Spacing = 1, Margin = new Thickness(14, 7, 8, 8) };
        label.Children.Add(new TextBlock { Text = note.Version, FontFamily = InkPalette.Heading, FontWeight = FontWeight.Bold, FontSize = 14, TextTrimming = TextTrimming.CharacterEllipsis });
        label.Children.Add(new TextBlock { Text = note.Post is null ? Loc.T(Str.WhatsNewWindowChangelog) : note.Title, FontStyle = FontStyle.Italic, FontSize = 13, Foreground = InkPalette.Caption, TextTrimming = TextTrimming.CharacterEllipsis });
        var button = new Button
        {
            Content = label,
            Padding = new Thickness(0),
            MinHeight = 0,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
        };
        button.Classes.Add("leaf");
        button.Click += (_, _) => Select(index);
        var ribbon = new Border { Width = 6, HorizontalAlignment = HorizontalAlignment.Left, Background = InkPalette.Wax, IsVisible = selected, CornerRadius = new CornerRadius(0, 0, 3, 3), Margin = new Thickness(0, 0, 0, 4) };
        var row = new Grid { Background = selected ? Tokens.Brush("#66E0C68C") : Brushes.Transparent };
        row.Children.Add(button);
        row.Children.Add(ribbon);
        return row;
    }

    private StackPanel NoteBody(ReleaseNote note, bool includeChanges)
    {
        var stack = new StackPanel();
        if (note.Post is { } post)
        {
            stack.Children.Add(InkMarkdown.Build(MarkdownDocument.Parse(post), _openLink, skipTitle: true));
        }

        if (includeChanges && note.Changes is { Length: > 0 } changes)
        {
            if (note.Post is not null)
            {
                stack.Children.Add(Divider());
            }

            var heading = new InkText { Text = Loc.T(Str.WhatsNewWindowChangelog), FontFamily = InkPalette.Heading, FontWeight = FontWeight.Bold, FontSize = 18, Foreground = InkPalette.Title, Margin = new Thickness(0, 4, 0, 6) };
            stack.Children.Add(heading);
            stack.Children.Add(InkMarkdown.Build(MarkdownDocument.Parse(changes), _openLink));
        }

        return stack;
    }

    private static ScrollViewer Reader(Control content) =>
        new()
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = new Border { Child = content, Padding = new Thickness(2, 6, 14, 44) },
            OpacityMask = EdgeFade(),
        };

    private static LinearGradientBrush EdgeFade() =>
        new()
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops = [new GradientStop(Color.Parse("#00000000"), 0), new GradientStop(Color.Parse("#FF000000"), 0.035), new GradientStop(Color.Parse("#FF000000"), 0.9), new GradientStop(Color.Parse("#CC000000"), 0.945), new GradientStop(Color.Parse("#00000000"), 1)],
        };

    private void LaunchLink(Uri target)
    {
        if (TopLevel.GetTopLevel(this)?.Launcher is { } launcher)
        {
            _ = launcher.LaunchUriAsync(target);
        }
    }

    private void OnDragStart(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            BeginMoveDrag(e);
        }
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            RequestClose();
        }
    }

    private void OnClosingRequested(object? sender, WindowClosingEventArgs e)
    {
        if (_closeAnimated || e.CloseReason != WindowCloseReason.WindowClosing)
        {
            return;
        }

        e.Cancel = true;
        RequestClose();
    }
}
