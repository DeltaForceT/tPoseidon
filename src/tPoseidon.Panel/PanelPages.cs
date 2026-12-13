using Avalonia.Controls;

namespace tPoseidon.Panel;

public enum PanelGroup
{
    Gm,
    Tools,
    Launcher,
    Security,
    Settings,
    Help,
}

public sealed record PanelPage(PanelGroup Group, string Key, Str TitleKey, Str HintKey, bool NeedsGm = false, bool NeedsSetup = true, bool UsesPlayer = false)
{
    public string Title => Loc.T(TitleKey);

    public string Hint => Loc.T(HintKey);
}

public static class PanelPages
{
    public const string GmPlayers = "players";
    public const string GmBlocks = "blocks";
    public const string GmGuilds = "guilds";
    public const string GmAnnouncements = "announcements";
    public const string ToolsShops = "shops";
    public const string ToolsMyShop = "my-shop";
    public const string GmSpawns = "spawns";
    public const string GmEvents = "events";
    public const string GmMap = "map";
    public const string ToolsMapEditor = "map-editor";
    public const string ToolsContent = "content";
    public const string ToolsFashion = "fashion";
    public const string ToolsDrops = "drops";
    public const string ToolsEvents = "seasonal-events";
    public const string GmMine = "mine";
    public const string LauncherBuild = "build";
    public const string LauncherShare = "share";
    public const string LauncherNews = "news";
    public const string LauncherBanner = "banner";
    public const string LauncherMaintenance = "maintenance";
    public const string LauncherFiles = "files";
    public const string LauncherPublish = "publish";
    public const string LauncherHistory = "history";
    public const string SecurityGuard = "guard";
    public const string SecurityPlayerAccounts = "player-accounts";
    public const string SecurityGmAccounts = "gm-accounts";
    public const string SettingsRules = "rules";
    public const string SettingsNetwork = "network";
    public const string SettingsClient = "client";
    public const string SettingsUpdates = "updates";
    public const string SettingsPanel = "panel";
    public const string SettingsMaintenance = "maintenance";
    public const string HelpWhatsNew = "whats-new";
    public const string HelpChangelog = "changelog";
    public const string HelpCommands = "commands";
    public const string HelpAbout = "about";

    public static IReadOnlyList<PanelPage> All { get; } =
    [
        new(PanelGroup.Gm, GmPlayers, Str.PanelPagesGroupPlayers, Str.PanelPagesChooseAPlayerOnceEvery, NeedsGm: true, UsesPlayer: true),
        new(PanelGroup.Gm, GmBlocks, Str.PanelPagesBlocksAndPenalties, Str.PanelPagesTimedAndNormalBlocksFor, NeedsGm: true, UsesPlayer: true),
        new(PanelGroup.Gm, GmGuilds, Str.PanelPagesGuilds, Str.PanelPagesLookAtGuildsMoveMembers, NeedsGm: true),
        new(PanelGroup.Gm, GmSpawns, Str.PanelPagesSpawns, Str.PanelPagesPlaceMonstersAndNpcsWhere, NeedsGm: true),
        new(PanelGroup.Gm, GmEvents, Str.PanelPagesEvents, Str.PanelPagesPlanExpAndAbilityEvents, NeedsGm: true),
        new(PanelGroup.Gm, GmAnnouncements, Str.PanelPagesAnnouncements, Str.PanelPagesSendANoticeOrA, NeedsGm: true),
        new(PanelGroup.Gm, GmMap, Str.GmWorldPagesMapTools, Str.PanelPagesToolsForTheMapYour, NeedsGm: true),
        new(PanelGroup.Gm, GmMine, Str.PanelPagesMyGm, Str.PanelPagesLogYourGmCharacterIn, NeedsGm: true),
        new(PanelGroup.Tools, ToolsMapEditor, Str.PanelPagesMapEditor, Str.PanelPagesPlaceNpcsMonstersAndPortals),
        new(PanelGroup.Tools, ToolsShops, Str.PanelPagesShops, Str.PanelPagesEditWhatEveryNpcSeller),
        new(PanelGroup.Tools, ToolsMyShop, Str.PanelPagesMyShop, Str.PanelPagesTheCashGoodsOfThe),
        new(PanelGroup.Tools, ToolsFashion, Str.FashionTitle, Str.FashionHint),
        new(PanelGroup.Tools, ToolsDrops, Str.DropsTitle, Str.DropsHint),
        new(PanelGroup.Tools, ToolsEvents, Str.EventsTitle, Str.EventsHint),
        new(PanelGroup.Tools, ToolsContent, Str.ContentPageTitle, Str.ContentPageHint),
        new(PanelGroup.Launcher, LauncherBuild, Str.PanelPagesBuildALauncher, Str.PanelPagesMakeTheProgramYourPlayers),
        new(PanelGroup.Launcher, LauncherShare, Str.PanelPagesShareServerFile, Str.PanelPagesASmallFileThatLets),
        new(PanelGroup.Launcher, LauncherNews, Str.PanelPagesNews, Str.PanelPagesTheNewsPostsPlayersSee),
        new(PanelGroup.Launcher, LauncherBanner, Str.PanelPagesBanner, Str.PanelPagesThePicturesAtTheTop),
        new(PanelGroup.Launcher, LauncherMaintenance, Str.PanelPagesMaintenance, Str.PanelPagesCloseTheGameForPlayers),
        new(PanelGroup.Launcher, LauncherFiles, Str.PanelPagesClientFiles, Str.PanelPagesTheGameFilesPlayersDownload),
        new(PanelGroup.Launcher, LauncherPublish, Str.ChannelPublishPagePublish, Str.PanelPagesHandTheChangesOutTo),
        new(PanelGroup.Launcher, LauncherHistory, Str.PanelPagesHistory, Str.PanelPagesEveryUpdateThatWasPublished),
        new(PanelGroup.Security, SecurityGuard, Str.PanelPagesConnectionGuard, Str.PanelPagesBlockedAddressesAddressesThatAre, NeedsSetup: false),
        new(PanelGroup.Security, SecurityPlayerAccounts, Str.GmPlayersPagePlayerAccounts, Str.PanelPagesCreatePlayerAccountsAndSet, NeedsGm: true),
        new(PanelGroup.Security, SecurityGmAccounts, Str.PanelPagesGmAccounts, Str.PanelPagesRegisterGmCharactersAndSwitch, NeedsGm: true),
        new(PanelGroup.Settings, SettingsRules, Str.PanelPagesRules, Str.PanelPagesGuildCoinsCharacterSlotsItem),
        new(PanelGroup.Settings, SettingsNetwork, Str.PanelPagesNetwork, Str.PanelPagesTheDatabaseThePortsAnd, NeedsSetup: false),
        new(PanelGroup.Settings, SettingsClient, Str.PanelPagesGameClient, Str.PanelPagesWhereTheGameClientIs, NeedsSetup: false),
        new(PanelGroup.Settings, SettingsUpdates, Str.PanelPagesTposeidonUpdates, Str.PanelPagesHowTposeidonUpdatesItself, NeedsSetup: true),
        new(PanelGroup.Settings, SettingsPanel, Str.PanelPagesPanelAndLanguage, Str.PanelPagesTheBubbleAnimationsAndWhat, NeedsSetup: false),
        new(PanelGroup.Settings, SettingsMaintenance, Str.PanelPagesMaintenance, Str.PanelPagesBackUpTheDatabaseOpen, NeedsSetup: false),
        new(PanelGroup.Help, HelpWhatsNew, Str.PanelPagesWhatSNew, Str.PanelPagesWhatChangedInTheLatest, NeedsSetup: false),
        new(PanelGroup.Help, HelpChangelog, Str.PanelPagesChangelogHistory, Str.PanelPagesWhatChangedInEveryVersion, NeedsSetup: false),
        new(PanelGroup.Help, HelpCommands, Str.PanelPagesGmCommands, Str.PanelPagesTheChatToolAndDatabase, NeedsSetup: false),
        new(PanelGroup.Help, HelpAbout, Str.PanelPagesAbout, Str.PanelPagesTheVersionTheDataFolder, NeedsSetup: false),
    ];

    public static IReadOnlyList<PanelPage> For(PanelGroup group) => All.Where(page => page.Group == group).ToList();

    public static PanelPage Find(PanelGroup group, string key) =>
        All.FirstOrDefault(page => page.Group == group && page.Key == key) ?? throw new ArgumentException($"No page '{key}' in {group}.", nameof(key));

    public static string Title(PanelGroup group) => Loc.T(group switch
    {
        PanelGroup.Gm => Str.PanelPagesGroupGm,
        PanelGroup.Tools => Str.PanelPagesGroupTools,
        PanelGroup.Launcher => Str.PanelPagesGroupLauncher,
        PanelGroup.Security => Str.PanelPagesGroupSecurity,
        PanelGroup.Settings => Str.PanelPagesGroupSettings,
        _ => Str.PanelPagesGroupHelp,
    });

    public static string Hint(PanelGroup group) => group switch
    {
        PanelGroup.Gm => Loc.T(Str.PanelPagesEverythingAGmDoesIn),
        PanelGroup.Tools => Loc.T(Str.PanelPagesTheMapEditorFashionAndPacks),
        PanelGroup.Launcher => Loc.T(Str.PanelPagesEverythingPlayersNeedToDownload),
        PanelGroup.Security => Loc.T(Str.PanelPagesTheConnectionGuardAccountsAnd),
        PanelGroup.Settings => Loc.T(Str.PanelPagesEveryServerSettingAndPanel),
        _ => Loc.T(Str.PanelPagesWhatSNewTheGm),
    };

    public static string Glyph(PanelGroup group) => group switch
    {
        PanelGroup.Gm => tPoseidon.Ui.Glyph.Admin,
        PanelGroup.Tools => tPoseidon.Ui.Glyph.Tools,
        PanelGroup.Launcher => tPoseidon.Ui.Glyph.Launcher,
        PanelGroup.Security => tPoseidon.Ui.Glyph.Shield,
        PanelGroup.Settings => tPoseidon.Ui.Glyph.Settings,
        _ => tPoseidon.Ui.Glyph.Info,
    };

    public static bool UsesGm(PanelGroup group) => For(group).Any(page => page.NeedsGm);
}
