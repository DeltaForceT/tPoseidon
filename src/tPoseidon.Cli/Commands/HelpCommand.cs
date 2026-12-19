using tPoseidon.Core.Common;
using tPoseidon.Hosting.Servers;

namespace tPoseidon.Cli.Commands;

internal static class HelpCommand
{
    public static int Run()
    {
        Console.WriteLine(Loc.F(CliStr.CliHelpCommandTposeidon, VersionCommand.Current));
        Console.WriteLine();
        Console.WriteLine(Loc.T(CliStr.CliHelpCommandUsageTposeidonCommandOptions));
        Console.WriteLine(Loc.T(CliStr.CliHelpCommandLanguageOption));
        Console.WriteLine();
        Console.WriteLine(Loc.T(CliStr.CliGmCommandCommands));
        Console.WriteLine(Loc.T(CliStr.CliHelpCommandSetupFirstRunSetupClient));
        Console.WriteLine(Loc.T(CliStr.CliHelpCommandStartCheckTheDatabaseAnd));
        Console.WriteLine(Loc.T(CliStr.CliHelpCommandStopStopEveryServer));
        Console.WriteLine(Loc.T(CliStr.CliHelpCommandStatusShowWhatIsRunning));
        Console.WriteLine(Loc.T(CliStr.CliHelpCommandBackupBackUpTheDatabase));
        Console.WriteLine(Loc.T(CliStr.CliHelpCommandGmGameMasterToolsRun));
        Console.WriteLine(Loc.T(CliStr.CliHelpCommandAccountCreatePlayerAccountsSet));
        Console.WriteLine(Loc.T(CliStr.CliHelpCommandCashShowOrChangeAn));
        Console.WriteLine(Loc.T(CliStr.CliHelpCommandShopListAddOrRemove));
        Console.WriteLine(Loc.T(CliStr.CliHelpCommandCampListOrAddThe));
        Console.WriteLine(Loc.T(CliStr.CliHelpCommandGuildDepotShowOrSet));
        Console.WriteLine(Loc.T(CliStr.CliHelpCommandGuildCoinsShowAGuild));
        Console.WriteLine(Loc.T(CliStr.CliHelpCommandScriptsCheckOrReloadThe));
        Console.WriteLine(tPoseidon.Core.Content.ContentMessages.Text(tPoseidon.Core.Content.ContentMessages.CliHelpLine));
        Console.WriteLine(Loc.T(CliStr.CliHelpCommandSecurityConnectionGuardStatusBan));
        Console.WriteLine(Loc.T(CliStr.CliHelpCommandPlayStartTheGameClient));
        Console.WriteLine(Loc.T(CliStr.CliHelpCommandServerFileWriteTheFile));
        Console.WriteLine(Loc.T(CliStr.CliHelpCommandLauncherPublishTheUpdateFolder));
        Console.WriteLine(Loc.T(CliStr.CliHelpCommandClientScanTheGameClient));
        Console.WriteLine(Loc.T(CliStr.CliHelpCommandUpdateCheckForANew));
        Console.WriteLine(Loc.T(CliStr.CliHelpCommandVersionPrintTheVersion));
        Console.WriteLine();
        Console.WriteLine(Loc.T(CliStr.CliHelpCommandStartOptions));
        Console.WriteLine(Loc.T(CliStr.CliHelpCommandNoBackupStartWithoutThe));
        Console.WriteLine(Loc.T(CliStr.CliHelpCommandInstalledAndPostgresqlDoesNot));
        Console.WriteLine();
        Console.WriteLine("backup:");
        Console.WriteLine(Loc.T(CliStr.CliHelpCommandUsesPgDumpFromPath));
        Console.WriteLine(Loc.T(CliStr.CliHelpCommandContainerThatPublishesTheDatabase));
        Console.WriteLine();
        Console.WriteLine(Loc.T(CliStr.CliHelpCommandSetupOptionsAllOptionalSetup));
        Console.WriteLine(Loc.T(CliStr.CliHelpCommandClientFolderGameClientFolder));
        Console.WriteLine(Loc.T(CliStr.CliHelpCommandAudienceLocalLanInternetWho));
        Console.WriteLine(Loc.T(CliStr.CliHelpCommandPublicIpAddressAddressPlayers));
        Console.WriteLine(Loc.T(CliStr.CliHelpCommandDbHostHostDbPort));
        Console.WriteLine(Loc.T(CliStr.CliHelpCommandDbAdminUserLoginDb));
        Console.WriteLine(Loc.T(CliStr.CliHelpCommandDbUserLoginDbPassword));
        Console.WriteLine(Loc.T(CliStr.CliHelpCommandAdminUserNameAdminPassword));
        Console.WriteLine(Loc.T(CliStr.CliHelpCommandPlayAccountNameTheAccount));
        Console.WriteLine(Loc.T(CliStr.CliHelpCommandCashFreeBalanceDisabledCash));
        Console.WriteLine(Loc.T(CliStr.CliHelpCommandGuildCoinsAmountGuildCoins));
        Console.WriteLine(Loc.T(CliStr.CliHelpCommandCharacterSlotsCharactersEachAccount));
        Console.WriteLine();
        Console.WriteLine(Loc.T(CliStr.CliHelpCommandPlayOptions));
        Console.WriteLine(Loc.T(CliStr.CliHelpCommandAccountNameLogInWith));
        Console.WriteLine(Loc.T(CliStr.CliHelpCommandServerAddressAccountNameClient));
        Console.WriteLine(Loc.T(CliStr.CliHelpCommandPlayOnSomeoneElseS));
        Console.WriteLine(Loc.T(CliStr.CliHelpCommandServerSWebPortThen));
        Console.WriteLine();
        Console.WriteLine(Loc.T(CliStr.CliHelpCommandServerFileOptionsAllOptional));
        Console.WriteLine(Loc.T(CliStr.CliHelpCommandNameTextNoteTextColor));
        Console.WriteLine();
        Console.WriteLine(Loc.T(CliStr.CliHelpCommandGuildDepotOptions));
        Console.WriteLine(Loc.T(CliStr.CliHelpCommandGuildNameTabsShowThe));
        Console.WriteLine();
        Console.WriteLine(Loc.T(CliStr.CliHelpCommandGuildCoinsOptions));
        Console.WriteLine(Loc.T(CliStr.CliHelpCommandGuildNameAddAmountShow));
        Console.WriteLine();
        Console.WriteLine(Loc.T(CliStr.CliHelpCommandCashOptions));
        Console.WriteLine(Loc.T(CliStr.CliHelpCommandAccountNameGrantAmountAdd));
        Console.WriteLine(Loc.T(CliStr.CliHelpCommandAccountNameTakeAmount));
        Console.WriteLine();
        Console.WriteLine(Loc.T(CliStr.CliHelpCommandShopOptions));
        Console.WriteLine(Loc.T(CliStr.CliHelpCommandNoneListTheGoods));
        Console.WriteLine(Loc.T(CliStr.CliHelpCommandAddCodeNameTextItems));
        Console.WriteLine(Loc.T(CliStr.CliHelpCommandRemoveCodeRemoveGoodsGoods));
        Console.WriteLine();
        UpdateCommand.WriteHelp();
        Console.WriteLine();
        AccountCommand.WriteHelp();
        Console.WriteLine();
        Console.WriteLine(Loc.T(CliStr.CliHelpCommandCampOptions));
        Console.WriteLine(Loc.T(CliStr.CliHelpCommandCharacterNameGiveCampItem));
        Console.WriteLine();
        Console.WriteLine(Loc.T(CliStr.CliHelpCommandGmOptions));
        Console.WriteLine(Loc.T(CliStr.CliHelpCommandRegisterCharacterNamePermitIp));
        Console.WriteLine();
        ScriptsCommand.WriteHelp();
        Console.WriteLine();
        LauncherCommand.WriteHelp();
        Console.WriteLine();
        ClientCommand.WriteHelp();
        Console.WriteLine();
        Console.WriteLine(Loc.T(CliStr.CliHelpCommandCommonOptions));
        Console.WriteLine(Loc.T(CliStr.CliHelpCommandHomeFolderTposeidonFolderDefault));
        Console.WriteLine(Loc.T(CliStr.CliHelpCommandYYesAcceptTheDefaults));
        return 0;
    }

    public static int Unknown(string command)
    {
        Console.Error.WriteLine(Loc.F(CliStr.CliHelpCommandUnknownCommand, command));
        Console.Error.WriteLine(Loc.T(CliStr.CliHelpCommandRunTposeidonHelpForThe));
        return 2;
    }
}

internal static class VersionCommand
{
    public static string Current => ServerStartup.CurrentVersion;

    public static int Run()
    {
        var build = BuildIdentity.Current;
        Console.WriteLine(build.ToString());
        if (build.IsStamped && !build.IsConsistent)
        {
            Console.WriteLine(Loc.T(CliStr.CliHelpCommandTheBuildTagDoesNot));
        }

        return 0;
    }
}
