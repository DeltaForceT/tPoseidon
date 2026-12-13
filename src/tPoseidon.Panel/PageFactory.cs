using Avalonia.Controls;
using tPoseidon.Hosting;

namespace tPoseidon.Panel;

public sealed class LifecycleHost : ContentControl, IPageLifecycle
{
    private readonly Func<Task> _shown;
    private readonly Action? _returned;

    public LifecycleHost(Control content, Func<Task> shown, Action? returned = null)
    {
        _shown = shown ?? throw new ArgumentNullException(nameof(shown));
        _returned = returned;
        Content = content ?? throw new ArgumentNullException(nameof(content));
        HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Stretch;
    }

    public Control Inner => (Control)Content!;

    public Task ShownAsync() => _shown();

    public void Returned() => _returned?.Invoke();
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
            (PanelGroup.Tools, PanelPages.ToolsShops) => Wrap(new ShopsSellersPage(Shops.Sellers), () =>
            {
                Shops.Sellers.EnsureLoaded();
                Shops.Sellers.CatchUp();
                return Task.CompletedTask;
            }, () => Shops.Sellers.CatchUp()),
            (PanelGroup.Tools, PanelPages.ToolsMyShop) => Wrap(new MyShopPage(Shops.MyShop, () => Shops.Sellers.ArtLibrary), () =>
            {
                Shops.Sellers.EnsureLoaded();
                Shops.MyShop.Refresh();
                Shops.MyShop.ArtChanged();
                return Task.CompletedTask;
            }),
            (PanelGroup.Gm, PanelPages.GmSpawns) => GmSpawnPage.Build(Kit),
            (PanelGroup.Gm, PanelPages.GmEvents) => GmWorldPage.BuildEvents(Kit, new ServerOptionsPanel(Host, ServerOptionsPart.JumpUp)),
            (PanelGroup.Gm, PanelPages.GmMap) => GmWorldPage.BuildMap(Kit),
            (PanelGroup.Gm, PanelPages.GmMine) => GmAccountsPage.BuildMine(Kit),
            (PanelGroup.Tools, PanelPages.ToolsContent) => ContentPacks(),
            (PanelGroup.Tools, PanelPages.ToolsFashion) => Fashion(),
            (PanelGroup.Tools, PanelPages.ToolsDrops) => Drops(),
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
            var sellers = new ShopsModel(backend.LoadSource, backend.OverridesPath, apply, backend.ClientFolderPath);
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
        return Wrap(new ContentPacksPage(model), model.LoadBaseAsync, model.CatchUp);
    }

    private LifecycleHost Fashion()
    {
        var backend = new FashionBackend(Host);
        _window.Own(backend);
        var model = new FashionModel(backend);
        return Wrap(new FashionPage(model, _window), model.LoadAsync);
    }

    private LifecycleHost Drops()
    {
        var model = new DropsModel(new DropsBackend(Host));
        return Wrap(new DropsPage(model), model.LoadAsync);
    }

    private LifecycleHost Events()
    {
        var model = new EventsModel(new EventsBackend(Host));
        return Wrap(new EventsPage(model, _window), model.LoadAsync);
    }

    private ChannelContext Channel => _channel ??= new ChannelContext(Host.Paths, Host.Settings!, _window.Notice);

    private static Border SetupFirst() =>
        PageParts.Card(Loc.T(Str.PageFactorySetUpTposeidonFirst), Loc.T(Str.PageFactoryThisPageWorksWithYour));

    private static LifecycleHost Wrap(Control content, Func<Task> shown, Action? returned = null) => new(content, shown, returned);

    private LifecycleHost Rules()
    {
        var form = new SettingsForm(Host, state => [new GuildCoinsPage(state), new CharacterSlotsPage(state), new CashPage(state)], saved: Loc.T(Str.PageFactorySavedRestartTheServersSo));
        var file = new ServerRatesFile(ServerRatesFile.For(Host.Paths));
        var rates = new ServerRatesPanel(file, Host.AnyServerRunning);
        var stack = new StackPanel { Spacing = 12 };
        stack.Children.Add(PageParts.Card(Loc.T(Str.RatesTitle), Loc.T(Str.RatesSubtitle), rates));
        stack.Children.Add(form);
        stack.Children.Add(PageParts.Card(Loc.T(Str.PageFactoryBankLimit), null, new ServerOptionsPanel(file, Host.AnyServerRunning, ServerOptionsPart.BankCap)));
        return Wrap(stack, async () =>
        {
            rates.Reload();
            await form.ShownAsync().ConfigureAwait(true);
        });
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
        return Wrap(page, page.RefreshAsync);
    }

    private LifecycleHost ChannelPublish()
    {
        var page = new ChannelPublishPage(Channel);
        return Wrap(page, page.RefreshAsync);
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
