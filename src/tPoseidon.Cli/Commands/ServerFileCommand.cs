using tPoseidon.Cli.Terminal;
using tPoseidon.Hosting;

namespace tPoseidon.Cli.Commands;

internal static class ServerFileCommand
{
    public static int Run(InstallPaths paths, CommandLine commandLine)
    {
        commandLine.RejectUnknown("name", "web-url", "note", "color", "output");
        var settings = CommandSupport.LoadSettings(paths);
        var name = commandLine.Option("name") ?? settings.Launch.WorldName;
        var file = ServerFile.ForServer(settings, name, commandLine.Option("web-url"), commandLine.Option("note"), commandLine.Option("color"));
        var output = Path.GetFullPath(commandLine.Option("output")?.Trim().Trim('"') ?? Path.Combine(paths.Root, "players" + ServerFile.Extension));
        file.Write(output);
        Console.WriteLine(Loc.F(CliStr.CliServerFileCommandServerFileWrittenTo, output));
        Console.WriteLine(Loc.F(CliStr.CliServerFileCommandPlayersOpenItInThe, file.Address, file.WebUrl));
        return 0;
    }
}
