using Avalonia.Controls;
using tPoseidon.Hosting;

namespace tPoseidon.Panel;

public sealed class LifecycleHost : ContentControl, IPageLifecycle
{
    private readonly Func<Task> _shown;
    private readonly Action? _returned;
    private readonly Control _inner;
    private readonly LoadTracker? _status;
    private readonly LoadOverlay? _overlay;
    private readonly Func<string>? _failure;

    public LifecycleHost(Control content, Func<Task> shown, Action? returned = null, Func<string>? loading = null, Func<string>? failure = null)
    {
        _shown = shown ?? throw new ArgumentNullException(nameof(shown));
        _returned = returned;
        _failure = failure;
        _inner = content ?? throw new ArgumentNullException(nameof(content));
        HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Stretch;
        if (loading is null)
        {
            Content = content;
            return;
        }

        _status = new LoadTracker(loading, RunAsync);
        _overlay = new LoadOverlay { UseGrace = true };
        var grid = new Grid();
        grid.Children.Add(content);
        grid.Children.Add(_overlay);
        _overlay.Guard(content);
        _overlay.Bind(_status);
        Content = grid;
    }

    public Control Inner => _inner;

    public LoadOverlay? Overlay => _overlay;

    public ILoadStatus? Status => _status;

    public async Task ShownAsync()
    {
        if (_status is null)
        {
            await _shown().ConfigureAwait(true);
            return;
        }

        _status.Begin();
        await RunAsync().ConfigureAwait(true);
    }

    public void Returned() => _returned?.Invoke();

    private async Task RunAsync()
    {
        try
        {
            await _shown().ConfigureAwait(true);
            if (_failure?.Invoke() is { Length: > 0 } problem)
            {
                _status!.Fail(problem);
                return;
            }

            _status!.Succeed();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _status!.Fail(ex.Message);
        }
    }
}

internal sealed class PageFactory
{
    private readonly PanelTools _tools;
    private readonly GroupWindow _window;
    private GmKit? _kit;
    private (ShopsModel Sellers, MyShopModel MyShop)? _shops;
    private ChannelContext? _channel;

    public PageFactory(PanelTools tools, GroupWindow window)
    {
        _tools = tools;
        _window = window;
    }

    private PanelHost Host => _tools.Host;

    private GmKit Kit => _kit ??= new GmKit(_tools.Gm, _window);

    public GmPlayerBar PlayerBar => Kit.Player;

    public Control Build(PanelPage spec)
    {
        if (spec.NeedsSetup && Host.Settings is null)
        {
            return SetupFirst();
        }

        return (spec.Group, spec.Key) switch
        {
            (PanelGroup.Gm, PanelPages.GmPlayers) => GmPlayersPage.Build(Kit),
            (PanelGroup.Gm, PanelPages.GmBlocks) => GmBlocksPage.Build(Kit),
            (PanelGroup.Gm, PanelPages.GmGuilds) => GmGuildsPage.Build(Kit),
            (PanelGroup.Gm, PanelPages.GmAnnouncements) => GmWorldPage.BuildAnnouncements(Kit),
            (PanelGroup.Gm, PanelPages.GmSpawns) => GmSpawnPage.Build(Kit),
            (PanelGroup.Gm, PanelPages.GmEvents) => GmWorldPage.BuildEvents(Kit, new ServerOptionsPanel(Host, ServerOptionsPart.JumpUp)),
            (PanelGroup.Gm, PanelPages.GmMap) => GmWorldPage.BuildMap(Kit),
            (PanelGroup.Gm, PanelPages.GmMine) => GmAccountsPage.BuildMine(Kit),
            (PanelGroup.Tools, PanelPages.ToolsContent) => ContentPacks(),
            (PanelGroup.Tools, PanelPages.ToolsFashion) => Fashion(),
            (PanelGroup.Tools, PanelPages.ToolsGameData) => GameData(),
            (PanelGroup.Tools, PanelPages.ToolsTranslation) => Translation(),
            (PanelGroup.Tools, PanelPages.ToolsEvents) => Events(),
            (PanelGroup.Launcher, PanelPages.LauncherBuild) => new LauncherBuildPage(_tools),
            (PanelGroup.Launcher, PanelPages.LauncherShare) => new ServerFilePage(Host.Settings!),
            (PanelGroup.Launcher, PanelPages.LauncherNews) => ChannelNews(),
            (PanelGroup.Launcher, PanelPages.LauncherBanner) => ChannelPictures(),
            (PanelGroup.Launcher, PanelPages.LauncherMaintenance) => ChannelMaintenance(),
            (PanelGroup.Launcher, PanelPages.LauncherFiles) => ChannelFiles(),
            (PanelGroup.Launcher, PanelPages.LauncherPublish) => ChannelPublish(),
            (PanelGroup.Launcher, PanelPages.LauncherHistory) => ChannelHistory(),
            (PanelGroup.Security, PanelPages.SecurityGuard) => new ConnectionGuardPage(Host.Paths),
            (PanelGroup.Security, PanelPages.SecurityPlayerAccounts) => GmPlayersPage.BuildAccounts(Kit),
            (PanelGroup.Security, PanelPages.SecurityGmAccounts) => GmAccountsPage.Build(Kit, character => _tools.ConnectGm(character)),
            (PanelGroup.Settings, PanelPages.SettingsRules) => Rules(),
            (PanelGroup.Settings, PanelPages.SettingsNetwork) => new SettingsForm(Host, state => [new DatabaseConnectionPage(state), new PortsPage(state), new PlayersPage(state)], needsStopped: true, saved: Loc.T(Str.PageFactorySavedTheServersUseIt)),
            (PanelGroup.Settings, PanelPages.SettingsClient) => Client(),
            (PanelGroup.Settings, PanelPages.SettingsUpdates) => new UpdatesSettingsPage(Host, _tools),
            (PanelGroup.Settings, PanelPages.SettingsPanel) => new PanelPrefsPage(_tools.Main),
            (PanelGroup.Settings, PanelPages.SettingsMaintenance) => new MaintenancePage(_tools, _tools.Main),
            (PanelGroup.Help, PanelPages.HelpWhatsNew) => new ReleaseNotesPage(_tools, history: false),
            (PanelGroup.Help, PanelPages.HelpChangelog) => new ReleaseNotesPage(_tools, history: true),
            (PanelGroup.Help, PanelPages.HelpCommands) => GmHelpPage.Build(Kit),
            (PanelGroup.Help, PanelPages.HelpAbout) => new AboutPage(_tools),
            _ => throw new ArgumentException($"No page '{spec.Key}' in {spec.Group}.", nameof(spec)),
        };
    }

    private (ShopsModel Sellers, MyShopModel MyShop) Shops
    {
        get
        {
            if (_shops is { } existing)
            {
                return existing;
            }

            var backend = new ShopsBackend(Host.Paths, () => Host.Settings);
            var apply = new PanelShopsApply(Host);
            var sellers = new ShopsModel(backend.LoadSource, backend.OverridesPath, apply, backend.ClientFolderPath) { CatalogStamp = backend.CatalogStamp };
            var myShop = new MyShopModel(backend.OpenStore, backend.PublishTarget, apply.Log, backend.LayoutPath, () => ClientGoodsCategories.Load(backend.ClientFolderPath), () => sellers.Art);
            _window.Own(backend);
            _shops = (sellers, myShop);
            return _shops.Value;
        }
    }

    private LifecycleHost ContentPacks()
    {
        var backend = new ContentPacksBackend(Host.Paths, () => Host.Settings);
        _window.Own(backend);
        var model = backend.CreateModel();
        model.Refresh();
        return Wrap(new ContentPacksPage(model), model.LoadBaseAsync, model.CatchUp, Str.LoadGatePacks);
    }

    private LifecycleHost Fashion()
    {
        var backend = new FashionBackend(Host);
        _window.Own(backend);
        var model = new FashionModel(backend);
        return Wrap(new FashionPage(model, _window), async () =>
        {
            await model.LoadAsync().ConfigureAwait(true);
            if (FashionRequests.Take() is { } request)
            {
                model.ShowItem(request.Table, request.Id);
            }
        }, loading: Str.FashionLoading, failure: () => model.Data is null ? model.Problem : string.Empty);
    }

    private LifecycleHost Events()
    {
        var model = new EventsModel(new EventsBackend(Host));
        return Wrap(new EventsPage(model, _window), model.LoadAsync, loading: Str.LoadGateEvents, failure: () => model.Data is null ? model.Problem : string.Empty);
    }

    private ChannelContext Channel => _channel ??= new ChannelContext(Host.Paths, Host.Settings!, _window.Notice);

    private static Border SetupFirst() =>
        PageParts.Card(Loc.T(Str.PageFactorySetUpTposeidonFirst), Loc.T(Str.PageFactoryThisPageWorksWithYour));

    private static LifecycleHost Wrap(Control content, Func<Task> shown, Action? returned = null, Str? loading = null, Func<string>? failure = null) =>
        new(content, shown, returned, loading is { } text ? () => Loc.T(text) : null, failure);

    private LifecycleHost Rules()
    {
        var form = new SettingsForm(Host, state => [new GuildCoinsPage(state), new CharacterSlotsPage(state), new CashPage(state)], saved: Loc.T(Str.PageFactorySavedRestartTheServersSo));
        var file = new ServerRatesFile(ServerRatesFile.For(Host.Paths));
        var rates = new ServerRatesPanel(file, Host.AnyServerRunning);
        var stack = new StackPanel { Spacing = 12 };
        stack.Children.Add(PageParts.Card(Loc.T(Str.RatesTitle), Loc.T(Str.RatesSubtitle), rates));
        var levelCap = new LevelCapPanel(file, Host.AnyServerRunning, () => Host.Settings?.ClientFolder ?? string.Empty);
        stack.Children.Add(PageParts.Card(Loc.T(Str.LevelCapTitle), null, levelCap));
        stack.Children.Add(form);
        stack.Children.Add(PageParts.Card(Loc.T(Str.PageFactoryBankLimit), null, new ServerOptionsPanel(file, Host.AnyServerRunning, ServerOptionsPart.BankCap)));
        stack.Children.Add(PageParts.Card(Loc.T(Str.PageFactoryPvp), null, new ServerOptionsPanel(file, Host.AnyServerRunning, ServerOptionsPart.GuildPvp)));
        return Wrap(stack, async () =>
        {
            rates.Reload();
            levelCap.Reload();
            await form.ShownAsync().ConfigureAwait(true);
        });
    }

    private LifecycleHost GameData()
    {
        var shops = Shops;
        var page = new GameDataPage(new GameDataModel(new GameDataBackend(Host), new ShopsParts(shops.Sellers, shops.MyShop)), (table, id) =>
        {
            FashionRequests.Request(table, id);
            _tools.OpenTool(PanelPages.ToolsFashion);
        });
        return Wrap(page, page.ShownAsync, page.Returned);
    }

    private LifecycleHost Translation()
    {
        var page = new TranslationPage(new ClientLanguageModel(new ClientTranslatorBackend(Host)), new TranslationStudioModel(new StudioBackend(Host)));
        return Wrap(page, page.ShownAsync, loading: Str.LoadGateLanguage);
    }

    private LifecycleHost Client()
    {
        var form = new SettingsForm(Host, state => [new ClientPage(state)], saved: Loc.T(Str.PageFactorySavedTheClientFolderIs));
        var extras = new ClientSettingsExtras(Host);
        var stack = new StackPanel { Spacing = 12 };
        stack.Children.Add(form);
        stack.Children.Add(extras);
        return Wrap(stack, async () =>
        {
            await form.ShownAsync().ConfigureAwait(true);
            extras.Reload();
            await extras.LoadAccountsAsync().ConfigureAwait(true);
        });
    }

    private LifecycleHost ChannelNews() => Wrap(new ChannelNewsPage(Channel), () => Task.CompletedTask);

    private LifecycleHost ChannelPictures() => Wrap(new ChannelPicturesPage(Channel), () => Task.CompletedTask);

    private LifecycleHost ChannelMaintenance() => Wrap(new ChannelMaintenancePage(Channel), () => Task.CompletedTask);

    private LifecycleHost ChannelFiles()
    {
        var page = new ChannelFilesPage(Channel);
        return Wrap(page, page.RefreshAsync, loading: Str.LoadGateChannel);
    }

    private LifecycleHost ChannelPublish()
    {
        var page = new ChannelPublishPage(Channel);
        return Wrap(page, page.RefreshAsync, loading: Str.LoadGateChannel);
    }

    private LifecycleHost ChannelHistory()
    {
        var page = new ChannelHistoryPage(Channel);
        return Wrap(page, () =>
        {
            page.Reload();
            return Task.CompletedTask;
        });
    }
}
