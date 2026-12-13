using tPoseidon.Cli.Terminal;
using tPoseidon.Core.Net.Social;
using tPoseidon.Hosting;
using tPoseidon.Hosting.GameMaster;

namespace tPoseidon.Cli.Commands;

internal static class GmCommand
{
    public static int Run(InstallPaths paths, CommandLine commandLine, Prompt prompt)
    {
        var subcommand = commandLine.Positionals.Count > 0 ? commandLine.Positionals[0] : null;
        if (subcommand is null)
        {
            if (commandLine.Option("character") is null)
            {
                return Help();
            }

            subcommand = GmAccounts.RegisterName;
        }

        switch (subcommand)
        {
            case GmAccounts.RegisterName:
                return Register(paths, commandLine);
            case GmAccounts.UnregisterName:
                return Unregister(paths, commandLine);
            case GmAccounts.ListName:
                commandLine.RejectUnknown();
                return Print(GmAccounts.List(new DatabaseGmAccountBook(CommandSupport.LoadSettings(paths).Database)));
        }

        if (GmPenalties.Handles(subcommand))
        {
            commandLine.RejectUnknown();
            var settings = CommandSupport.LoadSettings(paths);
            return Print(GmPenalties.Run(new DatabasePenaltyBook(settings.Database), subcommand, commandLine.Positionals.Skip(1).ToList()));
        }

        if (subcommand == GmMembership.Name)
        {
            commandLine.RejectUnknown();
            return Print(GmMembership.Run(new DatabaseMembershipBook(CommandSupport.LoadSettings(paths).Database), commandLine.Positionals.Skip(1).ToList()));
        }

        var command = GameMasterToolCommands.Find(subcommand)
            ?? throw new CliException(Loc.F(CliStr.CliGmCommandUnknownGmCommandRunTposeidon, subcommand));
        return RunTool(paths, commandLine, prompt, command);
    }

    public static int Help()
    {
        Console.WriteLine(Loc.T(CliStr.CliGmCommandTposeidonGmCommandArgumentsOptions));
        Console.WriteLine();
        Console.WriteLine(Loc.T(CliStr.CliGmCommandGameMasterToolsRegisterPrepares));
        Console.WriteLine(Loc.T(CliStr.CliGmCommandCharacterThroughTheSystemServer));
        Console.WriteLine();
        Console.WriteLine(Loc.T(CliStr.CliGmCommandCommands));
        foreach (var line in GmAccounts.Help.Concat(GmPenalties.Help).Concat(GmMembership.Help))
        {
            Console.WriteLine(line);
        }

        foreach (var command in GameMasterToolCommands.All)
        {
            Console.WriteLine($"  {command.Name,-20} {command.Arguments}");
            Console.WriteLine($"                       {command.Description}");
            Console.WriteLine($"                       {command.Example}");
        }

        Console.WriteLine();
        Console.WriteLine(Loc.T(CliStr.CliGmCommandOptionsForEveryCommandExcept));
        Console.WriteLine(Loc.T(CliStr.CliGmCommandGmCharacterTheRegisteredGm));
        Console.WriteLine(Loc.T(CliStr.CliGmCommandPasswordSecretTheAccountS));
        Console.WriteLine(Loc.F(CliStr.CliGmCommandHostAddressSystemServerAddress, GmToolEndpoint.LocalHost));
        Console.WriteLine(Loc.T(CliStr.CliGmCommandPortNumberSystemServerPort));
        Console.WriteLine(Loc.T(CliStr.CliGmCommandHomeFolderTposeidonFolderDefault));
        Console.WriteLine();
        Console.WriteLine(Loc.T(CliStr.CliGmCommandTposeidonGmCharacterNameStill));
        Console.WriteLine(Loc.T(CliStr.CliGmCommandTheControlPanelSGm));
        return 0;
    }

    private static int Register(InstallPaths paths, CommandLine commandLine)
    {
        commandLine.RejectUnknown("character", "permit-ip");
        var settings = CommandSupport.LoadSettings(paths);
        var character = commandLine.Option("character")?.Trim();
        if (string.IsNullOrEmpty(character))
        {
            throw new CliException(Loc.T(CliStr.CliGmCommandSayWhichCharacterTposeidonGm));
        }

        var permitIp = commandLine.Option("permit-ip")?.Trim() ?? GmAccounts.LocalPermitIp;
        if (!GmAccounts.IsPermitAddress(permitIp))
        {
            throw new CliException(Loc.F(CliStr.CliGmCommandPermitIpMustBeAn, permitIp));
        }

        return Print(GmAccounts.Register(new DatabaseGmAccountBook(settings.Database), character, permitIp));
    }

    private static int Unregister(InstallPaths paths, CommandLine commandLine)
    {
        commandLine.RejectUnknown("character");
        var settings = CommandSupport.LoadSettings(paths);
        var character = commandLine.Option("character")?.Trim();
        if (string.IsNullOrEmpty(character))
        {
            throw new CliException(Loc.T(CliStr.CliGmCommandSayWhichCharacterTposeidonGm2));
        }

        return Print(GmAccounts.Unregister(new DatabaseGmAccountBook(settings.Database), character));
    }

    private static int RunTool(InstallPaths paths, CommandLine commandLine, Prompt prompt, GameMasterToolCommand command)
    {
        commandLine.RejectUnknown("gm", "password", "host", "port");
        var settings = CommandSupport.LoadSettings(paths);
        var gm = commandLine.Option("gm")?.Trim();
        if (string.IsNullOrEmpty(gm))
        {
            throw new CliException(Loc.T(CliStr.CliGmCommandSayWhichGmCharacterTo));
        }

        var host = commandLine.Option("host")?.Trim() ?? GmToolEndpoint.LocalHost;
        var port = settings.Ports.System;
        if (commandLine.Option("port") is { } portText && !int.TryParse(portText, out port))
        {
            throw new CliException(Loc.F(CliStr.CliGmCommandPortMustBeANumber, portText));
        }

        var call = GmTool.Prepare(command, commandLine.Positionals.Skip(1).ToList());
        var password = commandLine.Option("password") ?? prompt.AskSecret(Loc.T(CliStr.CliGmCommandAccountPassword));
        if (string.IsNullOrEmpty(password))
        {
            throw new CliException(Loc.T(CliStr.CliGmCommandTheAccountPasswordIsRequired));
        }

        return Print(GmTool.RunAsync(GmToolTransport.Shared, new GmToolEndpoint(host, port, paths.KeyTable), new GmLogin(gm, password), call, CancellationToken.None)
            .GetAwaiter().GetResult());
    }

    private static int Print(GmOutcome outcome)
    {
        foreach (var line in outcome.Lines)
        {
            Console.WriteLine(line);
        }

        return outcome.ExitCode;
    }
}
