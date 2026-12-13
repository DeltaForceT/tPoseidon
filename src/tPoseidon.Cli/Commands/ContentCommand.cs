using System.Globalization;
using System.Text.Json;
using tPoseidon.Core.Content;
using tPoseidon.Core.DataCatalog.Store;
using tPoseidon.Core.LibConfig;
using tPoseidon.Hosting;

namespace tPoseidon.Cli.Commands;

internal static class ContentCommand
{
    private const string Check = "check";
    private const string Reload = "reload";
    private const int DefaultWaitSeconds = 60;
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    public static int Run(InstallPaths paths, Terminal.CommandLine commandLine)
    {
        commandLine.RejectUnknown("libconfig", "maps", "supplements", "wait");
        var action = commandLine.Positionals.Count > 0 ? commandLine.Positionals[0] : string.Empty;
        if (string.Equals(action, Reload, StringComparison.Ordinal) && commandLine.Positionals.Count == 1) return RequestReload(paths, commandLine);
        if (!string.Equals(action, Check, StringComparison.Ordinal) || commandLine.Positionals.Count != 2)
        {
            throw new CliException(ContentMessages.Text(ContentMessages.CliUsage));
        }

        var path = commandLine.Positionals[1];
        if (!File.Exists(path) && !Directory.Exists(path))
        {
            throw new CliException(ContentMessages.Text(ContentMessages.CliPathMissing, [path]));
        }

        var files = ContentChecker.FindPackFiles(path);
        if (files.Count == 0)
        {
            throw new CliException(ContentMessages.Text(ContentMessages.CliNoPacks, [path]));
        }

        var libConfig = commandLine.Option("libconfig") ?? DefaultLibConfig(paths);
        if (libConfig is null || !File.Exists(libConfig))
        {
            throw new CliException(ContentMessages.Text(ContentMessages.CliLibConfigMissing, [libConfig ?? "--libconfig"]));
        }

        var maps = commandLine.Option("maps") ?? DefaultMaps(paths);
        var options = new ContentOptions
        {
            MapFileExists = maps is null ? null : name => File.Exists(Path.Combine(maps, name)),
            MapFolder = maps is not null && Directory.Exists(maps) ? maps : null,
            PackFolder = Directory.Exists(path) ? path : Path.GetDirectoryName(Path.GetFullPath(path)),
        };
        var xml = LibConfigXmlReader.DecodeFile(libConfig);
        if (!string.Equals(commandLine.Option("supplements"), "off", StringComparison.Ordinal)) xml = KrDataSupplement.Create().Apply(xml);
        var result = ContentChecker.Check(files, ContentBase.FromXml(xml), options);
        if (commandLine.Json)
        {
            WriteJson(result);
        }
        else
        {
            WriteText(result, maps is not null);
        }

        return result.Accepted ? 0 : 1;
    }

    private static int RequestReload(InstallPaths paths, Terminal.CommandLine commandLine)
    {
        var seconds = commandLine.Option("wait") is { } text && int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) ? parsed : DefaultWaitSeconds;
        var id = ContentReloadFiles.Request(paths.ServerData);
        Console.WriteLine(ContentMessages.Text(ContentMessages.CliReloadWaiting, [seconds.ToString(CultureInfo.InvariantCulture)]));
        var result = ContentReloadFiles.WaitAsync(paths.ServerData, id, TimeSpan.FromSeconds(seconds), CancellationToken.None).GetAwaiter().GetResult();
        if (result is null)
        {
            Console.Error.WriteLine(ContentMessages.Text(ContentMessages.CliReloadNoAnswer, [paths.ServerData]));
            return 1;
        }

        foreach (var line in result.Messages) Console.WriteLine(line);
        Console.WriteLine(ContentMessages.Text(ContentMessages.CliReloadState, [result.State, N(result.PacksLoaded), N(result.PacksRefused), N(result.MapsChanged), N(result.NpcsPlaced), N(result.NpcsRemoved), N(result.MonstersRespawned)]));
        return result.State is "Applied" or "Unchanged" ? 0 : 1;
    }

    private static string N(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static string? DefaultLibConfig(InstallPaths paths)
    {
        try
        {
            return ServerClientData.LibConfigOrClient(paths, HostSettings.LoadRequired(paths));
        }
        catch (HostingException)
        {
            return null;
        }
    }

    private static string? DefaultMaps(InstallPaths paths)
    {
        try
        {
            var folder = ClientFolder.MapFolder(HostSettings.LoadRequired(paths).ClientFolder);
            return Directory.Exists(folder) ? folder : null;
        }
        catch (HostingException)
        {
            return null;
        }
    }

    private static void WriteText(ContentCheckResult result, bool mapsChecked)
    {
        foreach (var pack in result.Packs)
        {
            foreach (var issue in pack.Issues) Console.WriteLine(issue.Describe());
            Console.WriteLine(pack.Accepted
                ? ContentMessages.Text(ContentMessages.CliPackOk, [pack.PackId, Number(pack.TablesAdded), Number(pack.RowsAdded)])
                : ContentMessages.Text(ContentMessages.CliPackRefused, [pack.PackId, Number(pack.ErrorCount), Number(pack.WarningCount)]));
        }

        var accepted = result.Packs.Count(pack => pack.Accepted);
        Console.WriteLine(ContentMessages.Text(ContentMessages.CliSummary, [Number(result.Packs.Count), Number(accepted), Number(result.Packs.Count - accepted)]));
        if (!mapsChecked) Console.WriteLine(ContentMessages.Text(ContentMessages.CliMapsNotChecked));
    }

    private static void WriteJson(ContentCheckResult result)
    {
        var packs = result.Packs.Select(pack => new
        {
            pack = pack.PackId,
            accepted = pack.Accepted,
            issues = pack.Issues.Select(issue => new
            {
                severity = issue.Severity.ToString().ToLowerInvariant(),
                key = issue.Key,
                args = issue.Args,
                message = issue.Message(),
                table = issue.Table,
                rowKey = issue.RowKey,
                column = issue.ColumnName,
                line = issue.Line,
                position = issue.Column,
            }),
        });
        Console.WriteLine(JsonSerializer.Serialize(packs, Indented));
    }

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);
}
