using System.Globalization;
using Avalonia.Controls;
using tPoseidon.Core.Net.Social;

namespace tPoseidon.Panel;

public static class GmWorldPage
{
    public const string TimeFormat = "yyyy-MM-dd HH:mm";
    public const int MegaphoneNoticeHeaderBytes = 19;
    public const int MegaphoneNoticeTextBytes = 200;

    private static ((Border Notice, Border Megaphone), (Border Ox, Border Exp, Border ExpNow, Border Ability), Border Map) Sections(GmKit kit)
    {
        ArgumentNullException.ThrowIfNull(kit);
        var model = kit.Model;

        var colour = GmKit.Box(Loc.T(Str.GmWorldPagesColour), 70, "0");
        var notice = GmKit.Lines(Loc.T(Str.GmWorldPagesNoticeText));
        var noticeSection = GmKit.Section(
            Loc.T(Str.GmWorldPagesNotice),
            Loc.T(Str.GmWorldPagesShowsANoticeToEveryone),
            notice,
            GmKit.Line(
                GmKit.Field(Loc.T(Str.GmWorldPagesColour), colour),
                kit.Tool(Loc.T(Str.GmWorldPagesSendNotice), "super-notice", checks =>
                {
                    var shade = checks.Number(colour, Loc.T(Str.GmWorldPagesTheColour), 0, ushort.MaxValue);
                    return [shade, checks.Text(notice, Loc.T(Str.GmWorldPagesTheNotice))];
                }, arguments => new GmConfirm(Loc.T(Str.GmWorldPagesSendThisNoticeToEveryone), arguments[1], Loc.T(Str.GmWorldPagesSend)), primary: true)));

        var megaphoneHeader = GmKit.Box(Loc.T(Str.GmWorldPagesHeader), 120, Loc.T(Str.GmWorldPagesGm));
        var megaphoneNotice = GmKit.Lines(Loc.T(Str.GmWorldPagesMegaphoneNoticeText));
        var megaphoneSection = GmKit.Section(
            Loc.T(Str.GmWorldPagesMegaphoneNotice),
            Loc.T(Str.GmWorldPagesQueuesAnOperatorNoticeIn),
            megaphoneNotice,
            GmKit.Line(
                GmKit.Field(Loc.T(Str.GmWorldPagesHeader), megaphoneHeader),
                kit.Tool(Loc.T(Str.GmWorldPagesQueueNotice), "megaphone-notice", checks =>
                    [checks.Text(megaphoneHeader, Loc.T(Str.GmWorldPagesTheHeader), MegaphoneNoticeHeaderBytes), checks.Text(megaphoneNotice, Loc.T(Str.GmWorldPagesTheNotice), MegaphoneNoticeTextBytes)],
                    arguments => new GmConfirm(Loc.T(Str.GmWorldPagesQueueThisNoticeOnThe), $"[{arguments[0]}] {arguments[1]}", Loc.T(Str.GmWorldPagesQueue)), primary: true)));

        var question = GmKit.Box(Loc.T(Str.GmWorldPagesQuestion), 360);
        var answer = GmKit.Box(Loc.T(Str.GmWorldPagesAnswer), 70, "1");
        var gift = GmPickers.Item(model);
        var giftCount = GmKit.Box(Loc.T(Str.GmPlayersPageCount), 70, "1");
        var oxSection = GmKit.Section(
            Loc.T(Str.GmWorldPagesOxQuiz),
            Loc.T(Str.GmWorldPagesWorksOnTheMapYour),
            GmKit.Line(
                GmKit.Field(Loc.T(Str.GmWorldPagesQuestion), question),
                kit.Tool(Loc.T(Str.GmWorldPagesAsk), "ox-question", checks => [checks.Text(question, Loc.T(Str.GmWorldPagesTheQuestion))], primary: true)),
            GmKit.Line(
                GmKit.Field(Loc.T(Str.GmWorldPagesAnswerTo), answer),
                kit.Tool(Loc.T(Str.GmWorldPagesRevealTheAnswer), "ox-answer", checks => [checks.Number(answer, Loc.T(Str.GmWorldPagesTheAnswer), 0, byte.MaxValue)])),
            gift,
            GmKit.Line(
                GmKit.Field(Loc.T(Str.GmWorldPagesEachPlayerGets), giftCount),
                kit.Tool(Loc.T(Str.GmWorldPagesHandOutToEveryoneOn), "ox-give-item", checks =>
                {
                    var id = checks.Number(gift.Id, Loc.T(Str.GmPlayersPageTheItemId), 0, uint.MaxValue);
                    return [id, checks.Number(giftCount, Loc.T(Str.GmSpawnPageTheCount), 1, byte.MaxValue)];
                }, arguments => new GmConfirm(Loc.T(Str.GmWorldPagesHandOutItemsToEveryone), Loc.F(Str.GmWorldPagesOfItemFromYourGm, arguments[1], arguments[0]), Loc.T(Str.GmWorldPagesHandOut)))));

        var music = GmKit.Box(Loc.T(Str.GmWorldPagesFileNameWithoutMp3), 200);
        var hide = GmKit.Box(Loc.T(Str.GmSpawnPageNpcObjectId), 110);
        var show = GmKit.Box(Loc.T(Str.GmWorldPagesPositionInTheList), 110);
        var refresh = GmKit.Box(Loc.T(Str.GmWorldPagesZoneId), 90);
        var mapSection = GmKit.Section(
            Loc.T(Str.GmWorldPagesMapTools),
            Loc.T(Str.GmWorldPagesMusicAndHidingNpcsWork),
            GmKit.Line(GmKit.Field(Loc.T(Str.GmWorldPagesMusicDataMusic), music), kit.Tool(Loc.T(Str.GmWorldPagesPlayForTheMap), "set-music", checks => [checks.Text(music, Loc.T(Str.GmWorldPagesTheMusicFile))])),
            GmKit.Line(GmKit.Field(Loc.T(Str.GmWorldPagesHideNpc), hide), kit.Tool(Loc.T(Str.GmWorldPagesHide), "npc-deactivate", checks => [checks.Number(hide, Loc.T(Str.GmSpawnPageTheNpcObjectId), 1, ushort.MaxValue)])),
            GmKit.Line(
                kit.Tool(Loc.T(Str.GmWorldPagesListHiddenNpcs), "npc-list", _ => []),
                GmKit.Field(Loc.T(Str.GmWorldPagesShowHiddenNpc), show),
                kit.Tool(Loc.T(Str.GmWorldPagesShow), "npc-activate", checks => [checks.Number(show, Loc.T(Str.GmWorldPagesThePosition), 0, ushort.MaxValue)]),
                GmKit.Field(Loc.T(Str.GmWorldPagesShowAllHiddenNpcsOf), refresh),
                kit.Tool(Loc.T(Str.GmWorldPagesShowAll), "npc-refresh", checks => [checks.Number(refresh, Loc.T(Str.GmWorldPagesTheZoneId), 0, uint.MaxValue)])));

        var exp = GmKit.Box(Loc.T(Str.GmWorldPagesExp), 70, "100");
        var tm = GmKit.Box(Loc.T(Str.GmWorldPagesTm), 70, "0");
        var (expStart, expEnd, expTimes) = Schedule();
        var expSection = GmKit.Section(
            Loc.T(Str.GmWorldPagesExpEvents),
            Loc.T(Str.GmWorldPagesEveryPlayerGetsTheExtra),
            GmKit.Line(GmKit.Field(Loc.T(Str.GmWorldPagesExtraExp), exp), GmKit.Field(Loc.T(Str.GmWorldPagesExtraTmExp), tm)),
            expTimes,
            GmKit.Line(
                kit.Tool(Loc.T(Str.GmWorldPagesPlanTheEvent), "exp-reserve", checks => Event(checks, exp, Loc.T(Str.GmWorldPagesExp), tm, Loc.T(Str.GmWorldPagesTm), expStart, expEnd), primary: true),
                kit.Tool(Loc.T(Str.GmWorldPagesDeleteTheEvent), "exp-delete", checks => Event(checks, exp, Loc.T(Str.GmWorldPagesExp), tm, Loc.T(Str.GmWorldPagesTm), expStart, expEnd),
                    _ => new GmConfirm(Loc.T(Str.GmWorldPagesDeleteThisExpEvent), Loc.T(Str.GmWorldPagesPlayersStopGettingTheExtra), Loc.T(Str.GmWorldPagesDelete))),
                kit.Tool(Loc.T(Str.GmWorldPagesListExpEvents), "exp-list", _ => [])));

        var expNow = GmKit.Box(Loc.T(Str.GmWorldPagesExp), 70, "0");
        var tmNow = GmKit.Box(Loc.T(Str.GmWorldPagesTm), 70, "0");
        var expNowSection = GmKit.Section(
            Loc.T(Str.GmWorldPagesExpRateNow),
            Loc.T(Str.GmWorldPagesSetsTheExtraPercentagesOn),
            GmKit.Line(
                GmKit.Field(Loc.T(Str.GmWorldPagesExtraExp), expNow),
                GmKit.Field(Loc.T(Str.GmWorldPagesExtraTmExp), tmNow),
                kit.Tool(Loc.T(Str.GmWorldPagesSetNow), "exp-now", checks => [checks.Number(expNow, Loc.T(Str.GmWorldPagesExp), 0, ushort.MaxValue), checks.Number(tmNow, Loc.T(Str.GmWorldPagesTm), 0, ushort.MaxValue)], primary: true),
                kit.Tool(Loc.T(Str.GmWorldPagesShowTheRateSetNow), "exp-get", _ => [])));

        var stat = GmKit.Choice(GameMasterToolCommands.StatNames.Select(name => name.ToUpperInvariant()), 80);
        var percent = GmKit.Box("%", 70, "10");
        var (abilityStart, abilityEnd, abilityTimes) = Schedule();
        var abilitySection = GmKit.Section(
            Loc.T(Str.GmWorldPagesAbilityEvents),
            Loc.T(Str.GmWorldPagesRaisesOneStatOfEvery),
            GmKit.Line(GmKit.Field(Loc.T(Str.GmWorldPagesStat), stat), GmKit.Field(Loc.T(Str.GmWorldPagesRaiseBy), percent)),
            abilityTimes,
            GmKit.Line(
                kit.Tool(Loc.T(Str.GmWorldPagesPlanTheEvent), "ability-reserve", checks => Ability(checks, stat, percent, abilityStart, abilityEnd), primary: true),
                kit.Tool(Loc.T(Str.GmWorldPagesDeleteTheEvent), "ability-delete", checks => Ability(checks, stat, percent, abilityStart, abilityEnd),
                    _ => new GmConfirm(Loc.T(Str.GmWorldPagesDeleteThisAbilityEvent), Loc.T(Str.GmWorldPagesAllFourValuesMustMatch), Loc.T(Str.GmWorldPagesDelete))),
                kit.Tool(Loc.T(Str.GmWorldPagesListAbilityEvents), "ability-list", _ => [])));

        var announcements = (noticeSection, megaphoneSection);
        var events = (oxSection, expSection, expNowSection, abilitySection);
        return (announcements, events, mapSection);
    }

    public static Control BuildAnnouncements(GmKit kit)
    {
        var ((notice, megaphone), _, _) = Sections(kit);
        return new GmTabs(null, new GmTab(Loc.T(Str.GmWorldPagesNotice), notice), new GmTab(Loc.T(Str.GmWorldPagesMegaphoneNotice), megaphone));
    }

    public static Control BuildEvents(GmKit kit, params Control[] extra)
    {
        var (_, (ox, exp, expNow, ability), _) = Sections(kit);
        return new GmTabs(
            null,
            new GmTab(Loc.T(Str.GmWorldPagesExpEvents), exp),
            new GmTab(Loc.T(Str.GmWorldPagesExpRateNow), expNow),
            new GmTab(Loc.T(Str.GmWorldPagesAbilityEvents), ability),
            new GmTab(Loc.T(Str.GmWorldPagesOxQuiz), ox),
            new GmTab(Loc.T(Str.GmWorldPagesJumpUp), extra));
    }

    public static Control BuildMap(GmKit kit)
    {
        var (_, _, map) = Sections(kit);
        return new GmTabs(null, new GmTab(Loc.T(Str.GmWorldPagesMapTools), map));
    }

    private static string[] Ability(GmChecks checks, ComboBox stat, TextBox percent, TextBox start, TextBox end)
    {
        var name = GameMasterToolCommands.StatNames[Math.Max(0, stat.SelectedIndex)];
        var amount = checks.Number(percent, Loc.T(Str.GmWorldPagesThePercent), 0, ushort.MaxValue);
        var (from, to) = Window(checks, start, end);
        return [name, amount, from, to];
    }

    private static string[] Event(GmChecks checks, TextBox first, string firstLabel, TextBox second, string secondLabel, TextBox start, TextBox end)
    {
        var one = checks.Number(first, firstLabel, 0, ushort.MaxValue);
        var two = checks.Number(second, secondLabel, 0, ushort.MaxValue);
        var (from, to) = Window(checks, start, end);
        return [one, two, from, to];
    }

    private static (string From, string To) Window(GmChecks checks, TextBox start, TextBox end)
    {
        var from = checks.Time(start, Loc.T(Str.GmWorldPagesTheStart));
        var to = checks.Time(end, Loc.T(Str.GmWorldPagesTheEnd));
        checks.Require(from.Length == 0 || to.Length == 0 || long.Parse(to, CultureInfo.InvariantCulture) > long.Parse(from, CultureInfo.InvariantCulture), end, Loc.T(Str.GmWorldPagesTheEndMustBeAfter));
        return (from, to);
    }

    private static (TextBox Start, TextBox End, Control Line) Schedule()
    {
        var now = DateTime.Now;
        var first = new DateTime(now.Year, now.Month, now.Day, now.Hour, 0, 0, DateTimeKind.Local).AddHours(1);
        var start = GmKit.Box(TimeFormat, 140, first.ToString(TimeFormat, CultureInfo.InvariantCulture));
        var end = GmKit.Box(TimeFormat, 140, first.AddHours(2).ToString(TimeFormat, CultureInfo.InvariantCulture));
        var lengths = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 4, Margin = new Avalonia.Thickness(0, 0, 10, 6), VerticalAlignment = Avalonia.Layout.VerticalAlignment.Bottom };
        foreach (var (label, hours) in new[] { (Loc.T(Str.GmBlocksPageHour), 1), (Loc.T(Str.GmWorldPagesHours), 2), (Loc.T(Str.GmBlocksPageDay), 24), (Loc.T(Str.GmWorldPagesWeek), 24 * 7) })
        {
            var chip = new Button { Content = label, Height = 24, MinHeight = 0, Padding = new Avalonia.Thickness(8, 0), FontSize = Tokens.FontSizeCaption, Foreground = Tokens.TextSecondary };
            chip.Classes.Add("flat");
            chip.Click += (_, _) =>
            {
                if (GameMasterToolCommands.TryParseTime(start.Text ?? "", out var from))
                {
                    end.Text = DateTimeOffset.FromUnixTimeSeconds(from).LocalDateTime.AddHours(hours).ToString(TimeFormat, CultureInfo.InvariantCulture);
                }
            };
            lengths.Children.Add(chip);
        }

        return (start, end, GmKit.Line(GmKit.Field(Loc.T(Str.GmWorldPagesStartLocalTime), start), GmKit.Field(Loc.T(Str.GmWorldPagesEnd), end), GmKit.Field(Loc.T(Str.GmWorldPagesLengthFromTheStart), lengths)));
    }
}

public static class GmGuildsPage
{
    public static Control Build(GmKit kit)
    {
        ArgumentNullException.ThrowIfNull(kit);
        var model = kit.Model;

        var guild = GmKit.Box(Loc.T(Str.GmWorldPagesGuildName), 200);
        string Guild(GmChecks checks) => checks.Text(guild, Loc.T(Str.GmWorldPagesTheGuildName));
        var guildSection = GmKit.Section(
            Loc.T(Str.GmWorldPagesGuild),
            null,
            GmKit.Line(GmKit.Field(Loc.T(Str.GmWorldPagesGuild), guild), kit.Tool(Loc.T(Str.GmWorldPagesGuildInfo), "guild-info", checks => [Guild(checks)], primary: true)));

        var map = GmPickers.Map(model);
        var anchor = GmKit.Box(Loc.T(Str.GmAdminPagesCharacterName), 200);
        model.CharacterChosen += chosen => anchor.Text = chosen;
        var moveSection = GmKit.Section(
            Loc.T(Str.GmWorldPagesMoveTheMembers),
            Loc.T(Str.GmWorldPagesMovesEveryOnlineMemberOf),
            map,
            GmKit.Line(kit.Tool(Loc.T(Str.GmWorldPagesSendMembersToThisMap), "guild-teleport-zone", checks =>
            {
                var name = Guild(checks);
                return [name, checks.Number(map.Id, Loc.T(Str.GmPlayersPageTheMapId), 1, 999)];
            })),
            GmKit.Line(
                GmKit.Field(Loc.T(Str.GmPlayersPageNextTo), anchor),
                kit.Tool(Loc.T(Str.GmWorldPagesSendMembersNextToThem), "guild-teleport", checks =>
                {
                    var name = Guild(checks);
                    return [name, checks.Text(anchor, Loc.T(Str.GmAdminPagesTheCharacterName))];
                })));

        var memo = GmKit.Lines(Loc.T(Str.GmPlayersPageMemoText));
        var grade = GmKit.Box(Loc.T(Str.GmWorldPagesGrade), 60, "0");
        string Memo(GmChecks checks) => checks.Text(memo, Loc.T(Str.GmPlayersPageTheMemo), GameMasterFrames.MemoLength);
        var memoSection = GmKit.Section(
            Loc.T(Str.GmWorldPagesGuildMemos),
            null,
            memo,
            GmKit.Line(
                kit.Tool(Loc.T(Str.GmWorldPagesToTheGuildMaster), "guild-memo", checks =>
                {
                    var name = Guild(checks);
                    return [name, Memo(checks)];
                }),
                GmKit.Field(Loc.T(Str.GmWorldPagesGradesUpTo), grade),
                kit.Tool(Loc.T(Str.GmWorldPagesToMembersUpToThat), "guild-memo-grade", checks =>
                {
                    var level = checks.Number(grade, Loc.T(Str.GmWorldPagesTheGrade), 0, byte.MaxValue);
                    var name = Guild(checks);
                    return [level, name, Memo(checks)];
                }),
                kit.Tool(Loc.T(Str.GmWorldPagesToEveryGuildMaster), "guild-memo-all", checks => [Memo(checks)],
                    _ => new GmConfirm(Loc.T(Str.GmWorldPagesSendThisMemoToEvery), Loc.T(Str.GmWorldPagesEveryGuildSMasterGets), Loc.T(Str.GmWorldPagesSend)))));

        var blockType = GmKit.Choice(GmBlocksPage.TimedBlocks.Select(block => block.Label).Append(Loc.T(Str.GmBlocksPageNormal)), 150);
        var minutes = GmKit.Box(Loc.T(Str.GmBlocksPageMinutes), 90, "30");
        var reason = GmKit.Box(Loc.T(Str.GmWorldPagesReasonSentAsAMemo), 280);
        var blockSection = GmKit.Section(
            Loc.T(Str.GmWorldPagesBlockOrDissolve),
            Loc.T(Str.GmWorldPagesBlocksEveryOnlineMemberOf),
            GmKit.Line(GmKit.Field(Loc.T(Str.GmBlocksPageBlock), blockType), GmKit.Field(Loc.T(Str.GmBlocksPageMinutes), minutes), GmKit.Presets(minutes, GmBlocksPage.MinutePresets)),
            GmKit.Line(
                GmKit.Field(Loc.T(Str.GmBlocksPageReason), reason),
                kit.Tool(Loc.T(Str.GmWorldPagesBlockTheOnlineMembers), "guild-block", checks =>
                {
                    var type = blockType.SelectedIndex >= 0 && blockType.SelectedIndex < GmBlocksPage.TimedBlocks.Count
                        ? GmBlocksPage.TimedBlocks[blockType.SelectedIndex].Type
                        : GameMasterBlocks.Normal;
                    var length = checks.Number(minutes, Loc.T(Str.GmBlocksPageMinutes), 1, uint.MaxValue);
                    var name = Guild(checks);
                    var why = checks.Text(reason, Loc.T(Str.GmBlocksPageTheReason), GameMasterFrames.MemoLength, required: false);
                    string[] head = [type.ToString(CultureInfo.InvariantCulture), length, name];
                    return why.Length == 0 ? head : [.. head, why];
                }, arguments => new GmConfirm(Loc.F(Str.GmWorldPagesBlockTheOnlineMembersOf, arguments[2]), Loc.F(Str.GmBlocksPageForMinuteS, arguments[1]), Loc.T(Str.GmBlocksPageBlock))),
                kit.Tool(Loc.T(Str.GmWorldPagesDissolveTheGuild), "guild-dissolve", checks => [Guild(checks)],
                    arguments => new GmConfirm(Loc.F(Str.GmWorldPagesDissolve, arguments[0]), Loc.T(Str.GmWorldPagesTheGuildIsGoneFor), Loc.T(Str.GmWorldPagesDissolve2)))));

        var gamesSection = GmKit.Section(
            Loc.T(Str.GmWorldPagesGuildGames),
            Loc.T(Str.GmWorldPagesLetsGuildsMakeAndJoin),
            GmKit.Line(
                kit.Tool(Loc.T(Str.GmWorldPagesShowTheSwitch), "guild-games", _ => []),
                kit.Tool(Loc.T(Str.GmWorldPagesOpenGuildGames), "guild-games", _ => ["on"]),
                kit.Tool(Loc.T(Str.GmWorldPagesCloseGuildGames), "guild-games", _ => ["off"], _ => new GmConfirm(Loc.T(Str.GmWorldPagesCloseGuildGames2), Loc.T(Str.GmWorldPagesGuildsCanNoLongerMake), Loc.T(Str.GmPlayersPageClose)))));

        var guildId = GmKit.Box(Loc.T(Str.GmWorldPagesGuildId), 100);
        var flag = GmKit.Box(Loc.T(Str.GmWorldPagesFlagEmptyToRead), 140);
        var flagSection = GmKit.Section(
            Loc.T(Str.GmWorldPagesGuildGameRoomFlag),
            Loc.T(Str.GmWorldPagesReadsOrSetsTheGm),
            GmKit.Line(
                GmKit.Field(Loc.T(Str.GmWorldPagesGuildId), guildId),
                GmKit.Field(Loc.T(Str.GmWorldPagesFlagTo), flag),
                kit.Tool(Loc.T(Str.GmWorldPagesReadOrSet), "guild-room-flag", checks =>
                {
                    var id = checks.Number(guildId, Loc.T(Str.GmWorldPagesTheGuildId), 0, uint.MaxValue);
                    return (flag.Text ?? "").Trim().Length == 0 ? [id] : [id, checks.Number(flag, Loc.T(Str.GmWorldPagesTheFlag), 0, byte.MaxValue)];
                })));

        return new GmTabs(
            guildSection,
            new GmTab(Loc.T(Str.GmWorldPagesMoveTheMembers), moveSection),
            new GmTab(Loc.T(Str.GmWorldPagesGuildMemos), memoSection),
            new GmTab(Loc.T(Str.GmWorldPagesBlockOrDissolve), blockSection),
            new GmTab(Loc.T(Str.GmWorldPagesGuildGames), gamesSection),
            new GmTab(Loc.T(Str.GmWorldPagesGuildGameRoomFlag), flagSection));
    }
}
