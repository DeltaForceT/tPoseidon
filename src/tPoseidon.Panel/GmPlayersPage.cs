using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using tPoseidon.Core.Data;
using tPoseidon.Core.Data.Postgres;
using tPoseidon.Core.Game.Progression;
using tPoseidon.Core.Game.Skills;
using tPoseidon.Core.Net.Social;
using tPoseidon.Hosting.GameMaster;

namespace tPoseidon.Panel;

public static class GmPlayersPage
{
    public static Control Build(GmKit kit)
    {
        ArgumentNullException.ThrowIfNull(kit);
        var model = kit.Model;
        var player = kit.Player;
        var characterId = player.CharacterId;
        string Who(GmChecks checks) => player.Who(checks);
        string MemoText(GmChecks checks, TextBox box, string label, bool required) => checks.Text(box, label, GameMasterFrames.MemoLength, required);

        var counted = GmPickers.Map(model);
        var whoSection = GmKit.Section(
            Loc.T(Str.GmPlayersPageWhoIsWhere),
            null,
            GmKit.Line(kit.Tool(Loc.T(Str.GmPlayersPageCharactersInEveryZone), "zone-counts", _ => [], primary: true)),
            counted,
            GmKit.Line(kit.Tool(Loc.T(Str.GmPlayersPageCharactersOnThisMap), "char-count", checks => [checks.Number(counted.Id, Loc.T(Str.GmPlayersPageTheMapId), 0, ushort.MaxValue)])));

        var give = GmPickers.GiveItem(model);
        var item = give.Picker;
        var count = GmKit.Box(Loc.T(Str.GmPlayersPageCount), 80, "1");
        var toBox = new CheckBox { Content = Loc.T(Str.GmPlayersPageSendToTheCashBox), IsChecked = false, VerticalAlignment = VerticalAlignment.Center };
        var hours = GmKit.Box(Loc.T(Str.GmPlayersPageHoursTimedItem), 130);
        item.Id.TextChanged += async (_, _) =>
        {
            var catalog = await model.CatalogAsync().ConfigureAwait(true);
            var choice = !give.Camp && uint.TryParse(item.Id.Text, NumberStyles.None, CultureInfo.InvariantCulture, out var chosenId) && chosenId <= int.MaxValue
                ? GmGiveItemChoice.For(catalog.Items.Find((int)chosenId))
                : GmGiveItemChoice.Unknown;
            toBox.IsEnabled = choice.BoxAvailable;
            toBox.IsChecked = choice.BoxAvailable && choice.BoxByDefault;
        };
        var hoursField = GmKit.Field(Loc.T(Str.GmBlocksPageHours), hours);
        var giveButton = kit.Tool(Loc.T(Str.GmPlayersPageGive), () => GmGiveItem.CommandFor(toBox.IsChecked == true), [GmGiveItem.BagCommand, GmGiveItem.BoxCommand], checks =>
        {
            var who = Who(checks);
            var id = checks.Number(item.Id, Loc.T(Str.GmPlayersPageTheItemId), 0, uint.MaxValue);
            var amount = checks.Number(count, Loc.T(Str.GmPlayersPageCount), 1, ushort.MaxValue);
            var boxed = toBox.IsChecked == true;
            checks.Require(GmGiveItem.HoursValid(hours.Text ?? string.Empty), hours, Loc.T(Str.GmPlayersPageTheHoursMustBeA));
            return GmGiveItem.Arguments(who, id, amount, boxed, hours.Text ?? string.Empty);
        }, primary: true);
        GameCatalog? shown = null;
        var shownCount = 0;
        var campButton = kit.Camp(Loc.T(Str.GmPlayersPageGiveToMyCamp), GmCamp.GiveName, checks =>
        {
            var who = Who(checks);
            var id = checks.Number(item.Id, Loc.T(Str.GmPlayersPageTheMyCampItemId), MyCampGifts.MinItemIndex, MyCampGifts.MaxItemIndex);
            return [who, id, checks.Number(count, Loc.T(Str.GmPlayersPageCount), MyCampGifts.MinCount, MyCampGifts.MaxCount)];
        }, arguments => gifts => GmCamp.Give(gifts, arguments[0], int.Parse(arguments[1], CultureInfo.InvariantCulture), int.Parse(arguments[2], CultureInfo.InvariantCulture)), primary: true);
        var campAllButton = kit.Camp(Loc.T(Str.GmPlayersPageGiveAllShown), GmCamp.GiveAllName, checks =>
        {
            var who = Who(checks);
            var loaded = model.CatalogAsync();
            checks.Require(loaded.IsCompletedSuccessfully, item.Search, Loc.T(Str.GmPlayersPageTheGameDataIsStill));
            var text = (item.Search.Text ?? string.Empty).Trim();
            shown = loaded.IsCompletedSuccessfully ? loaded.Result : null;
            shownCount = shown?.FindCampItems(text).Count() ?? 0;
            checks.Require(shownCount > 0, item.Search, Loc.T(Str.GmPlayersPageNoMyCampItemMatches));
            return [who, text];
        }, arguments => gifts => GmCamp.GiveMatching(gifts, shown!, arguments[0], arguments[1]), arguments => new GmConfirm(Loc.F(Str.GmPlayersPageGiveMyCampItemsTo, shownCount, arguments[0]), Loc.T(Str.GmPlayersPageEveryMyCampItemThe), Loc.T(Str.GmPlayersPageGiveAll)));
        var campStockButton = kit.Camp(Loc.T(Str.GmPlayersPageShowTheirMyCampItems), GmCamp.StockName, checks => [Who(checks)], arguments => gifts => GmCamp.Stock(gifts, arguments[0]));
        void ShowMode(bool camp)
        {
            toBox.IsVisible = !camp;
            hoursField.IsVisible = !camp;
            giveButton.IsVisible = !camp;
            campButton.IsVisible = camp;
            campAllButton.IsVisible = camp;
            campStockButton.IsVisible = camp;
        }

        ShowMode(give.Camp);
        give.CampChanged += ShowMode;
        var giveSection = GmKit.Section(
            Loc.T(Str.GmPlayersPageGiveItem),
            Loc.T(Str.GmPlayersPagePutsTheItemsInThe),
            item,
            GmKit.Line(
                GmKit.Field(Loc.T(Str.GmPlayersPageCount), count),
                toBox,
                hoursField,
                giveButton,
                campButton,
                campAllButton,
                campStockButton));

        var skill = GmPickers.Skill(model);
        var skillLevel = GmKit.Box(Loc.T(Str.GmPickersLevel), 80, "1");
        var skillSection = GmKit.Section(
            Loc.T(Str.GmPlayersPageTeachASkill),
            Loc.T(Str.GmPlayersPageTeachesAnOnlineCharacterThe),
            skill,
            GmKit.Line(
                GmKit.Field(Loc.T(Str.GmPickersLevel), skillLevel),
                kit.Tool(Loc.T(Str.GmPlayersPageTeach), "learn-skill", checks =>
                {
                    var who = Who(checks);
                    var id = checks.Number(skill.Id, Loc.T(Str.GmPlayersPageTheSkillId), 1, ushort.MaxValue);
                    return [who, id, checks.Number(skillLevel, Loc.T(Str.GmPickersLevel), 1, SkillDefinition.HighestLevel)];
                }, primary: true)));

        var levelBox = GmKit.Box(Loc.T(Str.GmPickersLevel), 80, "50");
        var levelSection = GmKit.Section(
            Loc.T(Str.GmPlayersPageSetLevel),
            Loc.T(Str.GmPlayersPageRaisesAnOnlineCharacterTo),
            GmKit.Line(
                GmKit.Field(Loc.T(Str.GmPickersLevel), levelBox),
                kit.Tool(Loc.T(Str.GmPlayersPageSetLevel), "set-level", checks =>
                {
                    var who = Who(checks);
                    return [who, checks.Number(levelBox, Loc.T(Str.GmPickersLevel), LevelExpChart.FirstLevel, ushort.MaxValue)];
                }, arguments => new GmConfirm(Loc.F(Str.GmPlayersPageSetTheLevelOfTo, arguments[0], arguments[1]), Loc.T(Str.GmPlayersPageBonusPointsStatsGiftsAnd), Loc.T(Str.GmPlayersPageSetLevel)), primary: true)));

        var tmLevelBox = GmKit.Box(Loc.T(Str.GmPlayersPageTmLevel), 80, "50");
        var tmLevelSection = GmKit.Section(
            Loc.T(Str.GmPlayersPageSetTmLevel),
            Loc.T(Str.GmPlayersPageRaisesTmLevel),
            GmKit.Line(
                GmKit.Field(Loc.T(Str.GmPlayersPageTmLevel), tmLevelBox),
                kit.Tool(Loc.T(Str.GmPlayersPageSetTmLevel), "set-tm-level", checks =>
                {
                    var who = Who(checks);
                    return [who, checks.Number(tmLevelBox, Loc.T(Str.GmPlayersPageTmLevel), 1, TmLevelChart.LastLevel)];
                }, arguments => new GmConfirm(Loc.F(Str.GmPlayersPageSetTmLevelOfTo, arguments[0], arguments[1]), Loc.T(Str.GmPlayersPageTmPointsFollow), Loc.T(Str.GmPlayersPageSetTmLevel)), primary: true)));

        var memo = GmKit.Lines(Loc.T(Str.GmPlayersPageMemoText));
        var memoSection = GmKit.Section(
            Loc.T(Str.GmPlayersPageMemo),
            null,
            memo,
            GmKit.Line(kit.Tool(Loc.T(Str.GmPlayersPageSendMemo), "memo", checks =>
            {
                var who = Who(checks);
                return [who, MemoText(checks, memo, Loc.T(Str.GmPlayersPageTheMemo), true)];
            })));

        var reason = GmKit.Box(Loc.T(Str.GmPlayersPageReasonThePlayerReadsOptional), 320);
        var kickSection = GmKit.Section(
            Loc.T(Str.GmPlayersPageKick),
            Loc.T(Str.GmPlayersPageWithoutAReasonThePlayer),
            GmKit.Line(
                GmKit.Field(Loc.T(Str.GmBlocksPageReason), reason),
                kit.Tool(Loc.T(Str.GmPlayersPageKick), "kick", checks =>
                {
                    var who = Who(checks);
                    var why = MemoText(checks, reason, Loc.T(Str.GmBlocksPageTheReason), false);
                    return why.Length == 0 ? [who] : [who, why];
                }, arguments => new GmConfirm(Loc.F(Str.GmPlayersPageKick2, arguments[0]), arguments.Count > 1 ? Loc.F(Str.GmPlayersPageTheyReadAndAreDisconnected, arguments[1]) : Loc.T(Str.GmPlayersPageTheyAreDisconnectedAtOnce), Loc.T(Str.GmPlayersPageKick)))));

        var closeSection = GmKit.Section(
            Loc.T(Str.GmPlayersPageCloseWhatTheyOpened),
            Loc.T(Str.GmPlayersPageMyCampByNameWorks),
            GmKit.Line(
                kit.Tool(Loc.T(Str.GmPlayersPageCloseMyCamp), "remove-camp", checks => [Who(checks)], arguments => new GmConfirm(Loc.F(Str.GmPlayersPageCloseTheMyCampOf, arguments[0]), Loc.T(Str.GmPlayersPageVisitorsAreSentOut), Loc.T(Str.GmPlayersPageClose))),
                kit.Tool(Loc.T(Str.GmPlayersPageCloseMyCampById), "remove-camp-id", checks =>
                {
                    var id = checks.Text(characterId, Loc.T(Str.GmPlayersPageTheCharacterId));
                    checks.Require(id.Length == 0 || GameMasterToolCommands.TryParseCharacterId(id, out _), characterId, Loc.T(Str.GmPlayersPageTheCharacterIdMustBe));
                    return [id];
                }, arguments => new GmConfirm(Loc.F(Str.GmPlayersPageCloseTheMyCampOf2, arguments[0]), Loc.T(Str.GmPlayersPageVisitorsAreSentOut), Loc.T(Str.GmPlayersPageClose))),
                kit.Tool(Loc.T(Str.GmPlayersPageClosePersonalShop), "remove-shop", checks => [Who(checks)], arguments => new GmConfirm(Loc.F(Str.GmPlayersPageCloseThePersonalShopOf, arguments[0]), Loc.T(Str.GmPlayersPageTheShopClosesAtOnce), Loc.T(Str.GmPlayersPageClose))),
                kit.Tool(Loc.T(Str.GmPlayersPageCloseChatRoom), "remove-chat", checks => [Who(checks)], arguments => new GmConfirm(Loc.F(Str.GmPlayersPageCloseTheInstantChatRoom, arguments[0]), Loc.T(Str.GmPlayersPageEveryoneInTheRoomLeaves), Loc.T(Str.GmPlayersPageClose)))));

        var membershipSection = GmKit.Section(
            Loc.T(Str.GmPlayersPageMembership),
            Loc.T(Str.GmPlayersPageGivesTheWholeAccountThe),
            GmKit.Line(
                kit.Membership(Loc.T(Str.GmPlayersPageMakeAMember), checks => [player.AccountOf(checks), GmMembership.OnWord], primary: true),
                kit.Membership(Loc.T(Str.GmPlayersPageRemoveMembership), checks => [player.AccountOf(checks), GmMembership.OffWord])));

        var passwordBox = GmKit.Box(Loc.T(Str.GmPlayersPagePassword), 170);
        passwordBox.PasswordChar = '●';
        var passwordAgain = GmKit.Box(Loc.T(Str.GmPlayersPageSamePasswordAgain), 170);
        passwordAgain.PasswordChar = '●';
        var passwordSection = GmKit.Section(
            Loc.T(Str.GmPlayersPageSetPassword),
            Loc.T(Str.InspPasswordHint),
            GmKit.Line(
                GmKit.Field(Loc.T(Str.GmPlayersPagePassword), passwordBox),
                GmKit.Field(Loc.T(Str.GmPlayersPageAgain), passwordAgain),
                kit.PlayerAccounts(Loc.T(Str.GmPlayersPageSetPassword), GmPlayerAccounts.PasswordName, checks =>
                {
                    var account = kit.Model.Inspected?.AccountName ?? string.Empty;
                    var password = passwordBox.Text ?? string.Empty;
                    checks.Require(account.Length > 0, null, Loc.T(Str.InspNoPlayer));
                    checks.Require(GmPlayerAccounts.PasswordProblem(password) is null, passwordBox, GmPlayerAccounts.PasswordProblem(password) ?? string.Empty);
                    checks.Require(password == (passwordAgain.Text ?? string.Empty), passwordAgain, Loc.T(Str.GmPlayersPageTheTwoPasswordsAreNot));
                    return [account, password];
                }, arguments => book => GmPlayerAccounts.SetPassword(book, arguments[0], arguments[1]), arguments => new GmConfirm(Loc.F(Str.GmPlayersPageSetANewPasswordFor, arguments[0]), Loc.T(Str.GmPlayersPageTheOldPasswordStopsWorking), Loc.T(Str.GmPlayersPageSetPassword)), outcome =>
                {
                    if (outcome.Ok)
                    {
                        passwordBox.Text = string.Empty;
                        passwordAgain.Text = string.Empty;
                    }
                })));

        var (toggle, stripBody) = TopStrip(kit, whoSection);
        var head = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var header = GmInspector.Header(kit);
        toggle.VerticalAlignment = VerticalAlignment.Center;
        toggle.Margin = new Thickness(10, 0, 0, 0);
        Grid.SetColumn(toggle, 1);
        head.Children.Add(header);
        head.Children.Add(toggle);
        return new GmTabs(
            new StackPanel { Spacing = 8, Children = { head, stripBody } },
            Sections(kit, giveSection, skillSection, levelSection, tmLevelSection, membershipSection, passwordSection, memoSection, kickSection, closeSection, MoveSection(kit, Who))
                .Concat(GmInspectorExtraSections.For(kit))
                .Select(section => new GmTab(section.Title, section.Build(kit)))
                .ToArray());
    }

    public static IReadOnlyList<GmInspectorSection> Sections(GmKit kit, Border give, Border skill, Border level, Border tmLevel, Border membership, Border password, Border memo, Border kick, Border close, Border move)
    {
        ArgumentNullException.ThrowIfNull(kit);
        return
        [
            new("inventory", Loc.T(Str.InspTabInventory), k => [new GmItemShelf(k, InspectPlace.Bag)]),
            new("give", Loc.T(Str.GmPlayersPageGiveItem), _ => [give]),
            new("warehouse", Loc.T(Str.InspTabWarehouse), k => [Side(new GmItemShelf(k, InspectPlace.Warehouse), GmInspector.StorageGive(k, InspectPlace.Warehouse))]),
            new("bank", Loc.T(Str.InspTabBank), k => [Side(new GmItemShelf(k, InspectPlace.Bank), GmInspector.StorageGive(k, InspectPlace.Bank))]),
            new("money", Loc.T(Str.InspTabMoney), k => [GmInspector.Galders(k), GmInspector.Cash(k), GmInspector.Coupons(k)]),
            new("level", Loc.T(Str.InspTabLevel), _ => [level, tmLevel]),
            new("skills", Loc.T(Str.InspTabSkills), _ => [skill]),
            new("guardian", Loc.T(Str.InspTabGuardian), k => [GmInspector.Guardian(k)]),
            new("account", Loc.T(Str.InspTabAccount), k => [membership, GmInspector.OtherCharacters(k), password]),
            new("moderation", Loc.T(Str.InspTabModeration), _ => [memo, kick]),
            new("camp", Loc.T(Str.InspTabCamp), _ => [close]),
            new("move", Loc.T(Str.GmBlocksPageMove), _ => [move]),
        ];
    }

    private static Grid Side(Control left, Control right)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*") };
        Grid.SetColumn(right, 1);
        right.Margin = new Thickness(10, 0, 0, 0);
        grid.Children.Add(left);
        grid.Children.Add(right);
        return grid;
    }

    private static (ToggleButton Toggle, StackPanel Body) TopStrip(GmKit kit, Border whoSection)
    {
        var toggle = new ToggleButton { Content = Loc.T(Str.InspStripTitle), Height = GameSkin.ControlHeight + 4, MinHeight = 0, Padding = new Thickness(12, 0), VerticalContentAlignment = VerticalAlignment.Center, Foreground = Tokens.TextPrimary };
        toggle.Classes.Add("chip");
        var members = GmKit.Section(
            Loc.T(Str.GmPlayersPageMembership),
            Loc.T(Str.GmPlayersPageGivesTheWholeAccountThe),
            GmKit.Line(kit.Membership(Loc.T(Str.GmPlayersPageShowMembers), _ => [GmMembership.ListWord])));
        var body = new StackPanel { Spacing = 8, IsVisible = false };
        body.Children.Add(whoSection);
        body.Children.Add(members);
        body.Children.Add(AccountsSection(kit));
        toggle.IsCheckedChanged += (_, _) => body.IsVisible = toggle.IsChecked == true;
        return (toggle, body);
    }

    private static Border AccountsSection(GmKit kit)
    {
        ArgumentNullException.ThrowIfNull(kit);
        var playerName = GmKit.Box(Loc.T(Str.GmPlayersPagePlayerAccount), 170);
        var playerPassword = GmKit.Box(Loc.T(Str.GmPlayersPagePassword), 170);
        playerPassword.PasswordChar = '●';
        var playerAgain = GmKit.Box(Loc.T(Str.GmPlayersPageSamePasswordAgain), 170);
        playerAgain.PasswordChar = '●';
        void ClearPasswords(GmOutcome outcome)
        {
            if (outcome.Ok)
            {
                playerPassword.Text = string.Empty;
                playerAgain.Text = string.Empty;
            }
        }

        IReadOnlyList<string> PasswordArguments(GmChecks checks)
        {
            var typed = checks.Text(playerName, Loc.T(Str.GmBlocksPageTheAccountName));
            var password = playerPassword.Text ?? string.Empty;
            checks.Require(GmPlayerAccounts.NameProblem(typed.Trim()) is null, playerName, GmPlayerAccounts.NameProblem(typed.Trim()) ?? string.Empty);
            checks.Require(GmPlayerAccounts.PasswordProblem(password) is null, playerPassword, GmPlayerAccounts.PasswordProblem(password) ?? string.Empty);
            checks.Require(password == (playerAgain.Text ?? string.Empty), playerAgain, Loc.T(Str.GmPlayersPageTheTwoPasswordsAreNot));
            return [typed, password];
        }

        var accountsSection = GmKit.Section(
            Loc.T(Str.GmPlayersPagePlayerAccounts),
            Loc.T(Str.GmPlayersPageTheAccountsPlayersLogIn),
            GmKit.Line(
                GmKit.Field(Loc.T(Str.GmBlocksPageAccount), playerName),
                GmKit.Field(Loc.T(Str.GmPlayersPagePassword), playerPassword),
                GmKit.Field(Loc.T(Str.GmPlayersPageAgain), playerAgain)),
            GmKit.Line(
                kit.PlayerAccounts(Loc.T(Str.GmPlayersPageCreateAccount), GmPlayerAccounts.AddName, PasswordArguments, arguments => book => GmPlayerAccounts.Add(book, arguments[0], arguments[1]), arguments => new GmConfirm(Loc.F(Str.GmPlayersPageCreateTheAccount, arguments[0]), Loc.T(Str.GmPlayersPageThePlayerLogsInTo), Loc.T(Str.GmPlayersPageCreate)), ClearPasswords, primary: true),
                kit.PlayerAccounts(Loc.T(Str.GmPlayersPageSetPassword), GmPlayerAccounts.PasswordName, PasswordArguments, arguments => book => GmPlayerAccounts.SetPassword(book, arguments[0], arguments[1]), arguments => new GmConfirm(Loc.F(Str.GmPlayersPageSetANewPasswordFor, arguments[0]), Loc.T(Str.GmPlayersPageTheOldPasswordStopsWorking), Loc.T(Str.GmPlayersPageSetPassword)), ClearPasswords),
                kit.PlayerAccounts(Loc.T(Str.GmPlayersPageShowAccounts), GmPlayerAccounts.ListName, _ => [], _ => GmPlayerAccounts.List)));

        return accountsSection;
    }

    public static Control BuildAccounts(GmKit kit)
    {
        ArgumentNullException.ThrowIfNull(kit);
        var accountsSection = AccountsSection(kit);
        var couponAccount = GmKit.Box(Loc.T(Str.GmPlayersPagePlayerAccount), 170);
        var couponCount = GmKit.Box(Loc.T(Str.GmPlayersPageHowMany), 90);
        couponCount.Text = "1";
        IReadOnlyList<string> CouponArguments(GmChecks checks)
        {
            var typed = checks.Text(couponAccount, Loc.T(Str.GmBlocksPageTheAccountName));
            checks.Require(GmPlayerAccounts.NameProblem(typed.Trim()) is null, couponAccount, GmPlayerAccounts.NameProblem(typed.Trim()) ?? string.Empty);
            return [typed, checks.Number(couponCount, Loc.T(Str.GmPlayersPageHowMany), 1, CouponRules.MaxGrant)];
        }

        Button GiveCoupons(string label, CouponKind kind) =>
            kit.PlayerAccounts(label, GmPlayerAccounts.GiveCouponsName, CouponArguments, arguments => book => GmPlayerAccounts.GiveCoupons(book, arguments[0], kind, int.Parse(arguments[1], System.Globalization.CultureInfo.InvariantCulture)));

        var couponsSection = GmKit.Section(
            Loc.T(Str.GmPlayersPageCoupons),
            Loc.T(Str.GmPlayersPageCouponsAreBoughtInMyShop),
            GmKit.Line(GmKit.Field(Loc.T(Str.GmBlocksPageAccount), couponAccount), GmKit.Field(Loc.T(Str.GmPlayersPageHowMany), couponCount)),
            GmKit.Line(
                GiveCoupons(Loc.T(Str.GmPlayersPageGiveTimeCapsuleCoupons), CouponKind.TimeCapsule),
                GiveCoupons(Loc.T(Str.GmPlayersPageGiveSlotCoupons), CouponKind.Slot),
                kit.PlayerAccounts(Loc.T(Str.GmPlayersPageShowCoupons), GmPlayerAccounts.CouponsName, checks => [checks.Text(couponAccount, Loc.T(Str.GmBlocksPageTheAccountName))], arguments => book => GmPlayerAccounts.Coupons(book, arguments[0]))));

        return new GmTabs(null, new GmTab(Loc.T(Str.GmPlayersPageAccounts), accountsSection, couponsSection));
    }

    private static Border MoveSection(GmKit kit, Func<GmChecks, string> who)
    {
        var model = kit.Model;
        var map = GmPickers.Map(model);
        var other = GmKit.Box(Loc.T(Str.GmPlayersPageOtherCharacter), 200);
        string Gm(GmChecks checks)
        {
            checks.Require(model.GameMaster is not null, null, Loc.T(Str.GmPlayersPageConnectFirstYourGmCharacter));
            return model.GameMaster ?? "";
        }

        return GmKit.Section(
            Loc.T(Str.GmBlocksPageMove),
            Loc.T(Str.GmPlayersPageTeleportsChangeTheZoneSo),
            map,
            GmKit.Line(
                kit.Tool(Loc.T(Str.GmPlayersPageSendToThisMap), "teleport-zone", checks =>
                {
                    var character = who(checks);
                    return [character, checks.Number(map.Id, Loc.T(Str.GmPlayersPageTheMapId), 1, 999)];
                }, primary: true)),
            GmKit.Line(
                GmKit.Field(Loc.T(Str.GmPlayersPageNextTo), other),
                kit.Tool(Loc.T(Str.GmPlayersPageSendNextToThem), "teleport", checks =>
                {
                    var character = who(checks);
                    return [character, checks.Text(other, Loc.T(Str.GmPlayersPageTheOtherCharacter))];
                }),
                kit.Tool(Loc.T(Str.GmPlayersPageBringToMyGm), "teleport", checks =>
                {
                    var character = who(checks);
                    return [character, Gm(checks)];
                }),
                kit.Tool(Loc.T(Str.GmPlayersPageTakeMyGmToThem), "teleport", checks => [who(checks)])));
    }

}
