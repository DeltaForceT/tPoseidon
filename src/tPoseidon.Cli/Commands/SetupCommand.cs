using System.Globalization;
using Npgsql;
using tPoseidon.Core.Data;
using tPoseidon.Cli.Terminal;
using tPoseidon.Hosting;
using tPoseidon.Hosting.ClientScan;
using tPoseidon.Hosting.Database;
using tPoseidon.Hosting.Servers;

namespace tPoseidon.Cli.Commands;

internal sealed class SetupCommand
{
    private const int DefaultPostgresPort = 5432;

    private readonly InstallPaths _paths;
    private readonly CommandLine _commandLine;
    private readonly Prompt _prompt;

    public SetupCommand(InstallPaths paths, CommandLine commandLine, Prompt prompt)
    {
        _paths = paths;
        _commandLine = commandLine;
        _prompt = prompt;
    }

    public async Task<int> RunAsync(CancellationToken ct)
    {
        _commandLine.RejectUnknown(
            "client", "audience", "public-ip",
            "db-host", "db-port", "db-name", "db-admin-user", "db-admin-password", "db-user", "db-password",
            "admin-user", "admin-password", "play-account", "cash", "cash-start", "guild-coins", "character-slots");
        var settings = HostSettings.Load(_paths) ?? new HostSettings();

        Console.WriteLine(Loc.F(CliStr.CliSetupCommandTposeidonSetup, VersionCommand.Current));
        Console.WriteLine(Loc.F(CliStr.CliSetupCommandFolder, _paths.Root));
        Console.WriteLine();

        var supervisor = new ServerSupervisor(_paths, settings);
        if (supervisor.AnyRunning())
        {
            throw new CliException(Loc.T(CliStr.CliSetupCommandTheServersAreRunningRun));
        }

        AskClientFolder(settings);
        AskNetwork(settings);
        AskCash(settings);
        AskGuildCoins(settings);
        AskCharacterSlots(settings);
        await ConfigureDatabaseAsync(settings, ct).ConfigureAwait(false);
        settings.Save(_paths);

        Console.WriteLine();
        Console.WriteLine(Loc.T(CliStr.CliSetupCommandGameData));
        ServerDataStep.Run(_paths, settings, new ConsoleProgress<StepProgress>(step => Console.WriteLine("   " + step.Message)));

        Console.WriteLine();
        Console.WriteLine(Loc.T(CliStr.CliSetupCommandDatabaseTables));
        await DatabaseAdmin.ApplyMigrationsAsync(_paths, settings.Database, null, ct).ConfigureAwait(false);
        Console.WriteLine(Loc.T(CliStr.CliSetupCommandUpToDate));
        CreateAccount(settings);

        settings.Save(_paths);
        Console.WriteLine();
        Console.WriteLine(Loc.F(CliStr.CliSetupCommandSavedItHoldsTheDatabase, _paths.SettingsFile));
        Console.WriteLine();
        Console.WriteLine(Loc.T(CliStr.CliSetupCommandNextTposeidonStart));
        return 0;
    }

    private void AskClientFolder(HostSettings settings)
    {
        Console.WriteLine(Loc.T(CliStr.CliSetupCommandGameClient));
        Console.WriteLine(Loc.T(CliStr.CliSetupCommandTposeidonReadsTheGameData));
        var given = _commandLine.Option("client");
        while (true)
        {
            var folder = given ?? _prompt.Ask(Loc.T(CliStr.CliSetupCommandClientFolder), settings.ClientFolder);
            given = null;
            if (string.IsNullOrWhiteSpace(folder))
            {
                if (!_prompt.Interactive)
                {
                    throw new CliException(Loc.T(CliStr.CliSetupCommandNoClientFolderGivenPass));
                }

                continue;
            }

            var full = Path.GetFullPath(folder.Trim().Trim('"'));
            var check = ClientFolder.Check(full);
            if (check.Ok)
            {
                settings.ClientFolder = full;
                settings.ClientExecutable = check.Executable;
                Console.WriteLine(Loc.F(CliStr.CliSetupCommandFoundTheClient, check.Executable));
                ScanClient(settings, full);
                Console.WriteLine();
                return;
            }

            var problems = Loc.F(CliStr.CliSetupCommandThatDoesNotLookLike, string.Join("; ", check.Problems));
            if (!_prompt.Interactive)
            {
                throw new CliException(problems);
            }

            Console.WriteLine("   " + problems);
        }
    }

    private void ScanClient(HostSettings settings, string folder)
    {
        Console.WriteLine(Loc.T(CliStr.CliSetupCommandCheckingThatTheClientHas));
        var context = new ClientScanContext(folder, settings.Launch.EffectiveService, null, 0, libConfigCopy: () => ServerClientData.Ensure(_paths, settings));
        if (ServerClientData.ClientChanged(settings))
        {
            ServerClientData.Ensure(_paths, settings);
            Console.WriteLine(Loc.F(CliStr.CliSetupCommandTheServerKeepsItsOwn, ServerClientData.RestoreClient(settings).Message));
        }

        var report = ClientScanner.Default.Scan(context);
        ClientCommand.Print(report);
        if (report.FixableIds.Count == 0 || !_prompt.Confirm(Loc.T(CliStr.CliSetupCommandFixTheseNowEachFix), defaultValue: true))
        {
            return;
        }

        ClientCommand.Print(ClientScanner.Default.Fix(context, report.FixableIds));
    }

    private void AskNetwork(HostSettings settings)
    {
        Console.WriteLine(Loc.T(CliStr.CliSetupCommandWhoWillPlay));
        var audience = ParseAudience(_commandLine.Option("audience")) ?? _prompt.Choose(
            Loc.T(CliStr.CliSetupCommandWhoConnectsToThisServer),
            new (PlayerAudience, string)[]
            {
                (PlayerAudience.Local, Loc.T(CliStr.CliSetupCommandOnlyThisComputer)),
                (PlayerAudience.Lan, Loc.T(CliStr.CliSetupCommandComputersOnMyLocalNetwork)),
                (PlayerAudience.Internet, Loc.T(CliStr.CliSetupCommandPlayersOverTheInternet)),
            },
            settings.Network.Audience);
        settings.Network.Audience = audience;

        var givenAddress = _commandLine.Option("public-ip");
        settings.Network.PublicAddress = audience switch
        {
            PlayerAudience.Local => NetworkAddresses.Loopback,
            PlayerAudience.Lan => givenAddress ?? _prompt.Ask(Loc.T(CliStr.CliSetupCommandAddressOfThisComputerOn), NetworkAddresses.DefaultLan(settings)),
            PlayerAudience.Internet => givenAddress ?? _prompt.Ask(Loc.T(CliStr.CliSetupCommandPublicAddressPlayersConnectTo), settings.Network.Audience == PlayerAudience.Internet ? settings.Network.PublicAddress : ""),
            _ => throw new CliException(Loc.F(CliStr.CliSetupCommandUnknownAudience, audience)),
        };
        if (string.IsNullOrWhiteSpace(settings.Network.PublicAddress))
        {
            throw new CliException(Loc.T(CliStr.CliSetupCommandNoPublicAddressGivenPass));
        }

        if (audience == PlayerAudience.Local)
        {
            Console.WriteLine(Loc.T(CliStr.CliSetupCommandOnlyThisComputerTheServers));
        }
        else
        {
            Console.WriteLine(Loc.F(CliStr.CliSetupCommandPlayersConnectToOpenThese, settings.Network.PublicAddress, (audience == PlayerAudience.Internet ? Loc.T(CliStr.CliSetupCommandAndForwardThemOnYour) : "")));
            Console.WriteLine("   " + string.Join(", ", ServerCatalog.PlayerFacingPorts(settings)));
        }

        Console.WriteLine();
    }

    private void AskCash(HostSettings settings)
    {
        Console.WriteLine(Loc.T(CliStr.CliSetupCommandItemShopCashAHosting));
        var given = _commandLine.Option("cash")?.Trim().ToLowerInvariant();
        var mode = given ?? _prompt.Choose(
            Loc.T(CliStr.CliSetupCommandHowShouldTheItemShop),
            new (string, string)[]
            {
                ("free", Loc.T(CliStr.CliSetupCommandFreeEveryItemCostsNothing)),
                ("balance", Loc.T(CliStr.CliSetupCommandBalanceEachAccountHasCash)),
                ("disabled", Loc.T(CliStr.CliSetupCommandDisabledTheShopCanBe)),
            },
            settings.ShopCash);
        if (mode is not ("free" or "balance" or "disabled"))
        {
            throw new CliException(Loc.F(CliStr.CliSetupCommandCashMustBeFreeBalance, mode));
        }

        settings.ShopCash = mode;
        if (mode == "balance")
        {
            var start = _commandLine.Option("cash-start") ?? _prompt.Ask(Loc.T(CliStr.CliSetupCommandCashEveryAccountStartsWith), settings.ShopStartingCash.ToString(CultureInfo.InvariantCulture));
            settings.ShopStartingCash = long.TryParse(start, NumberStyles.Integer, CultureInfo.InvariantCulture, out var amount) && amount >= 0
                ? amount
                : throw new CliException(Loc.F(CliStr.CliCashCommandIsNotAnAmount, start));
        }

        Console.WriteLine();
    }

    private void AskGuildCoins(HostSettings settings)
    {
        Console.WriteLine(Loc.T(CliStr.CliSetupCommandGuildCoinsTheOriginalServers));
        var given = _commandLine.Option("guild-coins") ?? _prompt.Ask(Loc.T(CliStr.CliSetupCommandCoinsAGuildEarnsFor), settings.GuildCoinsPerWin.ToString(CultureInfo.InvariantCulture));
        settings.GuildCoinsPerWin = int.TryParse(given, NumberStyles.None, CultureInfo.InvariantCulture, out var coins) && GuildCoinRules.IsValid(coins)
            ? coins
            : throw new CliException(Loc.F(CliStr.CliSetupCommandIsNotANumberOf, given, GuildCoinRules.MaxPerWin));
        Console.WriteLine();
    }

    private void AskCharacterSlots(HostSettings settings)
    {
        Console.WriteLine(Loc.F(CliStr.CliSetupCommandCharacterSlotsTheOriginalServers, CharacterSlotRules.Default, CharacterSlotRules.Max));
        var given = _commandLine.Option("character-slots") ?? _prompt.Ask(Loc.T(CliStr.CliSetupCommandCharactersEachAccountCanHave), settings.CharacterSlots.ToString(CultureInfo.InvariantCulture));
        settings.CharacterSlots = int.TryParse(given, NumberStyles.None, CultureInfo.InvariantCulture, out var slots) && CharacterSlotRules.IsValid(slots)
            ? slots
            : throw new CliException(Loc.F(CliStr.CliSetupCommandIsNotANumberOf2, given, CharacterSlotRules.Min, CharacterSlotRules.Max));
        Console.WriteLine();
    }

    private async Task ConfigureDatabaseAsync(HostSettings settings, CancellationToken ct)
    {
        Console.WriteLine(Loc.T(CliStr.CliSetupCommandDatabase));
        Console.WriteLine(Loc.F(CliStr.CliSetupCommandTposeidonStoresAccountsAndCharacters, DatabaseAdmin.MinimumMajorVersion));
        Console.WriteLine(Loc.T(CliStr.CliSetupCommandIfItIsnTInstalled));

        var previous = string.IsNullOrEmpty(settings.Database.Connection)
            ? new NpgsqlConnectionStringBuilder { Host = "localhost", Port = DefaultPostgresPort }
            : new NpgsqlConnectionStringBuilder(settings.Database.Connection);
        var host = _commandLine.Option("db-host") ?? _prompt.Ask(Loc.T(CliStr.CliSetupCommandPostgresqlHost), previous.Host ?? "localhost");
        var port = ParsePort(_commandLine.Option("db-port") ?? _prompt.Ask(Loc.T(CliStr.CliSetupCommandPostgresqlPort), previous.Port.ToString(CultureInfo.InvariantCulture)));
        var databaseName = _commandLine.Option("db-name") ?? _prompt.Ask(Loc.T(CliStr.CliSetupCommandDatabaseName), previous.Database ?? DatabaseSettings.DefaultDatabaseName);

        var existingLogin = _commandLine.Option("db-user");
        var useExistingLogin = existingLogin is not null
            || (_commandLine.Option("db-admin-user") is null && _prompt.Interactive && _prompt.Confirm(Loc.T(CliStr.CliSetupCommandDoYouAlreadyHaveA), defaultValue: false));
        if (useExistingLogin)
        {
            var user = existingLogin ?? _prompt.Ask(Loc.T(CliStr.CliSetupCommandLogin), previous.Username ?? DatabaseSettings.DefaultAppLogin);
            var password = _commandLine.Option("db-password") ?? _prompt.AskSecret(Loc.T(CliStr.CliSetupCommandPassword));
            var connection = new NpgsqlConnectionStringBuilder { Host = host, Port = port, Database = databaseName, Username = user, Password = password }.ConnectionString;
            var version = await DatabaseAdmin.CheckServerAsync(connection, ct).ConfigureAwait(false);
            Console.WriteLine(Loc.F(CliStr.CliSetupCommandConnectedToPostgresql, version.Major, version.Minor));
            settings.Database.Connection = connection;
            return;
        }

        Console.WriteLine(Loc.T(CliStr.CliSetupCommandTposeidonWillCreateItsOwn));
        var adminUser = _commandLine.Option("db-admin-user") ?? _prompt.Ask(Loc.T(CliStr.CliSetupCommandAdminLogin), "postgres");
        var adminPassword = _commandLine.Option("db-admin-password") ?? _prompt.AskSecret(Loc.F(CliStr.CliSetupCommandPasswordFor, adminUser));
        var admin = DatabaseAdmin.AdminConnection(host, port, adminUser, adminPassword);
        var serverVersion = await DatabaseAdmin.CheckServerAsync(admin, ct).ConfigureAwait(false);
        Console.WriteLine(Loc.F(CliStr.CliSetupCommandConnectedToPostgresql, serverVersion.Major, serverVersion.Minor));

        var provisioned = await DatabaseAdmin.ProvisionOwnLoginAsync(admin, databaseName, ct).ConfigureAwait(false);
        settings.Database.Connection = provisioned.Connection;
        Console.WriteLine(Loc.F(CliStr.CliSetupCommandDatabaseAndLoginAreReady, databaseName, provisioned.Login));
    }

    private void CreateAccount(HostSettings settings)
    {
        Console.WriteLine();
        Console.WriteLine(Loc.T(CliStr.CliSetupCommandYourGameAccount));
        var username = (_commandLine.Option("admin-user") ?? _prompt.Ask(Loc.T(CliStr.CliSetupCommandAccountName), "admin")).Trim();
        if (username.Length == 0)
        {
            throw new CliException(Loc.T(CliStr.CliSetupCommandTheAccountNameCannotBe));
        }

        var password = _commandLine.Option("admin-password")
            ?? (_prompt.Interactive ? AskNewPassword(Loc.T(CliStr.CliSetupCommandPasswordLeaveEmptyToKeep)) : null);

        var result = DatabaseAdmin.EnsureAccount(settings.Database, username, string.IsNullOrEmpty(password) ? null : password);
        Console.WriteLine(result.Created
            ? Loc.F(CliStr.CliSetupCommandCreatedAccount, username)
            : Loc.F(CliStr.CliSetupCommandAccountAlreadyExistsKeptIts, username));
        ChoosePlayAccount(settings, username);
        Console.WriteLine(Loc.T(CliStr.CliSetupCommandToMakeOneOfIts));
        Console.WriteLine(Loc.T(CliStr.CliSetupCommandTposeidonGmCharacterName));
    }

    private void ChoosePlayAccount(HostSettings settings, string created)
    {
        Console.WriteLine();
        Console.WriteLine(Loc.T(CliStr.CliSetupCommandPlayLogsInWithThis));
        var wanted = (_commandLine.Option("play-account") ?? _prompt.Ask(Loc.T(CliStr.CliSetupCommandPlayLogsInWith), created)).Trim();
        var directory = new DatabaseAccountDirectory(settings.Database);
        if (directory.Find(wanted) is null)
        {
            if (!_prompt.Interactive || !_prompt.Confirm(Loc.F(CliStr.CliSetupCommandThereIsNoAccountNamed, wanted), defaultValue: true))
            {
                throw new CliException(Loc.F(CliStr.CliSetupCommandThereIsNoAccountNamed2, wanted));
            }

            DatabaseAdmin.EnsureAccount(settings.Database, wanted, AskNewPassword(Loc.F(CliStr.CliSetupCommandPasswordFor2, wanted)));
            Console.WriteLine(Loc.F(CliStr.CliSetupCommandCreatedAccount, wanted));
        }

        var chosen = PlayAccount.Choose(settings, directory, wanted);
        Console.WriteLine(Loc.F(CliStr.CliSetupCommandPlayLogsInWithChange, chosen));
    }

    private string AskNewPassword(string question)
    {
        while (true)
        {
            var password = _prompt.AskSecret(question);
            if (password.Length == 0 || _prompt.AskSecret(Loc.T(CliStr.CliSetupCommandSamePasswordAgain)) == password)
            {
                return password;
            }

            Console.WriteLine(Loc.T(CliStr.CliSetupCommandThePasswordsDidNotMatch));
        }
    }

    private static int ParsePort(string value) =>
        int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var port) && port is > 0 and < 65536
            ? port
            : throw new CliException(Loc.F(CliStr.CliSetupCommandIsNotAPortNumber, value));

    private static PlayerAudience? ParseAudience(string? value) => value?.Trim().ToUpperInvariant() switch
    {
        null => null,
        "LOCAL" => PlayerAudience.Local,
        "LAN" => PlayerAudience.Lan,
        "INTERNET" => PlayerAudience.Internet,
        _ => throw new CliException(Loc.F(CliStr.CliSetupCommandAudienceMustBeLocalLan, value)),
    };
}
