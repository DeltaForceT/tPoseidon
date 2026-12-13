using tPoseidon.Cli.Terminal;
using tPoseidon.Hosting;
using tPoseidon.LauncherKit;

namespace tPoseidon.Cli.Commands;

internal static class LauncherCommand
{
    private const string Publish = "publish";
    private const string Folder = "folder";
    private const string Key = "key";
    private const string DropLauncher = "drop-launcher";
    private const string LauncherOption = "launcher";
    private const string RotateKey = "rotate-key";

    public static int Run(InstallPaths paths, CommandLine commandLine)
    {
        commandLine.RejectUnknown(LauncherOption);
        var action = commandLine.Positionals.Count > 0 ? commandLine.Positionals[0] : Publish;
        if (commandLine.Positionals.Count > 1)
        {
            throw new CliException(Loc.F(CliStr.CliAccountCommandUnexpectedArgument, commandLine.Positionals[1]));
        }

        return action switch
        {
            Publish => PublishUpdate(paths, commandLine.Option(LauncherOption)),
            Folder => PrintFolder(paths),
            DropLauncher => RemoveLauncher(paths),
            Key => PrintKey(paths),
            RotateKey => ChangeKey(paths, commandLine),
            _ => throw new CliException(Loc.F(CliStr.CliLauncherCommandUnknownLauncherActionUsePublish, action)),
        };
    }

    public static void WriteHelp()
    {
        Console.WriteLine(Loc.T(CliStr.CliLauncherCommandLauncherOptions));
        Console.WriteLine(Loc.T(CliStr.CliLauncherCommandLauncherPublishBuildTheSigned));
        Console.WriteLine(Loc.T(CliStr.CliLauncherCommandLauncherPublishLauncherZipAlso));
        Console.WriteLine(Loc.T(CliStr.CliLauncherCommandLauncherDropLauncherStopHanding));
        Console.WriteLine(Loc.T(CliStr.CliLauncherCommandLauncherFolderPrintTheUpdates));
        Console.WriteLine(Loc.T(CliStr.CliLauncherCommandLauncherKeyPrintThePublic));
        Console.WriteLine(Loc.T(CliStr.CliLauncherCommandLauncherRotateKeyYesMake));
    }

    private static int RemoveLauncher(InstallPaths paths)
    {
        LauncherUpdatePackage.Remove(paths);
        Console.WriteLine(Loc.T(CliStr.CliLauncherCommandTheLauncherUpdateWasRemoved));
        return 0;
    }

    private static int PublishUpdate(InstallPaths paths, string? launcherZip)
    {
        var settings = CommandSupport.LoadSettings(paths);
        if (launcherZip is not null)
        {
            var import = LauncherUpdatePackage.Import(paths, launcherZip);
            Console.WriteLine(Loc.F(CliStr.CliLauncherCommandLauncherUpdateFilesBytesReady, import.Info.Version, import.Files, import.Bytes));
        }

        var outcome = UpdateChannel.Publish(paths, settings);
        if (UpdateChannel.ReadLauncher(paths) is { TestOnThisComputer: true })
        {
            Console.WriteLine(Loc.F(CliStr.CliLauncherCommandWarning, LauncherUpdatePackage.TestLauncherWarning));
        }

        var manifest = outcome.Manifest;
        Console.WriteLine(Loc.F(CliStr.CliLauncherCommandPublishedFilesBytesNewsItems, manifest.Name, manifest.Files.Count, manifest.TotalBytes, manifest.News.Count, (manifest.Banner is null ? Loc.T(CliStr.CliLauncherCommandNoBanner) : Loc.F(CliStr.CliLauncherCommandBanner, manifest.Banner))));
        Console.WriteLine(Loc.F(CliStr.CliLauncherCommandChangesSinceTheLastPublish, outcome.Record.Added, outcome.Record.Changed, outcome.Record.Removed, (outcome.Record.BannerChanged ? Loc.T(CliStr.CliLauncherCommandBannerChanged) : "")));
        Console.WriteLine(Loc.T(CliStr.CliLauncherCommandOnlyPublishYourOwnFiles));
        return 0;
    }

    private static int PrintKey(InstallPaths paths)
    {
        var key = SigningKeyStore.EnsureCreated(paths);
        Console.WriteLine(key.PublicKey);
        Console.WriteLine(Loc.F(CliStr.CliLauncherCommandKeyFileItIsPart, paths.SigningKey));
        return 0;
    }

    private static int ChangeKey(InstallPaths paths, CommandLine commandLine)
    {
        if (!commandLine.AssumeDefaults)
        {
            throw new CliException(Loc.T(CliStr.CliLauncherCommandChangingTheSigningKeyMakes));
        }

        var key = SigningKeyStore.Rotate(paths);
        Console.WriteLine(Loc.F(CliStr.CliLauncherCommandNewPublicKey, key.PublicKey));
        Console.WriteLine(Loc.T(CliStr.CliLauncherCommandPublishAgainSoTheNew));
        return 0;
    }

    private static int PrintFolder(InstallPaths paths)
    {
        Console.WriteLine(paths.Updates);
        return 0;
    }
}
