using tPoseidon.Cli.Terminal;
using tPoseidon.Hosting;
using tPoseidon.Hosting.ClientScan;

namespace tPoseidon.Cli.Commands;

internal static class ClientCommand
{
    private const string Check = "check";
    private const string Fix = "fix";
    private const string FolderOption = "client";
    private const string OnlyOption = "only";

    public static int Run(InstallPaths paths, CommandLine commandLine)
    {
        commandLine.RejectUnknown(FolderOption, OnlyOption);
        var action = commandLine.Positionals.Count > 0 ? commandLine.Positionals[0] : Check;
        if (action == ClientLanguageCommand.Action)
        {
            return ClientLanguageCommand.Run(paths, commandLine);
        }

        if (commandLine.Positionals.Count > 1)
        {
            throw new CliException(Loc.F(CliStr.CliAccountCommandUnexpectedArgument, commandLine.Positionals[1]));
        }

        var context = ContextFor(paths, commandLine.Option(FolderOption));
        return action switch
        {
            Check => RunCheck(context),
            Fix => RunFix(context, commandLine),
            _ => throw new CliException(Loc.F(CliStr.CliClientCommandUnknownClientActionUseCheck, action)),
        };
    }

    public static void WriteHelp()
    {
        Console.WriteLine(Loc.T(CliStr.CliClientCommandClientOptions));
        Console.WriteLine(Loc.T(CliStr.CliClientCommandClientCheckClientFolderScan));
        Console.WriteLine(Loc.T(CliStr.CliClientCommandClientFixClientFolderOnly));
        Console.WriteLine(Loc.T(CliStr.CliClientCommandClientFixRestoreClientFolder));
        ClientLanguageCommand.WriteHelp();
    }

    public static ClientScanContext ContextFor(InstallPaths paths, string? folderOption)
    {
        var settings = HostSettings.Load(paths);
        if (folderOption is not null)
        {
            var folder = Path.GetFullPath(folderOption.Trim().Trim('"'));
            if (settings is not null && string.Equals(Path.GetFullPath(settings.ClientFolder), folder, StringComparison.OrdinalIgnoreCase))
            {
                return ClientScanContext.For(settings, paths);
            }

            return settings is null
                ? ClientScanContext.ForFolder(folder)
                : new ClientScanContext(folder, settings.Launch.EffectiveService, settings.Network.PublicAddress, settings.Ports.Lobby, shopPort: settings.ShopEnabled ? settings.Ports.Shop : 0);
        }

        if (settings is null || string.IsNullOrWhiteSpace(settings.ClientFolder))
        {
            throw new CliException(Loc.T(CliStr.CliClientCommandNoClientFolderIsSet));
        }

        return ClientScanContext.For(settings, paths);
    }

    public static void Print(ScanReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        foreach (var finding in report.General)
        {
            Console.WriteLine($"  {Mark(finding.Status)} {finding.Message}{FixTag(report, finding)}");
        }

        foreach (var map in report.ByGroup)
        {
            Console.WriteLine();
            Console.WriteLine($"  {map.Key}");
            foreach (var finding in map)
            {
                Console.WriteLine($"    {Mark(finding.Status)} {finding.Message}{FixTag(report, finding)}");
            }
        }

        Console.WriteLine();
        Console.WriteLine("  " + report.Summary);
        foreach (var id in report.FixableIds)
        {
            Console.WriteLine(Loc.F(CliStr.CliClientCommandFixAvailable, id, report.FixTitles[id]));
        }
    }

    public static void Print(IReadOnlyList<FixResult> results)
    {
        foreach (var result in results)
        {
            Console.WriteLine($"  {result.Title}: {result.Outcome.Message}");
        }
    }

    private static int RunCheck(ClientScanContext context)
    {
        Console.WriteLine(Loc.F(CliStr.CliClientCommandClientFolder, context.ClientFolder));
        var report = ClientScanner.Default.Scan(context);
        Print(report);
        return report.Blocking ? 1 : 0;
    }

    private static int RunFix(ClientScanContext context, CommandLine commandLine)
    {
        var only = commandLine.Option(OnlyOption) is { } id ? new[] { id } : null;
        Console.WriteLine(Loc.F(CliStr.CliClientCommandClientFolder, context.ClientFolder));
        var results = commandLine.Restore
            ? ClientScanner.Default.Restore(context, only)
            : ClientScanner.Default.Fix(context, only);
        if (results.Count == 0)
        {
            Console.WriteLine(commandLine.Restore ? Loc.T(CliStr.CliClientCommandNothingToRestore) : Loc.T(CliStr.CliClientCommandNothingToFix));
            return 0;
        }

        Print(results);
        return 0;
    }

    private static string Mark(ScanStatus status) => status switch
    {
        ScanStatus.Pass => Loc.T(CliStr.CliClientCommandOk),
        ScanStatus.Info => Loc.T(CliStr.CliClientCommandNote),
        ScanStatus.Warning => Loc.T(CliStr.CliClientCommandWarning),
        _ => Loc.T(CliStr.CliClientCommandProblem),
    };

    private static string FixTag(ScanReport report, ScanFinding finding) =>
        finding.FixId is { } id && report.FixTitles.ContainsKey(id) ? Loc.F(CliStr.CliClientCommandFix, id) : "";
}
