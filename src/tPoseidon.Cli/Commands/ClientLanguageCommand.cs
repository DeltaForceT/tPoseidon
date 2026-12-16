using System.Globalization;
using tPoseidon.Cli.Terminal;
using tPoseidon.Core.Common;
using tPoseidon.Core.LibConfig;
using tPoseidon.Core.Translator;
using tPoseidon.Hosting;

namespace tPoseidon.Cli.Commands;

internal static class ClientLanguageCommand
{
    public const string Action = "language";

    public static void WriteHelp() => Console.WriteLine("  " + TranslatorMessages.Text(TranslatorMessages.CliUsage));

    public static int Run(InstallPaths paths, CommandLine commandLine)
    {
        var context = ClientCommand.ContextFor(paths, commandLine.Option("client"));
        var folder = context.ClientFolder;
        Console.WriteLine(Loc.F(CliStr.CliClientCommandClientFolder, folder));
        try
        {
            if (commandLine.Status)
            {
                var status = ClientTranslator.Status(folder);
                Console.WriteLine("  " + status.Summary);
                return status.State is TranslatorState.Damaged ? 1 : 0;
            }

            if (commandLine.Restore)
            {
                var restored = ClientTranslator.Restore(folder, SettingsFor(paths, context, null));
                SaveLanguage(paths, folder, ClientLanguage.Korean);
                Console.WriteLine("  " + restored.Summary);
                foreach (var note in restored.Notes)
                {
                    Console.WriteLine("  " + note);
                }

                return 0;
            }

            if (commandLine.Positionals.Count < 2)
            {
                throw new CliException(TranslatorMessages.Text(TranslatorMessages.CliNeedsLanguage));
            }

            var language = ClientLanguage.Find(commandLine.Positionals[1]) ?? throw new CliException(TranslatorMessages.Text(TranslatorMessages.CliUnknownLanguage, commandLine.Positionals[1], string.Join(", ", ClientLanguage.All.Where(item => !item.IsKorean).Select(item => item.Id))));
            if (commandLine.Positionals.Count > 2)
            {
                throw new CliException(Loc.F(CliStr.CliAccountCommandUnexpectedArgument, commandLine.Positionals[2]));
            }

            var progress = new ConsoleProgress();
            var result = ClientTranslator.Apply(language, folder, SettingsFor(paths, context, progress));
            SaveLanguage(paths, folder, language);
            Console.WriteLine();
            Console.WriteLine(result.Summary);
            return 0;
        }
        catch (TranslatorException ex)
        {
            throw new CliException(ex.Text());
        }
    }

    private static void SaveLanguage(InstallPaths paths, string folder, ClientLanguage language)
    {
        var settings = HostSettings.Load(paths);
        if (settings is null || !string.Equals(Path.GetFullPath(settings.ClientFolder), Path.GetFullPath(folder), StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        settings.Launch.ClientLanguage = language.Id;
        settings.Save(paths);
    }

    private static TranslatorSettings SettingsFor(InstallPaths paths, tPoseidon.Hosting.ClientScan.ClientScanContext context, IProgress<TranslatorProgress>? progress) => new()
    {
        TranslationsFolder = paths.Translations,
        Progress = progress,
        ClientRunning = () => context.ExecutablePath is { } executable && RunningClient.IsRunning(executable),
        GamePack = new GamePackLink(Path.Combine(ServerClientData.Folder(paths), OverridePack.FileName), ServerClientData.Folder(paths)),
    };

    private sealed class ConsoleProgress : IProgress<TranslatorProgress>
    {
        private TranslatorStage? _stage;
        private int _tenth = -1;

        public void Report(TranslatorProgress value)
        {
            var tenth = (int)(value.Fraction * 10);
            if (_stage == value.Stage && tenth == _tenth)
            {
                return;
            }

            _stage = value.Stage;
            _tenth = tenth;
            Console.WriteLine("  " + TranslatorMessages.Text(TranslatorMessages.CliProgress, value.Message, (value.Fraction * 100).ToString("F0", CultureInfo.InvariantCulture)));
        }
    }
}
