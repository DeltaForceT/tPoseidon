using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using tPoseidon.Core.Data;
using tPoseidon.Core.Net.Social;
using tPoseidon.Hosting.GameMaster;

namespace tPoseidon.Panel;

public static class GmAccountsPage
{
    public static Control Build(GmKit kit, Action<string> useForLogin)
    {
        ArgumentNullException.ThrowIfNull(kit);
        ArgumentNullException.ThrowIfNull(useForLogin);
        var model = kit.Model;
        var registered = new StackPanel { Spacing = 2 };
        var character = GmKit.Box(Loc.T(Str.GmAdminPagesCharacterName), 200);
        var address = GmKit.Box(Loc.T(Str.GmAdminPagesIpAddress), 140, GmAccounts.LocalPermitIp);
        model.CharacterChosen += chosen => character.Text = chosen;

        async Task ShowAsync()
        {
            var entries = await model.GameMastersAsync().ConfigureAwait(true);
            registered.Children.Clear();
            if (entries.Count == 0)
            {
                registered.Children.Add(Tokens.Caption(Loc.T(Str.GmAdminPagesNoGmCharacterIsRegistered)));
            }

            foreach (var entry in entries)
            {
                registered.Children.Add(Row(kit, entry, useForLogin, ShowAsync));
            }
        }

        var registerSection = GmKit.Section(
            Loc.T(Str.GmAdminPagesRegisterAGmCharacter),
            Loc.T(Str.GmAdminPagesMakesTheCharacterItsAccount),
            GmKit.Line(
                GmKit.Field(Loc.T(Str.GmAdminPagesCharacter), character),
                GmKit.Field(Loc.T(Str.GmAdminPagesGmLoginAllowedFrom), address),
                kit.Accounts(Loc.T(Str.GmAdminPagesRegister), GmAccounts.RegisterName, checks =>
                {
                    var name = checks.Text(character, Loc.T(Str.GmAdminPagesTheCharacterName));
                    var ip = checks.Text(address, Loc.T(Str.GmAdminPagesTheAddress));
                    checks.Require(ip.Length == 0 || GmAccounts.IsPermitAddress(ip), address, Loc.T(Str.GmAdminPagesTheAddressMustBeAn));
                    return [name, ip];
                }, arguments => book => GmAccounts.Register(book, arguments[0], arguments[1]), done: async _ => await ShowAsync().ConfigureAwait(true), primary: true),
                kit.Accounts(Loc.T(Str.GmAdminPagesUnregister), GmAccounts.UnregisterName, checks => [checks.Text(character, Loc.T(Str.GmAdminPagesTheCharacterName))],
                    arguments => book => GmAccounts.Unregister(book, arguments[0]),
                    arguments => new GmConfirm(Loc.F(Str.GmAdminPagesTakeGmAwayFrom, arguments[0]), Loc.T(Str.GmAdminPagesItsGmLoginAddressesAre), Loc.T(Str.GmAdminPagesUnregister)),
                    async _ => await ShowAsync().ConfigureAwait(true))));

        var refresh = GmKit.Plain(Loc.T(Str.GmAdminPagesRefresh));
        refresh.Click += async (_, _) => await ShowAsync().ConfigureAwait(true);
        var registeredSection = GmKit.Section(
            Loc.T(Str.GmAdminPagesRegisteredGmCharacters),
            null,
            registered,
            GmKit.Line(refresh, kit.Accounts(Loc.T(Str.GmAdminPagesListInTheResults), GmAccounts.ListName, _ => [], _ => GmAccounts.List)));
        var page = new StackPanel { Spacing = 10, Children = { registeredSection, registerSection } };
        page.AttachedToVisualTree += async (_, _) => await ShowAsync().ConfigureAwait(true);
        return page;
    }

    public static Control BuildMine(GmKit kit)
    {
        ArgumentNullException.ThrowIfNull(kit);
        var eagleSection = GmKit.Section(
            Loc.T(Str.GmAdminPagesGmInTheGame),
            Loc.T(Str.GmAdminPagesTurnsTheConnectedGmCharacter),
            GmKit.Line(
                kit.Tool(Loc.T(Str.GmAdminPagesLogMyGmInAs), "game-flag", _ => ["on"], primary: true),
                kit.Tool(Loc.T(Str.GmAdminPagesFlyingForm), "fly", _ => ["on"]),
                kit.Tool(Loc.T(Str.GmAdminPagesWalkingForm), "fly", _ => ["off"]),
                kit.Tool(Loc.T(Str.GmAdminPagesLogMyGmOut), "game-flag", _ => ["off"])));

        var speed = GmKit.Choice([Loc.T(Str.GmAdminPagesNormal), "2", "3", "4"], 110);
        var speedSection = GmKit.Section(
            Loc.T(Str.GmAdminPagesSpeedImmortalAndInvisible),
            Loc.T(Str.GmAdminPagesTheseChangeTheConnectedGm),
            GmKit.Line(
                GmKit.Field(Loc.T(Str.GmAdminPagesSpeed), speed),
                kit.Tool(Loc.T(Str.GmAdminPagesSetSpeed), "speed", _ => [Text((byte)(Math.Max(0, speed.SelectedIndex) + 1))]),
                kit.Tool(Loc.T(Str.GmAdminPagesImmortalOn), "immortal", _ => ["on"]),
                kit.Tool(Loc.T(Str.GmAdminPagesImmortalOff), "immortal", _ => ["off"]),
                kit.Tool(Loc.T(Str.GmAdminPagesInvisibleOn), "invisible", _ => ["on"]),
                kit.Tool(Loc.T(Str.GmAdminPagesInvisibleOff), "invisible", _ => ["off"])));

        return new GmTabs(null, new GmTab(Loc.T(Str.GmAdminPagesYourGmInTheGame), eagleSection, speedSection));
    }

    private static string Text(byte value) => value.ToString(CultureInfo.InvariantCulture);

    private static Border Row(GmKit kit, GmCharacterEntry entry, Action<string> useForLogin, Func<Task> reload)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("180,*,Auto,Auto") };
        var name = new TextBlock { Text = entry.CharacterName, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        var detail = Tokens.Caption(Loc.F(Str.GmAdminPagesAccountGmLoginFromSince, entry.AccountName, (entry.PermittedIps.Count == 0 ? Loc.T(Str.GmAdminPagesNoAddress) : string.Join(", ", entry.PermittedIps)), entry.CreatedAt.ToLocalTime()));
        detail.TextTrimming = TextTrimming.CharacterEllipsis;
        var use = GmKit.Plain(Loc.T(Str.GmAdminPagesUseToConnect));
        use.Margin = new Thickness(6, 0, 0, 0);
        use.Click += (_, _) => useForLogin(entry.CharacterName);
        var remove = kit.Accounts(Loc.T(Str.GmAdminPagesUnregister), GmAccounts.UnregisterName, _ => [entry.CharacterName],
            arguments => book => GmAccounts.Unregister(book, arguments[0]),
            arguments => new GmConfirm(Loc.F(Str.GmAdminPagesTakeGmAwayFrom, arguments[0]), Loc.T(Str.GmAdminPagesItsGmLoginAddressesAre), Loc.T(Str.GmAdminPagesUnregister)),
            async _ => await reload().ConfigureAwait(true));
        remove.Margin = new Thickness(6, 0, 0, 0);
        Grid.SetColumn(detail, 1);
        Grid.SetColumn(use, 2);
        Grid.SetColumn(remove, 3);
        grid.Children.Add(name);
        grid.Children.Add(detail);
        grid.Children.Add(use);
        grid.Children.Add(remove);
        return new Border { Background = Tokens.Surface0, CornerRadius = new CornerRadius(4), Padding = new Thickness(8, 4), Child = grid };
    }
}

public static class GmHelpPage
{
    public static Control Build(GmKit kit)
    {
        ArgumentNullException.ThrowIfNull(kit);
        var page = new StackPanel { Spacing = 10 };
        var chat = new StackPanel { Spacing = 2 };
        page.Children.Add(GmKit.Section(
            Loc.T(Str.GmAdminPagesGmChatCommandsInGame),
            Loc.T(Str.GmAdminPagesTheKrClientHasNo),
            chat));
        page.AttachedToVisualTree += async (_, _) =>
        {
            if (chat.Children.Count > 0)
            {
                return;
            }

            var catalog = await kit.Model.CatalogAsync().ConfigureAwait(true);
            foreach (var command in catalog.ChatCommands)
            {
                chat.Children.Add(Entry(command.Typed, command.Description, true));
            }
        };

        var tools = new StackPanel { Spacing = 2 };
        foreach (var command in GameMasterToolCommands.All)
        {
            tools.Children.Add(Entry($"{command.Name} {command.Arguments}".TrimEnd(), command.Description, true));
        }

        page.Children.Add(GmKit.Section(
            Loc.T(Str.GmAdminPagesToolCommands),
            Loc.T(Str.GmAdminPagesEverythingInThisWindowRuns),
            tools));

        var admin = new StackPanel { Spacing = 2 };
        foreach (var line in GmAccounts.Help.Concat(GmPenalties.Help).Concat(GmMembership.Help))
        {
            admin.Children.Add(new TextBlock { Text = line, FontFamily = Tokens.MonoFont, FontSize = 11.5, Foreground = Tokens.TextSecondary });
        }

        page.Children.Add(GmKit.Section(Loc.T(Str.GmAdminPagesDatabaseCommands), Loc.T(Str.GmAdminPagesTheseChangeTheDatabaseDirectly), admin));
        return page;
    }

    private static Grid Entry(string usage, string description, bool available)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("320,*"), Margin = new Thickness(0, 1) };
        var left = new SelectableTextBlock { Text = usage, FontFamily = Tokens.MonoFont, FontSize = 11.5, Foreground = available ? Tokens.Accent : Tokens.TextMuted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 12, 0) };
        var right = new TextBlock { Text = description, Foreground = Tokens.TextSecondary, FontSize = Tokens.FontSizeCaption, TextWrapping = TextWrapping.Wrap };
        Grid.SetColumn(right, 1);
        grid.Children.Add(left);
        grid.Children.Add(right);
        return grid;
    }
}
