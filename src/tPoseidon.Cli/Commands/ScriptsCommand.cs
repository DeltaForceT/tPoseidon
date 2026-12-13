using tPoseidon.Core.Game.Scripting.Library;
using tPoseidon.Core.Net.Dialogs;
using tPoseidon.Core.Net.Social;
using tPoseidon.Hosting;

namespace tPoseidon.Cli.Commands;

internal static class ScriptsCommand
{
    private const string Check = "check";
    private const string Reload = "reload";
    private const string Folder = "folder";

    public static int Run(InstallPaths paths, Terminal.CommandLine commandLine)
    {
        commandLine.RejectUnknown("dir");
        var action = commandLine.Positionals.Count > 0 ? commandLine.Positionals[0] : Check;
        if (commandLine.Positionals.Count > 1)
        {
            throw new CliException(Loc.F(CliStr.CliAccountCommandUnexpectedArgument, commandLine.Positionals[1]));
        }

        var directory = commandLine.Option("dir") ?? FolderOf(paths);
        return action switch
        {
            Check => CheckScripts(directory),
            Reload => RequestReload(directory),
            Folder => PrintFolder(directory),
            _ => throw new CliException(Loc.F(CliStr.CliScriptsCommandUnknownScriptsActionUseCheck, action)),
        };
    }

    public static string FolderOf(InstallPaths paths) => Path.Combine(paths.ServerData, "scripts", "npc");

    public static void WriteHelp()
    {
        Console.WriteLine(Loc.T(CliStr.CliScriptsCommandScriptsOptions));
        Console.WriteLine(Loc.T(CliStr.CliScriptsCommandScriptsCheckDirFolderCompile));
        Console.WriteLine(Loc.T(CliStr.CliScriptsCommandScriptsReloadDirFolderCheck));
        Console.WriteLine(Loc.T(CliStr.CliScriptsCommandScriptsFolderPrintTheFolder));
    }

    private static int CheckScripts(string directory)
    {
        Console.WriteLine(Loc.F(CliStr.CliScriptsCommandScriptsFolder, directory));
        if (!Directory.Exists(directory))
        {
            Console.WriteLine(Loc.T(CliStr.CliScriptsCommandTheFolderDoesNotExist));
            return 0;
        }

        var result = ScriptLoader.LoadDirectory(directory, GameMasterChat.Keywords);
        foreach (var error in result.Errors) Console.Error.WriteLine(error);
        var library = result.Library;
        Console.WriteLine(Loc.F(CliStr.CliScriptsCommandFileSCompiledWithErrors, result.FilesLoaded, result.FilesFailed, library.Npcs.Count, library.OverrideCount, library.EventCount, library.Timers.Count, library.CommandCount, library.FunctionCount));
        return result.FilesFailed == 0 ? 0 : 1;
    }

    private static int RequestReload(string directory)
    {
        var status = CheckScripts(directory);
        ScriptEngine.WriteReloadRequest(directory);
        Console.WriteLine(Loc.T(CliStr.CliScriptsCommandReloadRequestedARunningGame));
        return status;
    }

    private static int PrintFolder(string directory)
    {
        Console.WriteLine(directory);
        return 0;
    }
}
