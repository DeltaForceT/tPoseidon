using System.Globalization;
using tPoseidon.Cli.Terminal;
using tPoseidon.Hosting;
using tPoseidon.Hosting.GameMaster;

namespace tPoseidon.Cli.Commands;

internal static class CampCommand
{
    public static int Run(InstallPaths paths, CommandLine commandLine)
    {
        commandLine.RejectUnknown("character", "give", "count", "all-matching");
        var settings = CommandSupport.LoadSettings(paths);
        var name = commandLine.Option("character")?.Trim();
        if (string.IsNullOrEmpty(name))
        {
            throw new CliException(Loc.T(CliStr.CliCampCommandSayWhichCharacterTposeidonCamp));
        }

        var gifts = new DatabaseGmCampGifts(settings.Database);
        var give = commandLine.Option("give");
        var matching = commandLine.Option("all-matching");
        if (give is not null && matching is not null)
        {
            throw new CliException(Loc.T(CliStr.CliCampCommandUseEitherGiveOrAll));
        }

        var outcome = matching is not null
            ? GmCamp.GiveMatching(gifts, GameCatalog.For(settings), name, matching)
            : give is null ? GmCamp.Stock(gifts, name) : GmCamp.Give(gifts, name, Number(give, Loc.T(CliStr.CliCampCommandAMyCampItemId)), CountOf(commandLine));
        if (outcome.Refused)
        {
            throw new CliException(outcome.Lines[0]);
        }

        foreach (var line in outcome.Lines)
        {
            Console.WriteLine(line);
        }

        return 0;
    }

    private static int CountOf(CommandLine commandLine) =>
        commandLine.Option("count") is { } text ? Number(text, Loc.T(CliStr.CliCampCommandACount)) : 1;

    private static int Number(string text, string what) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var value)
            ? value
            : throw new CliException(Loc.F(CliStr.CliCampCommandIsNot, text, what));
}
