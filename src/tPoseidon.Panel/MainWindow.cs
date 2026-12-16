using System.Diagnostics;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.TextFormatting;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using tPoseidon.Hosting;
using tPoseidon.LauncherKit;
using tPoseidon.Hosting.Processes;
using tPoseidon.Hosting.Servers;

namespace tPoseidon.Panel;

public sealed class MainWindow : GameWindow
{
    private const int OffscreenFloor = -30000;
    public const string ColumnLayout = "30,96,52,*,104,64,92";
    private static readonly TimeSpan ToastLength = TimeSpan.FromSeconds(7);

    private readonly Motion _motion = Motion.Shared;
    private readonly PanelHost _host;
    private readonly PanelPreferences _preferences;
    private readonly List<ServiceRow> _rows = [];
    private readonly StackPanel _rowStack = new();
    private readonly ResourceMeter _meter = new();
    private readonly TextBlock _summary = Tokens.Caption();
    private readonly TextBlock _readout = Tokens.Caption();
    private readonly TextBlock _statusLeft = Tokens.Caption();
    private readonly TextBlock[] _activity = Enumerable.Range(0, 4).Select(_ => new TextBlock { FontFamily = Tokens.MonoFont, FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis }).ToArray();
    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly Banner _toast = new() { Margin = new Thickness(12), VerticalAlignment = VerticalAlignment.Bottom, MaxWidth = 560 };
    private readonly Button _client = Tokens.ToolbarButton(Glyph.Client, Loc.T(Str.BubbleModelPlay), Loc.T(Str.BubbleModelLaunchTheGameClient));
    private readonly Button _playArrow = PlayArrow();
    private readonly Button _gmLink = new();
    private readonly Dictionary<PanelGroup, Button> _groupButtons = [];
    private const double BubbleIconSize = 12;
    private const double TitleRoom = 180;
    private const double WidestTitleRoom = 280;
    private const double EmblemRoom = 52;
    private readonly List<TextBlock> _toolbarLabels = [];
    private Button _languageButton = null!;
    private StackPanel _toolbar = new();
    private Grid _headerRow = new();
    private const double BubbleIconRim = 1.5;
    private readonly List<Control> _bubbleCovered = [];
    private IDisposable? _toastTimer;
    private bool _held;
    private bool _setupOpen;
    private PixelPoint? _restOrigin;
    private Size _restSize;
    private bool _begun;
    private Image? _emblem;

    public MainWindow(PanelHost host, PanelPreferences preferences)
    {
        _host = host;
        _preferences = preferences;
        Tools = new PanelTools(host, this, OpenSetup);
        Title = Loc.T(Str.MainWindowTposeidonControlPanel);
        Width = IntroLayout.MainWidth;
        Height = IntroLayout.MainHeight;
        MinWidth = 640;
        MinHeight = 440;
        FontFamily = Tokens.UiFont;
        FontSize = Tokens.FontSizeBody;
        Foreground = Tokens.TextPrimary;
        Background = Tokens.Surface0;
        UseLayoutRounding = true;
        Icon = PanelAssets.WindowIcon();
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Opacity = 0;
        Transitions = [new DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(320) }];

        var root = new Grid { RowDefinitions = new RowDefinitions($"{Tokens.HeaderHeight},Auto,*,Auto,{Tokens.StatusBarHeight}") };
        root.Children.Add(BuildHeader());
        var columns = BuildColumnHeader();
        Grid.SetRow(columns, 1);
        root.Children.Add(columns);
        var list = BuildList();
        Grid.SetRow(list, 2);
        root.Children.Add(list);
        var activity = BuildActivity();
        Grid.SetRow(activity, 3);
        root.Children.Add(activity);
        var status = BuildStatusBar();
        Grid.SetRow(status, 4);
        root.Children.Add(status);
        Content = root;
        ApplyBubbleMode();

        _host.ServicesRebuilt += RebuildRows;
        _host.ServicesRebuilt += ShowPlayAccount;
        _host.PlayAccountChanged += ShowPlayAccount;
        _host.ServiceChanged += OnServiceChanged;
        _host.Notice += ShowToast;
        LogHub.Added += _ => RefreshActivity();

        Activated += (_, _) => _motion.SetFocused(true);
        Deactivated += (_, _) => _motion.SetFocused(false);
        _clock.Tick += (_, _) => OnClock();
        _clock.Start();
        Opened += (_, _) => OnOpened();
        PositionChanged += (_, _) => RememberRestBox();
        RebuildRows();
        OnClock();
    }

    public event Action? FirstShown;

    public event Action? BubbleModeChanged;

    public PanelTools Tools { get; }

    public PanelFlight? Flight { get; set; }

    public PanelPreferences Preferences => _preferences;

    public bool SetupOpen => _setupOpen;

    public (PixelPoint Origin, Size Size)? RestBox => _restOrigin is { } origin ? (origin, _restSize) : null;

    public void Reveal()
    {
        if (!IsVisible)
        {
            Show();
        }

        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }

        Activate();
    }

    public void Exit() => Close();

    public void ReplayIntro()
    {
        var replay = new IntroWindow(_ => { });
        replay.Bind(this, false);
        replay.PlaceOverScreenCenter();
        replay.Show();
        replay.Aim();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == WindowStateProperty)
        {
            var minimized = WindowState == WindowState.Minimized;
            _motion.SetMinimized(minimized);
            if (minimized && _preferences.BubbleEnabled)
            {
                Dispatcher.UIThread.Post(() => Flight?.Enter());
            }
            else if (!minimized && change.OldValue is WindowState.Minimized)
            {
                Flight?.Leave();
            }
        }
        else if (change.Property == BoundsProperty)
        {
            RememberRestBox();
        }
    }

    private void RememberRestBox()
    {
        if (WindowState != WindowState.Normal || !IsVisible || Bounds.Width <= 0)
        {
            return;
        }

        var origin = this.PointToScreen(new Point(0, 0));
        if (origin.X < OffscreenFloor || origin.Y < OffscreenFloor)
        {
            return;
        }

        _restOrigin = origin;
        _restSize = Bounds.Size;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key == Key.L && e.KeyModifiers == KeyModifiers.Control)
        {
            LogWindow.Toggle();
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        _clock.Stop();
        Tools.Dispose();
        _host.End();
    }

    public WhatsNewWindow OpenWhatsNew(WhatsNewMode mode = WhatsNewMode.Latest) => Tools.OpenWhatsNew(mode, _motion);

    public bool ShowWhatsNewIfDue()
    {
        var notes = WhatsNewFiles.Load(_host.Paths.Root);
        if (!WhatsNewTrigger.Settle(_preferences, ServerStartup.CurrentVersion, _host.IsSetUp, notes.Count))
        {
            return false;
        }

        OpenWhatsNew();
        return true;
    }

    public void OpenSetup()
    {
        Reveal();
        var window = new SetupWindow(_host.Paths);
        window.Completed += start =>
        {
            _host.Reload();
            if (start)
            {
                _ = Tools.StartAllAsync();
            }
        };
        _setupOpen = true;
        window.Closed += (_, _) => _setupOpen = false;
        window.Show(this);
    }

    private Border BuildHeader()
    {
        var header = new Avalonia.Controls.Panel { Background = Tokens.Surface1 };

        var startAll = Tokens.IconButton(Glyph.Play, Loc.T(Str.BubbleModelStartAllServersOneBy), Tokens.Success);
        startAll.Click += async (_, _) => await Tools.StartAllAsync().ConfigureAwait(true);
        var stopAll = Tokens.IconButton(Glyph.Stop, Loc.T(Str.BubbleModelStopAllServersPostgresKeeps), Tokens.Danger);
        stopAll.Click += async (_, _) => await _host.StopAllAsync().ConfigureAwait(true);
        var restartAll = Tokens.IconButton(Glyph.Restart, Loc.T(Str.BubbleModelStopAndStartAllServers));
        restartAll.Click += async (_, _) => await _host.RestartAllAsync().ConfigureAwait(true);
        _client.Click += async (_, _) => await _host.LaunchClientAsync().ConfigureAwait(true);
        _playArrow.Classes.Add("flat");
        _playArrow.Click += async (_, _) => await OpenPlayMenuAsync().ConfigureAwait(true);
        ShowPlayAccount();

        var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Spacing = 4 };
        right.Children.Add(startAll);
        right.Children.Add(stopAll);
        right.Children.Add(restartAll);
        right.Children.Add(new Border { Width = 1, Height = 16, Margin = new Thickness(4, 0), Background = Tokens.BorderSubtle });
        var play = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 0 };
        play.Children.Add(_client);
        play.Children.Add(_playArrow);
        right.Children.Add(play);
        right.Children.Add(new Border { Width = 1, Height = 16, Margin = new Thickness(4, 0), Background = Tokens.BorderSubtle });
        var labelled = new List<ContentControl>();
        foreach (var group in Enum.GetValues<PanelGroup>())
        {
            var button = Tokens.ToolbarButton(PanelPages.Glyph(group), PanelPages.Title(group), PanelPages.Hint(group));
            var target = group;
            if (group == PanelGroup.Tools)
            {
                var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
                var content = (StackPanel)button.Content!;
                button.Content = null;
                line.Children.Add(content);
                line.Children.Add(Chevron());
                button.Content = line;
                button.Click += (_, _) => (ToolsMenu = Tools.BuildToolsMenu()).Open(button);
            }
            else
            {
                button.Click += (_, _) => Tools.OpenGroup(target);
            }

            _groupButtons[group] = button;
            right.Children.Add(button);
            labelled.Add(button);
        }

        _languageButton = Tokens.ToolbarButton(Glyph.Language, LanguageShort, Loc.T(Str.MiscPagesLanguage));
        Loc.Changed += ShowLanguage;
        Closed += (_, _) => Loc.Changed -= ShowLanguage;
        _languageButton.Click += (_, _) => BuildLanguageMenu().Open(_languageButton);
        right.Children.Add(_languageButton);
        _toolbar = right;
        foreach (var item in labelled)
        {
            if (item.Content is StackPanel content)
            {
                _toolbarLabels.AddRange(content.Children.OfType<StackPanel>().SelectMany(inner => inner.Children.OfType<TextBlock>()));
                _toolbarLabels.AddRange(content.Children.OfType<TextBlock>());
            }
        }

        var emblem = _emblem = new Image
        {
            Source = new Bitmap(AssetLoader.Open(PanelAssets.Uri("emblem-48.png"))),
            Width = 30,
            Height = 30,
            Margin = new Thickness(0, 0, 10, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        _summary.FontSize = Tokens.FontSizeCaption;
        _summary.TextTrimming = TextTrimming.CharacterEllipsis;
        _summary.TextWrapping = TextWrapping.NoWrap;
        var titles = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 0 };
        var titleRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        titleRow.Children.Add(new TextBlock { Text = Loc.T(Str.AskWindowTposeidon), FontWeight = FontWeight.SemiBold, FontSize = 14 });
        titleRow.Children.Add(new Border
        {
            Background = Tokens.AccentSoft,
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(6, 1),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock { Text = Loc.T(Str.MainWindowOriginal), FontSize = 10, FontWeight = FontWeight.SemiBold, Foreground = Tokens.TextPrimary },
        });
        titles.Children.Add(titleRow);
        titles.Children.Add(_summary);
        var left = new DockPanel { LastChildFill = true, ClipToBounds = true };
        DockPanel.SetDock(emblem, Dock.Left);
        left.Children.Add(emblem);
        left.Children.Add(titles);

        var row = _headerRow = new Grid { Margin = new Thickness(10, 0), ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        Grid.SetColumn(right, 1);
        row.Children.Add(left);
        row.Children.Add(right);
        row.SizeChanged += (_, _) => FitToolbar();
        header.Children.Add(row);
        return new Border { BorderBrush = Tokens.BorderSubtle, BorderThickness = new Thickness(0, 0, 0, 1), Child = header };
    }

    private static Border BuildColumnHeader()
    {
        var grid = new Grid { Margin = new Thickness(12, 0, 8, 0), Height = 24, ColumnDefinitions = new ColumnDefinitions(ColumnLayout) };
        string[] labels = ["", Loc.T(Str.MainWindowService), Loc.T(Str.MainWindowPort), Loc.T(Str.MainWindowStatus), "CPU", Loc.T(Str.MainWindowMemory), ""];
        for (var i = 0; i < labels.Length; i++)
        {
            var text = Tokens.Caption(labels[i]);
            text.FontWeight = FontWeight.SemiBold;
            text.Foreground = Tokens.TextMuted;
            Grid.SetColumn(text, i);
            grid.Children.Add(text);
        }

        return new Border { Background = Tokens.Surface1, BorderBrush = Tokens.BorderSubtle, BorderThickness = new Thickness(0, 0, 0, 1), Child = grid };
    }

    private Avalonia.Controls.Panel BuildList()
    {
        var area = new Avalonia.Controls.Panel();
        area.Children.Add(new ScrollViewer { Content = _rowStack, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto });
        _toast.PointerPressed += (_, _) => _toast.Hide();
        area.Children.Add(_toast);
        area.Children.Add(new UpdateStrip(_host.Updater, _host, this));
        _host.Updater.ExitRequested += Exit;
        return area;
    }

    private static Button StripButton(string text, string tip)
    {
        var button = new Button { Content = text, FontSize = Tokens.FontSizeCaption, Padding = new Thickness(8, 0), Height = 20, MinHeight = 0, VerticalContentAlignment = VerticalAlignment.Center };
        button.Classes.Add("secondary");
        ToolTip.SetTip(button, tip);
        return button;
    }

    public IReadOnlyList<Button> StripButtons => _stripButtons;

    private Button[] _stripButtons = [];

    private Border BuildActivity()
    {
        var title = Tokens.Caption(Loc.T(Str.MainWindowRecentActivity));
        title.FontWeight = FontWeight.SemiBold;
        title.Foreground = Tokens.OnNavyPanel;
        var logs = StripButton(Loc.T(Str.MainWindowLogs), Loc.T(Str.MainWindowShowOrHideTheLog));
        logs.Click += (_, _) => LogWindow.Toggle();
        var backup = StripButton(Loc.T(Str.MainWindowBackUp), Loc.T(Str.BubbleModelBackUpTheDatabase));
        backup.Click += async (_, _) => await _host.BackupAsync().ConfigureAwait(true);
        var folder = StripButton(Loc.T(Str.MainWindowDataFolder), Loc.T(Str.MainWindowOpenTheDataFolder));
        folder.Click += async (_, _) => await Tools.OpenDataFolderAsync().ConfigureAwait(true);
        _bubbleCovered.AddRange([logs, backup]);
        _stripButtons = [logs, backup, folder];
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        buttons.Children.Add(logs);
        buttons.Children.Add(backup);
        buttons.Children.Add(folder);
        DockPanel.SetDock(buttons, Dock.Right);
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 2) };
        head.Children.Add(buttons);
        head.Children.Add(title);
        var stack = new StackPanel { Spacing = 1 };
        stack.Children.Add(head);
        foreach (var line in _activity)
        {
            stack.Children.Add(line);
        }

        return new Border
        {
            Background = Tokens.NavyPanel,
            BorderBrush = Tokens.BorderSubtle,
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(12, 6, 8, 6),
            Child = stack,
        };
    }

    private Border BuildStatusBar()
    {
        DockPanel.SetDock(_readout, Dock.Right);
        _statusLeft.TextTrimming = TextTrimming.CharacterEllipsis;
        _gmLink.Classes.Add("flat");
        _gmLink.FontSize = Tokens.FontSizeCaption;
        _gmLink.Height = 20;
        _gmLink.MinHeight = 0;
        _gmLink.Padding = new Thickness(6, 0);
        _gmLink.VerticalContentAlignment = VerticalAlignment.Center;
        ToolTip.SetTip(_gmLink, Loc.T(Str.MainWindowTheGmLinkPlayersWorld));
        _gmLink.Click += (_, _) => OnGmLinkClicked();
        DockPanel.SetDock(_gmLink, Dock.Right);
        Tools.GmChanged += ShowGmLink;
        ShowGmLink();
        var dock = new DockPanel { LastChildFill = true };
        dock.Children.Add(_readout);
        dock.Children.Add(_gmLink);
        dock.Children.Add(_statusLeft);
        return new Border
        {
            Background = Tokens.Surface1,
            BorderBrush = Tokens.BorderSubtle,
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(12, 0),
            Child = dock,
        };
    }

    public Button GmLinkButton => _gmLink;

    private void ShowGmLink()
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            _gmLink.Content = Tools.GmStatus;
        }
        else
        {
            Dispatcher.UIThread.Post(() => _gmLink.Content = Tools.GmStatus);
        }
    }

    private void OnGmLinkClicked()
    {
        if (Tools.Gm.Link.Connected)
        {
            Tools.Gm.Disconnect();
        }
        else
        {
            Tools.ConnectGm();
        }
    }

    private void ShowPlayAccount()
    {
        var name = _host.PlayAccountName;
        _playArrow.IsVisible = _host.IsSetUp;
        ToolTip.SetTip(_playArrow, name.Length == 0 ? Loc.T(Str.MainWindowNoPlayAccountIsChosen) : Loc.F(Str.MainWindowPlayingAsChangeTheAccount, name));
        FitToolbar();
    }

    private static Avalonia.Controls.Shapes.Path Chevron() => new()
    {
        Data = Geometry.Parse("M2,4 L6,8 L10,4"),
        Stroke = Tokens.TextPrimary,
        StrokeThickness = 1.6,
        StrokeLineCap = PenLineCap.Round,
        StrokeJoin = PenLineJoin.Round,
        Width = 12,
        Height = 12,
        VerticalAlignment = VerticalAlignment.Center,
    };

    private static Button PlayArrow()
    {
        return new Button { Content = Chevron(), Width = 18, Height = 22, MinHeight = 0, MinWidth = 0, Padding = new Thickness(0), HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center };
    }

    private void ApplyBubbleMode()
    {
        foreach (var control in _bubbleCovered)
        {
            control.IsVisible = !_preferences.BubbleEnabled;
        }

        FitToolbar();
    }

    public IReadOnlyList<bool> ToolbarLabelsVisible => _toolbarLabels.Select(label => label.IsVisible).ToList();

    public bool ToolbarLabelsShown => _toolbarLabels.TrueForAll(label => label.IsVisible);

    private void FitToolbar()
    {
        var room = _headerRow.Bounds.Width - Math.Clamp(EmblemRoom + SummaryWidth(), TitleRoom, WidestTitleRoom);
        if (room <= 0)
        {
            return;
        }

        SetToolbarLabels(true);
        MeasureToolbar();
        for (var i = _toolbarLabels.Count - 1; i >= 0 && _toolbar.DesiredSize.Width > room; i--)
        {
            _toolbarLabels[i].IsVisible = false;
            MeasureToolbar();
        }
    }

    private void MeasureToolbar()
    {
        foreach (var label in _toolbarLabels)
        {
            for (Visual? part = label; part is not null && part != _toolbar; part = part.GetVisualParent())
            {
                (part as Layoutable)?.InvalidateMeasure();
            }
        }

        _toolbar.InvalidateMeasure();
        _toolbar.Measure(Size.Infinity);
    }

    private double SummaryWidth()
    {
        using var layout = new TextLayout(_summary.Text ?? string.Empty, new Typeface(_summary.FontFamily, _summary.FontStyle, _summary.FontWeight), _summary.FontSize, _summary.Foreground);
        return layout.WidthIncludingTrailingWhitespace;
    }

    private void SetToolbarLabels(bool shown)
    {
        foreach (var label in _toolbarLabels)
        {
            label.IsVisible = shown;
        }
    }

    public void SetBubble(bool enabled)
    {
        if (_preferences.BubbleEnabled == enabled)
        {
            return;
        }

        _preferences.BubbleEnabled = enabled;
        _preferences.TrySave();
        ApplyBubbleMode();
        BubbleModeChanged?.Invoke();
    }

    private async Task OpenPlayMenuAsync()
    {
        var menu = new ContextMenu();
        var account = new MenuItem { Header = Loc.T(Str.MainWindowPlayAs), IsEnabled = false };
        var language = new MenuItem { Header = Loc.T(Str.MainWindowClientLanguage) };
        language.Click += (_, _) =>
        {
            TranslationRequests.Request(TranslationSections.Language);
            Tools.OpenTool(PanelPages.ToolsTranslation);
        };

        var window = new MenuItem { Header = Loc.T(Str.MainWindowGameWindow) };
        foreach (var item in Tools.BuildDisplayItems())
        {
            window.Items.Add(item);
        }

        menu.Items.Add(account);
        menu.Items.Add(language);
        menu.Items.Add(window);
        PlayMenu = menu;
        menu.Open(_playArrow);
        var names = await _host.ListAccountsAsync().ConfigureAwait(true);
        foreach (var name in names)
        {
            var item = new MenuItem
            {
                Header = name,
                Icon = string.Equals(name, _host.PlayAccountName, StringComparison.Ordinal) ? Tokens.Glyphs(Glyph.Check, 12, Tokens.Accent) : null,
            };
            item.Click += async (_, _) => await _host.ChoosePlayAccountAsync(name).ConfigureAwait(true);
            account.Items.Add(item);
        }

        account.IsEnabled = names.Count > 0;
    }

    public ContextMenu? PlayMenu { get; private set; }

    public ContextMenu? ToolsMenu { get; private set; }

    public Button LanguageButton => _languageButton;

    private static string LanguageShort => Loc.Language[..2].ToUpperInvariant();

    private void ShowLanguage()
    {
        if (_languageButton.Content is StackPanel content && content.Children.OfType<TextBlock>().LastOrDefault() is { } text)
        {
            text.Text = LanguageShort;
        }
    }

    public ContextMenu BuildLanguageMenu()
    {
        var saved = Preferences.Language is { } code && Loc.IsKnown(code) ? Loc.Info(code).Code : null;
        var menu = new ContextMenu();
        foreach (var (label, value) in Loc.Languages.Select(language => (language.NativeName, (string?)language.Code)).Append((Loc.T(Str.MiscPagesLanguageAutomatic), null)))
        {
            var item = new MenuItem { Header = label, Icon = saved == value ? Tokens.Glyphs(Glyph.Check, 12, Tokens.Accent) : null };
            item.Click += (_, _) => SetLanguage(value);
            menu.Items.Add(item);
        }

        return menu;
    }

    public Button PlayArrowButton => _playArrow;

    public Button PlayButton => _client;

    public IReadOnlyDictionary<PanelGroup, Button> GroupButtons => _groupButtons;

    private void RebuildRows()
    {
        _rows.Clear();
        _rowStack.Children.Clear();
        foreach (var service in _host.Services)
        {
            var row = new ServiceRow(service, _host, _motion, name => LogWindow.Open(name));
            _rows.Add(row);
            _rowStack.Children.Add(row);
        }

        LogWindow.Sources = [Loc.T(Str.LogWindowAll), .. _host.Services.Select(service => service.Name), LogHub.PanelSource];
        _client.IsEnabled = _host.IsSetUp;
        OnRowsChanged();
    }

    private void OnServiceChanged(ServiceModel service, ServiceTransition transition)
    {
        if (_rows.FirstOrDefault(row => row.Service == service) is { } row)
        {
            row.Refresh(transition);
        }

        OnRowsChanged();
    }

    private void OnRowsChanged()
    {
        var services = _host.Services;
        var running = services.Count(service => service.Status == ServerStatus.Running);
        var crashed = services.FirstOrDefault(service => service.Status == ServerStatus.Crashed);
        var state = !_host.IsSetUp ? Loc.T(Str.BubbleWindowNotSetUpYet)
            : crashed is not null ? $"{crashed.Name} {(crashed.IsDatabase ? Loc.T(Str.MainWindowIsNotReachable) : Loc.T(Str.MainWindowCrashed))}"
            : running == services.Count ? Loc.F(Str.MainWindowAllServicesUp, services.Count)
            : running == 0 ? Loc.T(Str.MainWindowAllServicesStopped)
            : Loc.F(Str.MainWindowOfServicesUp, running, services.Count);
        var summary = $"v{ServerStartup.CurrentVersion}  ·  {state}";
        var changed = summary != _summary.Text;
        _summary.Text = summary;
        _summary.Foreground = crashed is not null ? Tokens.Danger : running == services.Count ? Tokens.Success : Tokens.TextSecondary;
        _statusLeft.Text = Loc.F(Str.MainWindowOfRunningDataFolder, running, services.Count, ShortPath(_host.Paths.Root));
        if (changed)
        {
            FitToolbar();
        }
    }

    private void OnClock()
    {
        var sample = _meter.Sample();
        _readout.Text = Loc.F(Str.MainWindowCpuRamMb, sample.CpuMachinePercent, sample.WorkingSetMb);
    }

    private void RefreshActivity()
    {
        var lines = LogHub.Lines;
        for (var i = 0; i < _activity.Length; i++)
        {
            var index = lines.Count - _activity.Length + i;
            var box = _activity[i];
            if (index < 0)
            {
                box.Text = "";
                continue;
            }

            var line = lines[index];
            box.Text = $"{line.Time:HH:mm:ss}  {line.Server,-9}{LogHub.HidePaths(line.Message)}";
            box.Foreground = line.Level switch { LogLevel.Error => Tokens.NavyError, LogLevel.Warn => Tokens.NavyWarn, _ => Tokens.NavyInfo };
        }
    }

    private void ShowToast(PanelNotice notice)
    {
        _toast.Show(notice.Kind, notice.Title, notice.Detail);
        _toastTimer?.Dispose();
        _toastTimer = DispatcherTimer.RunOnce(_toast.Hide, ToastLength);
    }

    public void SetShowWhatsNew(bool show)
    {
        _preferences.ShowWhatsNew = show;
        _preferences.TrySave();
    }

    public void SetLanguage(string? code)
    {
        _preferences.Language = code;
        _preferences.TrySave();
        Loc.SetLanguage(Loc.Resolve(code));
    }

    public void SetReduced(bool reduced)
    {
        _motion.SetReduced(reduced);
        _preferences.ReduceAnimations = reduced;
        _preferences.TrySave();
    }

    private static string ShortPath(string path)
    {
        var parts = path.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length <= 2)
        {
            return path;
        }

        var root = Path.GetPathRoot(path) ?? "";
        return $"{root.TrimEnd(Path.DirectorySeparatorChar)}{Path.DirectorySeparatorChar}...{Path.DirectorySeparatorChar}{parts[^1]}";
    }

    public void Hold()
    {
        _held = true;
        ShowInTaskbar = false;
        if (_emblem is not null)
        {
            _emblem.Opacity = 0;
        }

        if (Content is Control root)
        {
            root.IsHitTestVisible = false;
        }
    }

    public void Release()
    {
        if (!_held)
        {
            return;
        }

        _held = false;
        _ = Cloak(false);
        ShowInTaskbar = true;
        if (Content is Control root)
        {
            root.IsHitTestVisible = true;
        }

        if (IsVisible)
        {
            Begin();
        }
    }

    public void SetEmblemVisible(bool visible)
    {
        if (_emblem is not null)
        {
            _emblem.Opacity = visible ? 1 : 0;
        }
    }

    public (double X, double Y, double Size)? EmblemScreenBox()
    {
        if (_emblem is null || TopLevel.GetTopLevel(_emblem) is not { } top || _emblem.Bounds.Width <= 0)
        {
            return null;
        }

        var topLeft = _emblem.TranslatePoint(new Point(0, 0), top);
        var bottomRight = _emblem.TranslatePoint(new Point(_emblem.Bounds.Width, _emblem.Bounds.Height), top);
        if (topLeft is null || bottomRight is null)
        {
            return null;
        }

        var a = top.PointToScreen(topLeft.Value);
        var b = top.PointToScreen(bottomRight.Value);
        return ((a.X + b.X) / 2.0, (a.Y + b.Y) / 2.0, b.X - a.X);
    }

    internal bool Cloak(bool on) =>
        OperatingSystem.IsWindows() && TryGetPlatformHandle() is { } handle && NativeWindows.Cloak(handle.Handle, on);

    private void OnOpened()
    {
        if (_held)
        {
            _ = Cloak(true);
            return;
        }

        Begin();
    }

    private void Begin()
    {
        Opacity = 1;
        if (_begun)
        {
            return;
        }

        _begun = true;
        _host.Begin();
        FirstShown?.Invoke();
    }
}

public sealed record MeterSample(double CpuMachinePercent, double CpuCorePercent, double WorkingSetMb, double PrivateMb);

public sealed class ResourceMeter
{
    private readonly Process _process = Process.GetCurrentProcess();
    private TimeSpan _lastCpu;
    private long _lastStamp;

    public MeterSample Sample()
    {
        var memory = ProcessMemory.Of(_process);
        var cpu = _process.TotalProcessorTime;
        var stamp = Stopwatch.GetTimestamp();
        var elapsed = _lastStamp == 0 ? 0 : (stamp - _lastStamp) / (double)Stopwatch.Frequency;
        var core = elapsed > 0 ? (cpu - _lastCpu).TotalSeconds / elapsed * 100 : 0;
        _lastCpu = cpu;
        _lastStamp = stamp;
        return new MeterSample(core / Environment.ProcessorCount, core, memory.WorkingSet / 1048576.0, memory.Private / 1048576.0);
    }
}

public sealed class ServiceRow : Border
{
    private const double CpuBarWidth = 80;
    private const double CpuBarFull = 25;

    private readonly StatusGem _gem;
    private readonly TextBlock _state = Tokens.Caption();
    private readonly TextBlock _port = Tokens.Caption();
    private readonly TextBlock _cpuText = Tokens.Caption();
    private readonly TextBlock _ramText = Tokens.Caption();
    private readonly Border _cpuFill = new() { Height = 4, CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Left, Background = Tokens.Accent };
    private readonly Button _toggle;
    private readonly StackPanel _hoverActions;
    private readonly PanelHost _host;
    private ServerStatus _shownStatus = ServerStatus.Stopped;

    public ServiceRow(ServiceModel service, PanelHost host, Motion motion, Action<string> openLog)
    {
        Service = service;
        _host = host;
        Height = Tokens.RowHeight;
        Background = Brushes.Transparent;
        BorderBrush = Tokens.BorderSubtle;
        BorderThickness = new Thickness(0, 0, 0, 1);

        _gem = new StatusGem(motion) { Margin = new Thickness(0, 0, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
        var title = new TextBlock { Text = service.Name, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        ToolTip.SetTip(title, service.Title);
        _state.TextTrimming = TextTrimming.CharacterEllipsis;

        _toggle = Tokens.IconButton(Glyph.Play, Loc.T(Str.MainWindowStart), Tokens.Accent);
        _toggle.Click += async (_, _) => await ToggleAsync().ConfigureAwait(true);
        var restart = Tokens.IconButton(Glyph.Restart, Loc.T(Str.MainWindowRestart));
        restart.Click += async (_, _) => await _host.RestartAsync(Service).ConfigureAwait(true);
        var log = Tokens.IconButton(Glyph.Log, Loc.T(Str.MainWindowOpenTheLogWindowFor));
        log.Click += (_, _) => openLog(service.Name);
        _hoverActions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, Opacity = 0, Transitions = [new DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(140) }] };
        _hoverActions.Children.Add(restart);
        _hoverActions.Children.Add(log);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };
        actions.Children.Add(_hoverActions);
        actions.Children.Add(_toggle);
        if (service.IsDatabase)
        {
            restart.IsVisible = false;
            _toggle.IsVisible = false;
            ToolTip.SetTip(log, Loc.T(Str.MainWindowOpenTheLogWindowFor2));
        }

        var cpu = new StackPanel { Spacing = 3, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
        var cpuTrack = new Border { Height = 4, CornerRadius = new CornerRadius(2), Background = Tokens.Surface2, Child = _cpuFill, Width = CpuBarWidth, HorizontalAlignment = HorizontalAlignment.Left };
        cpu.Children.Add(_cpuText);
        cpu.Children.Add(cpuTrack);

        var grid = new Grid { Margin = new Thickness(12, 0, 8, 0), ColumnDefinitions = new ColumnDefinitions(MainWindow.ColumnLayout) };
        Place(grid, _gem, 0);
        Place(grid, title, 1);
        Place(grid, _port, 2);
        Place(grid, _state, 3);
        Place(grid, cpu, 4);
        Place(grid, _ramText, 5);
        Place(grid, actions, 6);
        Child = grid;

        PointerEntered += (_, _) => ShowHover(true);
        PointerExited += (_, _) => ShowHover(false);
        Refresh(ServiceTransition.Refreshed);
    }

    public ServiceModel Service { get; }

    public void ShowHover(bool on)
    {
        Background = on ? Tokens.Surface1 : Brushes.Transparent;
        _hoverActions.Opacity = on ? 1 : 0;
    }

    public void Refresh(ServiceTransition transition)
    {
        var service = Service;
        var running = service.Status == ServerStatus.Running;
        var ripple = transition == ServiceTransition.Started;
        var shake = transition == ServiceTransition.Crashed;
        if (ripple || shake || service.Status != _shownStatus)
        {
            _shownStatus = service.Status;
            _gem.Set(service.Status, ripple, shake);
        }

        _port.Text = service.Port.ToString(System.Globalization.CultureInfo.InvariantCulture);
        (_state.Text, _state.Foreground) = StatusText(service);
        ToolTip.SetTip(_state, service.Detail);
        var measured = running && service.Measured;
        _cpuText.Text = measured ? $"{service.Cpu:0.0} %" : "—";
        _cpuText.Foreground = measured ? Tokens.TextPrimary : Tokens.TextMuted;
        _cpuFill.Width = measured ? Math.Max(2, CpuBarWidth * Math.Min(1, service.Cpu / CpuBarFull)) : 0;
        _ramText.Text = measured ? Loc.F(Str.MainWindowMb, service.RamMb) : "—";
        _ramText.Foreground = measured ? Tokens.TextPrimary : Tokens.TextMuted;
        var stoppable = service.Status is ServerStatus.Running or ServerStatus.Starting;
        var glyph = (GlyphView)_toggle.Content!;
        glyph.Symbol = stoppable ? Glyph.Stop : Glyph.Play;
        glyph.Foreground = stoppable ? Tokens.Danger : Tokens.Accent;
        ToolTip.SetTip(_toggle, stoppable ? Loc.T(Str.MainWindowStop) : Loc.T(Str.MainWindowStart));
        _toggle.IsEnabled = _host.IsSetUp && !service.Busy;
    }

    private async Task ToggleAsync()
    {
        if (Service.Status is ServerStatus.Running or ServerStatus.Starting)
        {
            await _host.StopAsync(Service).ConfigureAwait(true);
        }
        else
        {
            await _host.StartAsync(Service).ConfigureAwait(true);
        }
    }

    private (string Text, IBrush Brush) StatusText(ServiceModel service)
    {
        if (!_host.IsSetUp)
        {
            return (Loc.T(Str.MainWindowNotSetUp), Tokens.TextMuted);
        }

        if (service.Busy && service.StopRequested && service.Status == ServerStatus.Running)
        {
            return (Loc.T(Str.MainWindowStopping), Tokens.TextSecondary);
        }

        return service.Status switch
        {
            ServerStatus.Running when service.IsDatabase => (service.Detail ?? Loc.T(Str.MainWindowReachable), Tokens.Success),
            ServerStatus.Running => (service.StartedUtc is { } started ? Loc.F(Str.MainWindowUp, FormatUptime(DateTime.UtcNow - started)) : Loc.T(Str.MainWindowUp2), Tokens.Success),
            ServerStatus.Starting => (Loc.T(Str.MainWindowStarting), Tokens.Accent),
            ServerStatus.Crashed when service.IsDatabase => (Loc.T(Str.MainWindowNotReachable), Tokens.Danger),
            ServerStatus.Crashed => (Loc.T(Str.MainWindowCrashed), Tokens.Danger),
            _ when service.IsDatabase => (service.Detail is null ? Loc.T(Str.MainWindowChecking) : Loc.T(Str.MainWindowNotReachable), Tokens.TextMuted),
            _ => (Loc.T(Str.MainWindowStopped), Tokens.TextMuted),
        };
    }

    private static void Place(Grid grid, Control control, int column)
    {
        Grid.SetColumn(control, column);
        grid.Children.Add(control);
    }

    private static string FormatUptime(TimeSpan span) =>
        span.TotalHours >= 1 ? Loc.F(Str.MainWindowHM, (int)span.TotalHours, span.Minutes) : span.TotalMinutes >= 1 ? Loc.F(Str.MainWindowMS, span.Minutes, span.Seconds) : $"{Math.Max(0, span.Seconds)}s";
}
