using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace tPoseidon.Panel;

public interface IPageLifecycle
{
    Task ShownAsync();
}

public sealed class GroupWindow : GameWindow, ILocalized
{
    private readonly PanelTools _tools;
    private const double ResultsHeight = 120;

    private readonly List<(PanelPage Spec, ToggleButton Button)> _entries = [];
    private readonly Dictionary<string, Control> _built = [];
    private readonly ContentControl _page = new();
    private readonly ContentControl _player = new() { Margin = new Thickness(16, 8, 16, 2), IsVisible = false };
    private readonly TextBox _search = GmKit.Box(Loc.T(Str.GroupWindowFindAFunction));
    private readonly StackPanel _pages = new() { Spacing = 2 };
    private readonly StackPanel _matches = new() { Spacing = 2, IsVisible = false };
    private readonly TextBlock _title = new() { FontSize = 15, FontWeight = FontWeight.SemiBold };
    private readonly TextBlock _hint = new() { Foreground = Tokens.TextSecondary, TextWrapping = TextWrapping.Wrap };
    private readonly Banner _notice = new() { Margin = new Thickness(0, 0, 0, 8) };
    private readonly GmLinkLine? _link;
    private ScrollViewer _scroll = null!;
    private readonly GmResultsPane? _results;
    private readonly Border _gmBar = new();
    private readonly Grid _body = new();
    private readonly List<IDisposable> _owned = [];
    private PageFactory? _factory;
    private string _current = string.Empty;

    public GroupWindow(PanelTools tools, PanelGroup group, string? start = null)
    {
        _tools = tools ?? throw new ArgumentNullException(nameof(tools));
        Group = group;
        var specs = PanelPages.For(group);
        if (group == PanelGroup.Tools)
        {
            specs = [start is null ? specs[0] : PanelPages.Find(group, start)];
        }

        Title = Loc.F(Str.GroupWindowTposeidon, group == PanelGroup.Tools ? specs[0].Title : PanelPages.Title(group));
        Width = group == PanelGroup.Gm ? 1120 : group == PanelGroup.Tools ? 1080 : 1040;
        Height = group == PanelGroup.Gm ? 850 : group == PanelGroup.Tools ? 780 : 720;
        MinWidth = group == PanelGroup.Tools ? 760 : 940;
        MinHeight = 520;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Icon = PanelAssets.WindowIcon();

        foreach (var spec in specs)
        {
            var button = new ToggleButton { Content = new TextBlock { Text = spec.Title, TextTrimming = TextTrimming.CharacterEllipsis }, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left, Height = GameSkin.ControlHeight + 4, MinHeight = 0, Padding = new Thickness(10, 0), VerticalContentAlignment = VerticalAlignment.Center };
            button.Classes.Add("chip");
            ToolTip.SetTip(button, spec.Title);
            var key = spec.Key;
            button.Click += (_, _) => LastShown = ShowAsync(key);
            _entries.Add((spec, button));
        }

        if (PanelPages.UsesGm(group))
        {
            _link = new GmLinkLine(_tools.Gm, _tools.ConnectGm);
            _results = new GmResultsPane(_tools.Gm);
            _tools.GmChanged += OnGmChanged;
        }

        Content = BuildLayout();
        var first = start is not null && specs.Any(page => page.Key == start) ? start : specs[0].Key;
        Opened += async (_, _) => await ShowAsync(first).ConfigureAwait(true);
        Closed += (_, _) =>
        {
            _tools.GmChanged -= OnGmChanged;
            foreach (var owned in _owned)
            {
                owned.Dispose();
            }
        };
        Activated += (_, _) =>
        {
            Motion.Shared.SetFocused(true);
            if (_page.Content is LifecycleHost host)
            {
                host.Returned();
            }
        };
        Deactivated += (_, _) => Motion.Shared.SetFocused(false);
    }

    public IEnumerable<Visual> LocalizedRoots => _built.Values;

    public PanelGroup Group { get; }

    public PanelTools Tools => _tools;

    public string Current => _current;

    public Task LastShown { get; private set; } = Task.CompletedTask;

    public ToggleButton PageButton(string key) => _entries.Single(entry => entry.Spec.Key == key).Button;

    public Banner Notice => _notice;

    public GmLinkLine? Link => _link;

    public GmResultsPane? Results => _results;

    public IReadOnlyList<string> PageKeys => _entries.Select(entry => entry.Spec.Key).ToList();

    public IReadOnlyList<string> PageTitles => _entries.Select(entry => entry.Spec.Title).ToList();

    public Control? BuiltPage(string key) => _built.GetValueOrDefault(key);

    public Control ShownPage => _page.Content as Control ?? throw new InvalidOperationException("No page is shown yet.");

    public bool GmBarVisible => _gmBar.IsVisible;

    public void Own(IDisposable disposable) => _owned.Add(disposable);

    public async Task ShowAsync(string key)
    {
        var spec = PanelPages.Find(Group, key);
        _factory ??= new PageFactory(_tools, this);
        _current = key;
        foreach (var (entrySpec, button) in _entries)
        {
            button.IsChecked = entrySpec.Key == key;
        }

        _title.Text = spec.Title;
        _hint.Text = spec.Hint;
        _notice.Hide();
        var control = Page(spec);
        _page.Content = control;
        var usesPlayer = spec.UsesPlayer && control is GmTabs;
        if (usesPlayer)
        {
            _player.Content ??= _factory.PlayerBar;
        }

        _player.IsVisible = usesPlayer;
        var gm = spec.NeedsGm && _link is not null;
        _gmBar.IsVisible = gm;
        if (_results is not null)
        {
            _results.IsVisible = gm;
            _body.RowDefinitions[2].Height = gm ? new GridLength(ResultsHeight) : new GridLength(0);
            _body.RowDefinitions[1].Height = gm ? new GridLength(4) : new GridLength(0);
        }

        if (control is IPageLifecycle lifecycle)
        {
            await lifecycle.ShownAsync().ConfigureAwait(true);
        }
    }

    public ScrollViewer PageScroll => _scroll;

    public TextBox SearchBox => _search;

    public IReadOnlyList<Button> Matches => _matches.Children.OfType<Button>().ToList();

    public GmPlayerBar? PlayerBar => _player.Content as GmPlayerBar;

    public Task ShowFunctionAsync(string key, string tab)
    {
        _search.Text = string.Empty;
        var shown = ShowAsync(key);
        if (_built.GetValueOrDefault(key) is GmTabs tabs)
        {
            tabs.Show(tab);
        }

        return shown;
    }

    private Control Page(PanelPage spec)
    {
        _factory ??= new PageFactory(_tools, this);
        if (!_built.TryGetValue(spec.Key, out var control))
        {
            control = _factory.Build(spec);
            if (!spec.NeedsSetup || _tools.Host.Settings is not null)
            {
                _built[spec.Key] = control;
            }
        }

        return control;
    }

    private void Search()
    {
        var text = (_search.Text ?? string.Empty).Trim();
        _matches.Children.Clear();
        _pages.IsVisible = text.Length == 0;
        _matches.IsVisible = text.Length > 0;
        if (text.Length == 0)
        {
            return;
        }

        bool Has(string value) => value.Contains(text, StringComparison.CurrentCultureIgnoreCase);
        var hits = _entries
            .Where(entry => Page(entry.Spec) is GmTabs)
            .SelectMany(entry => ((GmTabs)Page(entry.Spec)).Tabs.Select(tab => (entry.Spec, tab.Title, Rank: Has(tab.Title) ? 0 : tab.Actions.Any(Has) ? 1 : Has(entry.Spec.Title) ? 2 : 3)))
            .Where(hit => hit.Rank < 3)
            .OrderBy(hit => hit.Rank)
            .ToList();
        if (hits.Count == 0)
        {
            _matches.Children.Add(new TextBlock { Text = Loc.T(Str.GroupWindowNothingMatches), Foreground = Tokens.TextMuted, Margin = new Thickness(6, 4) });
        }

        foreach (var hit in hits)
        {
            var content = new StackPanel { Spacing = 0, Margin = new Thickness(0, 3) };
            content.Children.Add(new TextBlock { Text = hit.Title, TextTrimming = TextTrimming.CharacterEllipsis });
            content.Children.Add(new TextBlock { Text = hit.Spec.Title, FontSize = Tokens.FontSizeCaption, Foreground = Tokens.TextMuted, TextTrimming = TextTrimming.CharacterEllipsis });
            var button = new Button { Content = content, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left, MinHeight = 0, Padding = new Thickness(10, 0) };
            button.Classes.Add("flat");
            button.Click += (_, _) => LastShown = ShowFunctionAsync(hit.Spec.Key, hit.Title);
            _matches.Children.Add(button);
        }
    }

    private void OnGmChanged() => Dispatcher.UIThread.Post(() =>
    {
        _link?.Refresh();
        _results?.Refresh();
    });

    private Grid BuildLayout()
    {
        var nav = new StackPanel { Spacing = 2, Margin = new Thickness(10, 12) };
        nav.Children.Add(new TextBlock { Text = PanelPages.Title(Group), FontSize = 14, FontWeight = FontWeight.SemiBold, Margin = new Thickness(4, 0, 0, 8) });
        if (Group == PanelGroup.Gm)
        {
            _search.Margin = new Thickness(0, 0, 0, 8);
            _search.TextChanged += (_, _) => Search();
            _search.KeyDown += (_, e) =>
            {
                if (e.Key == Key.Enter && Matches is [var first, ..])
                {
                    first.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                }
                else if (e.Key == Key.Escape)
                {
                    _search.Text = string.Empty;
                }
            };
            nav.Children.Add(_search);
        }

        foreach (var (_, button) in _entries)
        {
            _pages.Children.Add(button);
        }

        nav.Children.Add(_pages);
        nav.Children.Add(_matches);
        nav.Children.Add(new TextBlock { Text = PanelPages.Hint(Group), FontSize = Tokens.FontSizeCaption, Foreground = Tokens.TextMuted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4, 14, 4, 0) });

        _page.Margin = new Thickness(16, 6, 16, 16);
        var head = new StackPanel { Margin = new Thickness(16, 12, 16, 0), Spacing = 2 };
        _title.IsVisible = Group != PanelGroup.Tools;
        head.Children.Add(_title);
        head.Children.Add(_hint);
        head.Children.Add(_notice);

        _body.RowDefinitions = new RowDefinitions(_results is null ? "*" : $"*,4,{ResultsHeight}");
        var scroll = _scroll = new ScrollViewer { Content = new StackPanel { Children = { head, _player, _page } } };
        _body.Children.Add(scroll);
        if (_results is not null)
        {
            var splitter = new GridSplitter { Background = Tokens.BorderSubtle, ResizeDirection = GridResizeDirection.Rows };
            Grid.SetRow(splitter, 1);
            _body.Children.Add(splitter);
            Grid.SetRow(_results, 2);
            _body.Children.Add(_results);
        }

        var right = new DockPanel();
        if (_link is not null)
        {
            _gmBar.Background = Tokens.Surface1;
            _gmBar.BorderBrush = Tokens.BorderSubtle;
            _gmBar.BorderThickness = new Thickness(0, 1, 0, 0);
            _gmBar.Height = Tokens.StatusBarHeight;
            _gmBar.Padding = new Thickness(12, 0);
            _gmBar.Child = _link;
            DockPanel.SetDock(_gmBar, Dock.Bottom);
            right.Children.Add(_gmBar);
        }

        right.Children.Add(_body);

        var grid = new Grid();
        if (Group == PanelGroup.Tools)
        {
            grid.Children.Add(right);
            return grid;
        }

        grid.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(190)));
        grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        Grid.SetColumn(right, 1);
        grid.Children.Add(new Border { Background = Tokens.Surface1, BorderBrush = Tokens.BorderSubtle, BorderThickness = new Thickness(0, 0, 1, 0), Child = nav });
        grid.Children.Add(right);
        return grid;
    }
}
