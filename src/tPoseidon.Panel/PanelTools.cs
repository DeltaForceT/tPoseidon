using Avalonia.Controls;
using Avalonia.Platform.Storage;
using tPoseidon.Hosting;
using tPoseidon.Hosting.GameMaster;
using tPoseidon.Hosting.Servers;
using tPoseidon.LauncherKit;

namespace tPoseidon.Panel;

public sealed class PanelTools : IDisposable
{
    public const string LauncherKey = "launcher";
    public const string WhatsNewKey = "whats-new";
    public const string GmConnectKey = "gm-connect";

    private readonly Dictionary<string, Window> _open = [];
    private readonly MainWindow _main;
    private GmModel? _gm;
    private readonly Action _openSetup;

    public PanelTools(PanelHost host, MainWindow main, Action openSetup)
    {
        Host = host ?? throw new ArgumentNullException(nameof(host));
        _main = main ?? throw new ArgumentNullException(nameof(main));
        _openSetup = openSetup ?? throw new ArgumentNullException(nameof(openSetup));
    }

    public PanelHost Host { get; }

    public MainWindow Main => _main;

    public void Dispose() => ReleaseGm();

    public IReadOnlyCollection<Window> Windows => _open.Values;

    public Window? Find(string key) => _open.GetValueOrDefault(key);

    public async Task StartAllAsync()
    {
        if (!Host.IsSetUp)
        {
            _openSetup();
            return;
        }

        if (Host.Settings is { } settings && ServerStartup.NeedsBackupBeforeStart(settings) && !Host.AnyServerRunning())
        {
            var answer = await AskWindow.ShowAsync(
                _main.IsVisible ? _main : null,
                Loc.T(Str.PanelToolsBackUpTheDatabaseFirst),
                Loc.F(Str.PanelToolsThisDatabaseWasLastUsed, settings.LastStartedVersion, ServerStartup.CurrentVersion),
                Loc.T(Str.PanelToolsBackUpThenStart),
                Loc.T(Str.PanelToolsStartWithoutABackup)).ConfigureAwait(true);
            if (answer is null)
            {
                return;
            }

            if (answer == true)
            {
                await Host.BackupAsync().ConfigureAwait(true);
            }
        }

        await Host.StartAllAsync().ConfigureAwait(true);
    }

    public static void OpenLogs() => LogWindow.Open(null);

    public GmModel Gm
    {
        get
        {
            if (_gm is { } existing && !(existing.Link.Status == GmLinkStatus.NotSetUp && Host.IsSetUp))
            {
                return existing;
            }

            if (_gm is not null)
            {
                _gm.Changed -= RaiseGmChanged;
                _gm.Dispose();
            }

            _gm = new GmModel(GmServices.For(Host.Paths));
            _gm.Changed += RaiseGmChanged;
            return _gm;
        }
    }

    public event Action? GmChanged;

    public string GmStatus => GmLinkText.Status(Gm);

    public void ConnectGm(string? character = null)
    {
        var model = Gm;
        if (_open.TryGetValue(GmConnectKey, out var existing))
        {
            Raise(existing);
            return;
        }

        Present(GmConnectKey, () => new GmConnectWindow(model, character));
    }

    internal void UseGm(GmModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        ReleaseGm();
        _gm = model;
        _gm.Changed += RaiseGmChanged;
    }

    public void ReleaseGm()
    {
        if (_gm is not null)
        {
            _gm.Changed -= RaiseGmChanged;
            _gm.Dispose();
            _gm = null;
        }
    }

    public GroupWindow OpenGroup(PanelGroup group, string? page = null)
    {
        if (group == PanelGroup.Tools)
        {
            throw new ArgumentOutOfRangeException(nameof(group));
        }

        var key = "group-" + group;
        if (_open.TryGetValue(key, out var existing) && existing is GroupWindow open)
        {
            Raise(open);
            if (page is not null)
            {
                _ = open.ShowAsync(page);
            }

            return open;
        }

        return (GroupWindow)Present(key, () => new GroupWindow(this, group, page));
    }

    public static string ToolKey(string tool) => "tool-" + tool;

    public Window OpenTool(string tool)
    {
        if (tool == PanelPages.ToolsMapEditor && Host.IsSetUp)
        {
            Find(ToolKey(tool))?.Close();
            var editor = MapEditorEntry.Open(Host);
            _ = PanelGuides.AttachAsync(editor, _main.Preferences);
            return editor;
        }

        var key = ToolKey(tool);
        if (Find(key) is GroupWindow open)
        {
            Raise(open);
            _ = open.ShowAsync(tool);
            return open;
        }

        var window = (GroupWindow)Present(key, () => new GroupWindow(this, PanelGroup.Tools, tool));
        PanelGuides.Attach(window, tool, _main.Preferences);
        return window;
    }

    public ContextMenu BuildToolsMenu(Action? chosen = null)
    {
        var menu = new ContextMenu();
        foreach (var page in PanelPages.For(PanelGroup.Tools))
        {
            var tool = page.Key;
            var item = new MenuItem { Header = page.Title };
            ToolTip.SetTip(item, page.Hint);
            item.Click += (_, _) =>
            {
                chosen?.Invoke();
                OpenTool(tool);
            };
            menu.Items.Add(item);
        }

        return menu;
    }

    public void OpenSetup() => _openSetup();

    private void RaiseGmChanged() => GmChanged?.Invoke();

    public WhatsNewWindow OpenWhatsNew(WhatsNewMode mode, Motion motion)
    {
        ArgumentNullException.ThrowIfNull(motion);
        if (Find(WhatsNewKey) is WhatsNewWindow existing)
        {
            if (mode == WhatsNewMode.History)
            {
                existing.ShowHistory();
            }

            Raise(existing);
            return existing;
        }

        return (WhatsNewWindow)Present(WhatsNewKey, () => new WhatsNewWindow(WhatsNewFiles.Load(Host.Paths.Root), motion, mode: mode));
    }

    public Window? MakeLauncher()
    {
        if (Host.Settings is not { } settings)
        {
            return null;
        }

        var kit = Path.Combine(AppContext.BaseDirectory, LauncherKitFiles.FolderName);
        return Present(LauncherKey, () => new LauncherWizardWindow(settings, kit, new HttpConnectionCheck(new HttpClient()), ServerStartup.CurrentVersion, server: new LauncherWizardServer(Host.Paths, Host.AnyServerRunning, Host.RestartAllAsync)));
    }

    public async Task OpenDataFolderAsync()
    {
        Directory.CreateDirectory(Host.Paths.Root);
        if (!await _main.Launcher.LaunchDirectoryInfoAsync(new DirectoryInfo(Host.Paths.Root)).ConfigureAwait(true))
        {
            Host.Notify(BannerKind.Warning, Loc.T(Str.PanelToolsTheDataFolderCouldNot), Host.Paths.Root);
        }
    }

    public IReadOnlyList<MenuItem> BuildLanguageItems()
    {
        var choices = BuildLanguages();
        foreach (var choice in choices)
        {
            Mark(choice);
        }

        return choices.Select(choice => choice.Item).ToList();
    }

    public IReadOnlyList<MenuItem> BuildDisplayItems()
    {
        var items = BuildDisplays();
        var current = Host.ClientDisplay;
        items[0].Icon = current is null ? Tokens.Glyphs(Glyph.Check, 12, Tokens.Accent) : null;
        for (var index = 0; index < ClientDisplay.Resolutions.Count; index++)
        {
            items[index + 1].Icon = current?.Resolution == ClientDisplay.Resolutions[index] ? Tokens.Glyphs(Glyph.Check, 12, Tokens.Accent) : null;
        }

        items[^1].Icon = current is { FullScreen: true } ? Tokens.Glyphs(Glyph.Check, 12, Tokens.Accent) : null;
        items[^1].IsEnabled = current is not null;
        return items;
    }

    private MenuItem[] BuildDisplays()
    {
        var items = new List<MenuItem> { new() { Header = Loc.T(Str.MiscPagesKeepTheClientSOwn) } };
        items[0].Click += async (_, _) => await Host.ChooseClientDisplayAsync(null).ConfigureAwait(true);
        foreach (var resolution in ClientDisplay.Resolutions)
        {
            var item = new MenuItem { Header = resolution.Label };
            item.Click += async (_, _) => await Host.ChooseClientDisplayAsync(new ClientDisplay(resolution.Width, resolution.Height, Host.ClientDisplay?.FullScreen ?? false)).ConfigureAwait(true);
            items.Add(item);
        }

        var fullScreen = new MenuItem { Header = Loc.T(Str.MiscPagesFullScreen) };
        fullScreen.Click += async (_, _) =>
        {
            if (Host.ClientDisplay is { } current)
            {
                await Host.ChooseClientDisplayAsync(current with { FullScreen = !current.FullScreen }).ConfigureAwait(true);
            }
        };
        items.Add(fullScreen);
        return [.. items];
    }

    private void Mark((string Service, MenuItem Item) choice) =>
        choice.Item.Icon = string.Equals(choice.Service, Host.ClientLanguage, StringComparison.OrdinalIgnoreCase) ? Tokens.Glyphs(Glyph.Check, 12, Tokens.Accent) : null;

    private (string Service, MenuItem Item)[] BuildLanguages()
    {
        var choices = new[]
        {
            (ClientFolder.AutomaticService, new MenuItem { Header = Loc.T(Str.LauncherWizardWindowAutomaticFromTheGameData) }),
            (ClientFolder.KoreanService, new MenuItem { Header = Loc.T(Str.LauncherWizardWindowKorean) }),
            (ClientFolder.EnglishService, new MenuItem { Header = Loc.T(Str.LauncherWizardWindowEnglish) }),
        };
        foreach (var (service, item) in choices)
        {
            item.Click += async (_, _) => await Host.ChooseClientLanguageAsync(service).ConfigureAwait(true);
        }

        return choices;
    }

    private Window Present(string key, Func<Window> create)
    {
        if (_open.TryGetValue(key, out var existing))
        {
            Raise(existing);
            return existing;
        }

        var window = create();
        _open[key] = window;
        window.Closed += (_, _) => _open.Remove(key);
        window.Show();
        return window;
    }

    private static void Raise(Window window)
    {
        if (window.WindowState == WindowState.Minimized)
        {
            window.WindowState = WindowState.Normal;
        }

        window.Activate();
    }
}
