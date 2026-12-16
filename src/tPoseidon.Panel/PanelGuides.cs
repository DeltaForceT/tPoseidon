using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using tPoseidon.Core.ClientArt.Studio;
using tPoseidon.Core.MapEdit;

namespace tPoseidon.Panel;

public static class PanelGuides
{
    public const string QuestKey = "quest";
    public const string DrawKey = "fashion-draw";
    public const string ShopsKey = "shops";
    public const string MyShopKey = "my-shop";

    public static IReadOnlyList<string> Keys { get; } = [PanelPages.ToolsMapEditor, ShopsKey, MyShopKey, PanelPages.ToolsFashion, PanelPages.ToolsEvents, PanelPages.ToolsContent, QuestKey, DrawKey];

    public static Guide? Of(GameWindow window)
    {
        ArgumentNullException.ThrowIfNull(window);
        return window.Cover as Guide;
    }

    public static Guide? Attach(GroupWindow window, string tool, PanelPreferences preferences)
    {
        ArgumentNullException.ThrowIfNull(window);
        if (Of(window) is { } existing) return existing;
        var page = window.BuiltPage(tool);
        if ((page is LifecycleHost { Inner: GameDataPage data })) return AttachGameData(window, data, preferences);
        IReadOnlyList<GuideStep>? steps = (page is LifecycleHost host ? host.Inner : page) switch
        {
            FashionPage fashion => Fashion(fashion),
            EventsPage events => Events(events),
            ContentPacksPage packs => Packs(packs),
            _ => null,
        };
        if (steps is null) return null;
        if ((page as LifecycleHost)?.Inner is FashionPage drawn) drawn.DrawingOpened += opened => opened.Opened += (_, _) => Offer(new Guide(opened, DrawKey, () => Loc.T(Str.DrawGuideName), Drawing(opened), preferences));
        var guide = new Guide(window, tool, () => PanelPages.Find(PanelGroup.Tools, tool).Title, steps, preferences);
        if (page is LifecycleHost { Inner: EventsPage { Model.Data: null } planning })
        {
            void WhenPlanned() => Dispatcher.UIThread.Post(() =>
            {
                if (planning.Model.Data is null) return;
                planning.Model.Changed -= WhenPlanned;
                if (!guide.Running) guide.OfferOnce();
            });
            planning.Model.Changed += WhenPlanned;
            return guide;
        }

        if (page is LifecycleHost { Inner: FashionPage { Model.Data: null } waiting })
        {
            void WhenLoaded() => Dispatcher.UIThread.Post(() =>
            {
                if (waiting.Model.Data is null) return;
                waiting.Model.Changed -= WhenLoaded;
                if (!guide.Running) guide.OfferOnce();
            });
            waiting.Model.Changed += WhenLoaded;
            return guide;
        }

        return Offer(guide);
    }

    private static Guide AttachGameData(GroupWindow window, GameDataPage data, PanelPreferences preferences)
    {
        var guide = new Guide(window, string.Empty, () => string.Empty, [], preferences);
        window.HelpButton.IsVisible = false;
        void Show(string section)
        {
            var (key, name, steps) = section switch
            {
                GameDataModel.ShopsKey when data.Shops is { } shops => (ShopsKey, Str.PanelPagesShops, Shops(shops)),
                GameDataModel.MyShopKey when data.MyShop is { } shop => (MyShopKey, Str.PanelPagesMyShop, MyShop(shop)),
                _ => (string.Empty, Str.PanelPagesShops, []),
            };
            guide.Use(key, () => Loc.T(name), steps);
            Offer(guide);
        }

        data.SectionShown += Show;
        return guide;
    }

    public static async Task<Guide?> AttachAsync(MapEditorWindow window, PanelPreferences preferences)
    {
        ArgumentNullException.ThrowIfNull(window);
        await window.Ready.ConfigureAwait(true);
        if (Of(window) is { } existing) return existing;
        if (window.Model is null || window.NpcPanel is not { } npc) return null;
        npc.QuestWindowOpened += quest => Offer(new Guide(quest, QuestKey, () => Loc.T(MapStr.QuestEditorHeading), Quest(quest.Panel), preferences));
        return Offer(new Guide(window, PanelPages.ToolsMapEditor, () => PanelPages.Find(PanelGroup.Tools, PanelPages.ToolsMapEditor).Title, Map(window), preferences));
    }

    private static Guide Offer(Guide guide)
    {
        guide.OfferOnce();
        return guide;
    }

    private static Control Section(Control control) =>
        control.GetVisualAncestors().OfType<Border>().FirstOrDefault(border => border.Child is StackPanel { Children: [TextBlock, ..] }) ?? control;

    private static Control Around(Control control) => control.GetVisualParent() as Control ?? control;

    private static GuideStep[] Map(MapEditorWindow window) =>
    [
        new(Str.GuideMap1Title, Str.GuideMap1Text, () => Around(window.Maps), () => window.Model?.CurrentMap is not null),
        new(Str.GuideMap2Title, Str.GuideMap2Text, () => window.Canvas),
        new(Str.GuideMap3Title, Str.GuideMap3Text, () => Around(window.Toggles.Values.First())),
        new(Str.GuideMap4Title, Str.GuideMap4Text, () => window.Library),
        new(Str.GuideMap5Title, Str.GuideMap5Text, () => window.Canvas, () => window.Model?.Selected is not null),
        new(Str.GuideMap6Title, Str.GuideMap6Text, () => window.PropertiesHost),
        new(Str.GuideMap7Title, Str.GuideMap7Text, () => window.EditButtons["undo"], To: () => window.EditButtons["redo"]),
        new(Str.GuideMap8Title, Str.GuideMap8Text, () => window.EditButtons["save"], To: () => window.EditButtons["publish"]),
    ];

    private static GuideStep[] Shops(ShopsSellersPage page) =>
    [
        new(Str.GuideShops1Title, Str.GuideShops1Text, () => Around(page.MapList)),
        new(Str.GuideShops2Title, Str.GuideShops2Text, () => Section(page.SellerList)),
        new(Str.GuideShops3Title, Str.GuideShops3Text, () => Section(page.Preview)),
        new(Str.GuideShops4Title, Str.GuideShops4Text, () => Section(page.GoodsRows)),
        new(Str.GuideShops5Title, Str.GuideShops5Text, () => page.SaveButton, To: () => page.DiscardButton),
    ];

    private static GuideStep[] MyShop(MyShopPage page) =>
    [
        new(Str.GuideMyShop1Title, Str.GuideMyShop1Text, () => Section(page.Catalog)),
        new(Str.GuideMyShop2Title, Str.GuideMyShop2Text, () => Section(page.GoodsList)),
        new(Str.GuideMyShop3Title, Str.GuideMyShop3Text, () => Section(page.Preview)),
        new(Str.GuideMyShop4Title, Str.GuideMyShop4Text, () => Section(page.CodeBox)),
        new(Str.GuideMyShop5Title, Str.GuideMyShop5Text, () => Section(page.BuildButton)),
    ];

    private static GuideStep[] Fashion(FashionPage page) =>
    [
        new(Str.GuideFashion1Title, Str.GuideFashion1Text, () => Around(page.Stage)),
        new(Str.GuideFashion2Title, Str.GuideFashion2Text, () => Section(page.Wardrobe)),
        new(Str.GuideFashionDrawTitle, Str.GuideFashionDrawText, () => Section(page.Drawing)),
        new(Str.GuideFashion3Title, Str.GuideFashion3Text, () => Section(page.Colors)),
        new(Str.GuideFashion4Title, Str.GuideFashion4Text, () => page.DetailSection),
        new(Str.GuideFashion5Title, Str.GuideFashion5Text, () => page.WearButton),
        new(Str.GuideFashion6Title, Str.GuideFashion6Text, () => Section(page.Sale)),
    ];

    private static GuideStep[] Drawing(FashionDrawWindow window) =>
    [
        new(Str.GuideDraw1Title, Str.GuideDraw1Text, () => window.ViewList),
        new(Str.GuideDraw2Title, Str.GuideDraw2Text, () => Around(window.Canvas)),
        new(Str.GuideDraw3Title, Str.GuideDraw3Text, () => window.ColorList),
        new(Str.GuideDraw4Title, Str.GuideDraw4Text, () => window.Tools[DrawingTool.Lighter], To: () => window.Tools[DrawingTool.Darker]),
        new(Str.GuideDraw5Title, Str.GuideDraw5Text, () => window.PartsButton, To: () => window.EmptyButton),
        new(Str.GuideDraw6Title, Str.GuideDraw6Text, () => window.Stage),
        new(Str.GuideDraw7Title, Str.GuideDraw7Text, () => window.DiscardButton, To: () => window.DoneButton),
    ];

    private static GuideStep[] Events(EventsPage page) =>
    [
        new(Str.GuideEvents1Title, Str.GuideEvents1Text, () => page.AddSection, () => page.Model.Selected is not null),
        new(Str.GuideEvents2Title, Str.GuideEvents2Text, () => page.HeadSection),
        new(Str.GuideEvents3Title, Str.GuideEvents3Text, () => page.TabsSection),
    ];

    private static GuideStep[] Packs(ContentPacksPage page) =>
    [
        new(Str.GuidePacks1Title, Str.GuidePacks1Text, () => page.PackList),
        new(Str.GuidePacks2Title, Str.GuidePacks2Text, () => page.NewButton, To: () => page.EditButton),
        new(Str.GuidePacks3Title, Str.GuidePacks3Text, () => page.SwitchButton),
        new(Str.GuidePacks4Title, Str.GuidePacks4Text, () => Section(page.IssueList)),
        new(Str.GuidePacks5Title, Str.GuidePacks5Text, () => page.ApplyButton, To: () => page.PublishButton),
    ];

    private static GuideStep[] Quest(QuestEditorPanel panel) =>
    [
        new(Str.GuideQuest1Title, Str.GuideQuest1Text, () => panel.TextBoxes.Count > 0 ? panel.TextBoxes[0] : panel.IdBox),
        new(Str.GuideQuest2Title, Str.GuideQuest2Text, () => panel.StepExpanders.Count > 0 ? panel.StepExpanders[0] : null),
        new(Str.GuideQuest3Title, Str.GuideQuest3Text, () => panel.Playtest),
        new(Str.GuideQuest4Title, Str.GuideQuest4Text, () => panel.ChartView),
        new(Str.GuideQuest5Title, Str.GuideQuest5Text, () => panel.SaveButton),
    ];
}
