using System.Globalization;
using Avalonia.Controls;
using tPoseidon.Core.Data.Postgres;
using tPoseidon.Core.Net.Social;
using tPoseidon.Hosting.GameMaster;

namespace tPoseidon.Panel;

public static class GmBlocksPage
{
    public static string AllTypes => Loc.T(Str.GmBlocksPageAllTypes);

    public const uint MaximumBlockDays = uint.MaxValue / GameMasterChatBlocks.MinutesPerDay;

    public static IReadOnlyList<(string Label, byte Type)> TimedBlocks =>
    [
        (Loc.T(Str.GmBlocksPageChat), GameMasterBlocks.Chat),
        (Loc.T(Str.GmBlocksPageMove), GameMasterBlocks.Move),
        (Loc.T(Str.GmBlocksPageTrade), GameMasterBlocks.Trade),
        (Loc.T(Str.GmBlocksPageMyCamp), GameMasterBlocks.MyCamp),
        (Loc.T(Str.GmBlocksPagePersonalShop), GameMasterBlocks.PersonalShop),
        (Loc.T(Str.GmBlocksPageChatRoom), GameMasterBlocks.ChatRoom),
    ];

    public static (string Label, string Value)[] MinutePresets =>
    [
        (Loc.T(Str.GmBlocksPageMin), "10"),
        (Loc.T(Str.GmBlocksPageMin2), "30"),
        (Loc.T(Str.GmBlocksPageHour), "60"),
        (Loc.T(Str.GmBlocksPageDay), Minutes(1)),
        (Loc.T(Str.GmBlocksPageDays), Minutes(7)),
        (Loc.T(Str.GmBlocksPageDays2), GameMasterChatBlocks.PermanentMinutes.ToString(CultureInfo.InvariantCulture)),
    ];

    public static Control Build(GmKit kit)
    {
        ArgumentNullException.ThrowIfNull(kit);
        var player = kit.Player;
        string Who(GmChecks checks) => player.Who(checks);
        string MemoText(GmChecks checks, TextBox box, string label, bool required) => checks.Text(box, label, GameMasterFrames.MemoLength, required);

        var blockType = GmKit.Choice(TimedBlocks.Select(block => block.Label), 150);
        var blockMinutes = GmKit.Box(Loc.T(Str.GmBlocksPageMinutes), 90, "30");
        byte TypeOf() => TimedBlocks[Math.Max(0, blockType.SelectedIndex)].Type;
        var timedSection = GmKit.Section(
            Loc.T(Str.GmBlocksPageTimedBlocks),
            Loc.T(Str.GmBlocksPageTheseWorkForOfflineCharacters),
            GmKit.Line(
                GmKit.Field(Loc.T(Str.GmBlocksPageBlock), blockType),
                GmKit.Field(Loc.T(Str.GmBlocksPageMinutes), blockMinutes),
                GmKit.Presets(blockMinutes, MinutePresets)),
            GmKit.Line(
                kit.Tool(Loc.T(Str.GmBlocksPageBlock), "block", checks =>
                {
                    var minutes = checks.Number(blockMinutes, Loc.T(Str.GmBlocksPageMinutes), 1, uint.MaxValue);
                    return [Text(TypeOf()), minutes, Who(checks)];
                }, arguments => new GmConfirm(Loc.F(Str.GmBlocksPageBlock2, TimedBlocks.First(block => Text(block.Type) == arguments[0]).Label, arguments[2]), Loc.F(Str.GmBlocksPageForMinuteS, arguments[1]), Loc.T(Str.GmBlocksPageBlock))),
                kit.Tool(Loc.T(Str.GmBlocksPageLiftThisBlock), "unblock", checks => [Text(TypeOf()), Who(checks)],
                    arguments => new GmConfirm(Loc.F(Str.GmBlocksPageLiftTheBlockOf, TimedBlocks.First(block => Text(block.Type) == arguments[0]).Label.ToLowerInvariant(), arguments[1]), Loc.T(Str.GmBlocksPageTheyCanUseItAgain), Loc.T(Str.GmBlocksPageLiftBlock)))));

        var days = GmKit.Box(Loc.T(Str.GmBlocksPageDays3), 70, "1");
        var cause = GmKit.Box(Loc.T(Str.GmBlocksPageReasonThePlayerReads), 320);
        var normalSection = GmKit.Section(
            Loc.T(Str.GmBlocksPageNormalBlock),
            Loc.T(Str.GmBlocksPageBlocksAnOnlineCharacterFrom),
            GmKit.Line(
                GmKit.Field(Loc.T(Str.GmBlocksPageDays3), days),
                GmKit.Presets(days, (Loc.T(Str.GmBlocksPageDay), "1"), (Loc.T(Str.GmBlocksPageDays4), "3"), (Loc.T(Str.GmBlocksPageDays), "7"), (Loc.T(Str.GmBlocksPageDays2), GameMasterChatBlocks.PermanentDays.ToString(CultureInfo.InvariantCulture))),
                GmKit.Field(Loc.T(Str.GmBlocksPageReason), cause)),
            GmKit.Line(
                kit.Tool(Loc.T(Str.GmBlocksPageBlockWithTheReason), "block-cause", checks =>
                {
                    var who = Who(checks);
                    var length = checks.Number(days, Loc.T(Str.GmBlocksPageDays3), 1, MaximumBlockDays);
                    var why = MemoText(checks, cause, Loc.T(Str.GmBlocksPageTheReason), true);
                    return [who, MinutesOf(length), why];
                }, arguments => new GmConfirm(Loc.F(Str.GmBlocksPageBlockWithAReason, arguments[0]), Loc.F(Str.GmBlocksPageForMinuteSTheyRead, arguments[1], arguments[2]), Loc.T(Str.GmBlocksPageBlock))),
                kit.Tool(Loc.T(Str.GmBlocksPageBlockWithoutAReason), "block", checks =>
                {
                    var length = checks.Number(days, Loc.T(Str.GmBlocksPageDays3), 1, MaximumBlockDays);
                    return [Text(GameMasterBlocks.Normal), MinutesOf(length), Who(checks)];
                }, arguments => new GmConfirm(Loc.F(Str.GmBlocksPageBlock3, arguments[2]), Loc.F(Str.GmBlocksPageNormalBlockForMinuteS, arguments[1]), Loc.T(Str.GmBlocksPageBlock))),
                kit.Tool(Loc.T(Str.GmBlocksPageLiftTheNormalBlock), "unblock", checks => [Text(GameMasterBlocks.Normal), Who(checks)],
                    arguments => new GmConfirm(Loc.F(Str.GmBlocksPageLiftTheNormalBlockOf, arguments[1]), Loc.T(Str.GmBlocksPageTheyCanPlayAgainAt), Loc.T(Str.GmBlocksPageLiftBlock)))));

        var listed = GmKit.Choice(new[] { AllTypes }.Concat(TimedBlocks.Select(block => block.Label)).Append(Loc.T(Str.GmBlocksPageNormal)), 160);
        var listsSection = GmKit.Section(
            Loc.T(Str.GmBlocksPageBlockLists),
            null,
            GmKit.Line(
                GmKit.Field(Loc.T(Str.GmBlocksPageType), listed),
                kit.Tool(Loc.T(Str.GmBlocksPageShowBlockedCharacters), "block-list", _ => listed.SelectedIndex switch
                {
                    <= 0 => [],
                    var index when index <= TimedBlocks.Count => [Text(TimedBlocks[index - 1].Type)],
                    _ => [Text(GameMasterBlocks.Normal)],
                })));

        var sanctionSection = GmKit.Section(
            Loc.T(Str.GmBlocksPageAccountSanction),
            Loc.T(Str.GmBlocksPageMarksTheAccountOfThe),
            GmKit.Line(
                kit.Tool(Loc.T(Str.GmBlocksPageSanctionTheAccount), "account-block", checks => ["on", Who(checks)],
                    arguments => new GmConfirm(Loc.F(Str.GmBlocksPageSanctionTheAccountOf, arguments[1]), Loc.T(Str.GmBlocksPageTheAccountIsMarkedSanctioned), Loc.T(Str.GmBlocksPageSanction))),
                kit.Tool(Loc.T(Str.GmBlocksPageLiftTheSanction), "account-block", checks => ["off", Who(checks)],
                    arguments => new GmConfirm(Loc.F(Str.GmBlocksPageLiftTheSanctionOfS, arguments[1]), Loc.T(Str.GmBlocksPageTheAccountBecomesANormal), Loc.T(Str.GmBlocksPageLift)))));

        var penaltySection = PenaltySection(kit);
        var (kindsSection, lengthsSection) = SetupSections(kit);

        return new GmTabs(
            null,
            new GmTab(Loc.T(Str.GmBlocksPageTimedBlocks), timedSection),
            new GmTab(Loc.T(Str.GmBlocksPageNormalBlock), normalSection),
            new GmTab(Loc.T(Str.GmBlocksPageBlockLists), listsSection),
            new GmTab(Loc.T(Str.GmBlocksPageAccountSanction), sanctionSection),
            new GmTab(Loc.T(Str.GmBlocksPageAccountPenalty), penaltySection),
            new GmTab(Loc.T(Str.GmBlocksPagePenaltySetup), kindsSection, lengthsSection));
    }

    private static (Border Kinds, Border Lengths) SetupSections(GmKit kit)
    {
        var code = GmKit.Box(Loc.T(Str.GmBlocksPageCode), 80);
        var name = GmKit.Box(Loc.T(Str.GmBlocksPageNameThePlayerSees), 240);
        var kind = GmKit.Box(Loc.T(Str.GmBlocksPageKindOptional), 110);
        var kindsSection = GmKit.Section(
            Loc.T(Str.GmBlocksPagePenaltyKinds),
            Loc.T(Str.GmBlocksPageAPenaltyKindHasA),
            GmKit.Line(
                GmKit.Field(Loc.T(Str.GmBlocksPageCode), code),
                GmKit.Field(Loc.T(Str.GmBlocksPageName), name),
                GmKit.Field(Loc.T(Str.GmBlocksPageKind), kind),
                kit.Penalty(Loc.T(Str.GmBlocksPageAddOrRename), GmPenalties.KindName, checks =>
                {
                    var number = checks.Number(code, Loc.T(Str.GmBlocksPageTheCode), short.MinValue, short.MaxValue);
                    var text = checks.Text(name, Loc.T(Str.GmBlocksPageTheName));
                    return (kind.Text ?? "").Trim().Length == 0 ? [number, text] : [number, text, checks.Number(kind, Loc.T(Str.GmBlocksPageTheKind), short.MinValue, short.MaxValue)];
                }, primary: true),
                kit.Penalty(Loc.T(Str.GmBlocksPageShowKindsAndRunningPenalties), GmPenalties.ListName, _ => [])));

        var stepCode = GmKit.Box(Loc.T(Str.GmBlocksPageCode), 80);
        var step = GmKit.Box(Loc.T(Str.GmBlocksPageStep), 60, "1");
        var hours = GmKit.Box(Loc.T(Str.GmBlocksPageHours), 80, "72");

        var lengthsSection = GmKit.Section(
            Loc.T(Str.GmBlocksPagePenaltyLengths),
            Loc.T(Str.GmBlocksPageHowLongTheFirstSecond),
            GmKit.Line(
                GmKit.Field(Loc.T(Str.GmBlocksPageCode), stepCode),
                GmKit.Field(Loc.T(Str.GmBlocksPageStepFirstTime), step),
                GmKit.Field(Loc.T(Str.GmBlocksPageHours), hours),
                kit.Penalty(Loc.T(Str.GmBlocksPageSetTheLength), GmPenalties.TimeName, checks =>
                {
                    var number = checks.Number(stepCode, Loc.T(Str.GmBlocksPageTheCode), short.MinValue, short.MaxValue);
                    var count = checks.Number(step, Loc.T(Str.GmBlocksPageTheStep), 1, short.MaxValue);
                    return [number, count, checks.Number(hours, Loc.T(Str.GmBlocksPageTheHours), 1, int.MaxValue)];
                })));

        return (kindsSection, lengthsSection);
    }

    public static string Minutes(uint days) => (days * GameMasterChatBlocks.MinutesPerDay).ToString(CultureInfo.InvariantCulture);

    private static string MinutesOf(string days) =>
        uint.TryParse(days, NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? Minutes(value) : "";

    private static string Text(byte value) => value.ToString(CultureInfo.InvariantCulture);


    private static Border PenaltySection(GmKit kit)
    {
        var model = kit.Model;
        var code = GmKit.Box(Loc.T(Str.GmBlocksPageCode), 80);
        var kinds = new ComboBox { Height = 22, MinHeight = 0, Width = 240, FontSize = Tokens.FontSizeBody, PlaceholderText = Loc.T(Str.GmBlocksPagePenaltyKind) };
        var note = GmKit.Box(Loc.T(Str.GmBlocksPageNoteOptional), 240);
        IReadOnlyList<PenaltyKind> known = [];
        async Task LoadAsync()
        {
            known = await model.PenaltyKindsAsync().ConfigureAwait(true);
            kinds.ItemsSource = known.Select(kind => $"{kind.Code}  {kind.Name}").ToList();
        }

        kinds.DropDownOpened += async (_, _) => await LoadAsync().ConfigureAwait(true);
        kinds.SelectionChanged += (_, _) =>
        {
            if (kinds.SelectedIndex >= 0 && kinds.SelectedIndex < known.Count)
            {
                code.Text = known[kinds.SelectedIndex].Code.ToString(CultureInfo.InvariantCulture);
            }
        };

        string Account(GmChecks checks) => kit.Player.AccountOf(checks);
        return GmKit.Section(
            Loc.T(Str.GmBlocksPageAccountPenalty),
            Loc.T(Str.GmBlocksPageBlocksTheWholeAccountFrom),
            GmKit.Line(
                GmKit.Field(Loc.T(Str.GmBlocksPageKind), kinds),
                GmKit.Field(Loc.T(Str.GmBlocksPageCode), code),
                GmKit.Field(Loc.T(Str.ChannelPublishPageNote), note)),
            GmKit.Line(
                kit.Penalty(Loc.T(Str.GmBlocksPagePenalizeTheAccount), GmPenalties.PenalizeName, checks =>
                {
                    var name = Account(checks);
                    var penalty = checks.Number(code, Loc.T(Str.GmBlocksPageThePenaltyCode), short.MinValue, short.MaxValue);
                    var text = checks.Text(note, Loc.T(Str.GmBlocksPageTheNote), required: false);
                    return text.Length == 0 ? [name, penalty] : [name, penalty, text];
                }, arguments => new GmConfirm(Loc.F(Str.GmBlocksPagePenalizeAccount, arguments[0]), Loc.F(Str.GmBlocksPagePenaltyTheAccountCannotLog, arguments[1]), Loc.T(Str.GmBlocksPagePenalize))),
                kit.Penalty(Loc.T(Str.GmBlocksPageReleaseTheAccount), GmPenalties.ReleaseName, checks => [Account(checks)],
                    arguments => new GmConfirm(Loc.F(Str.GmBlocksPageReleaseAccount, arguments[0]), Loc.T(Str.GmBlocksPageItsRunningPenaltiesEndNow), Loc.T(Str.GmBlocksPageRelease)))));
    }
}
