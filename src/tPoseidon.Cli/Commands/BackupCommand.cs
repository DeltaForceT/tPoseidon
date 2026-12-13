using tPoseidon.Cli.Terminal;
using tPoseidon.Hosting;
using tPoseidon.Hosting.Database;
using tPoseidon.Hosting.Servers;

namespace tPoseidon.Cli.Commands;

internal static class BackupCommand
{
    public static int Run(InstallPaths paths, CommandLine commandLine)
    {
        commandLine.RejectUnknown();
        var settings = CommandSupport.LoadSettings(paths);
        if (new ServerSupervisor(paths, settings).AnyRunning())
        {
            throw new CliException(Loc.T(CliStr.CliBackupCommandTheServersAreRunningRun));
        }

        Backup(paths, settings);
        return 0;
    }

    public static void Backup(InstallPaths paths, HostSettings settings)
    {
        var tool = DatabaseBackup.Locate(settings);
        Console.WriteLine(Loc.F(CliStr.CliBackupCommandBackingUpWith, settings.Database.Describe(), tool.Describe()));
        var target = DatabaseBackup.Run(paths, settings, tool);
        Console.WriteLine(Loc.F(CliStr.CliBackupCommandBackupWrittenTo, target));
        Console.WriteLine(DatabaseBackup.RestoreHint(target));
    }
}
