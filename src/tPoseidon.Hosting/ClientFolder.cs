using System.Collections.Concurrent;
using tPoseidon.Core.Common;
using tPoseidon.Core.LibConfig;

namespace tPoseidon.Hosting;

public sealed record ClientCheck(bool Ok, string Executable, IReadOnlyList<string> Problems, IReadOnlyList<string>? MissingData = null);

public sealed record ClientFileCopy(string Source, string Target, bool ReplaceWithBackup = false);

public sealed record ClientLaunchPlan(string Service, string LibConfig, IReadOnlyList<ClientFileCopy> Copies, string Explanation);

public static class ClientFolder
{
    public const string AutomaticService = "auto";
    public const string EnglishService = "gsp";
    public const string KoreanService = "korean";
    public const string ServiceVariable = "MT_CLIENT_SERVICE";
    public const int KoreanTextCharacters = 1000;

    private const string DataFolderName = "data";
    private static readonly ConcurrentDictionary<string, string> DetectedServices = new(StringComparer.Ordinal);
    private static readonly string[] ExecutableCandidates = { "Trickster.bin", "Trickster.exe" };
    private static readonly (string Target, string Source)[] EnglishModeFiles =
    {
        ("libconfig_eng.dat", "libconfig.dat"),
        ("libconfig_eng.idx", "libconfig.idx"),
        ("tahoma12.fnt", "gulim12.fnt"),
    };

    private static readonly (string Target, string Source)[] KoreanModeFiles =
    {
        ("libconfig.dat", "libconfig_eng.dat"),
        ("libconfig.idx", "libconfig_eng.idx"),
    };

    public static ClientLaunchPlan Plan(string clientFolder, string configuredService, ClientLanguage? language = null)
    {
        var data = DataFolder(clientFolder);
        if (language is not null && IsCountryMode(language))
        {
            return CountryPlan(data, language);
        }

        if (language is not null)
        {
            configuredService = language.ServiceWord;
        }

        var english = ClientFiles.Locate(Path.Combine(data, "libconfig_eng.dat"));
        var korean = ClientFiles.Locate(Path.Combine(data, "libconfig.dat"));
        var automatic = string.IsNullOrWhiteSpace(configuredService) || string.Equals(configuredService, AutomaticService, StringComparison.OrdinalIgnoreCase);
        var service = automatic ? DetectService(english, korean) : configuredService;
        var englishMode = string.Equals(service, EnglishService, StringComparison.OrdinalIgnoreCase);
        var files = englishMode ? EnglishModeFiles : KoreanModeFiles;
        var copies = MissingFiles(data, files);
        var libconfigTarget = englishMode ? "libconfig_eng.dat" : "libconfig.dat";
        var libconfig = (englishMode ? english : korean)
            ?? copies.FirstOrDefault(copy => string.Equals(Path.GetFileName(copy.Target), libconfigTarget, StringComparison.OrdinalIgnoreCase))?.Source
            ?? Path.Combine(data, libconfigTarget);
        return new ClientLaunchPlan(service, libconfig, copies, Explain(automatic, englishMode, english, korean, libconfig));
    }

    public static ClientLaunchPlan Plan(HostSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var language = ActiveLanguage(settings);
        var plan = Plan(settings.ClientFolder, settings.Launch.EffectiveService, language);
        if (language is null)
        {
            return plan;
        }

        return plan with { Explanation = plan.Explanation + " " + DescribeLanguage(settings) };
    }

    public static ClientLanguage? ActiveLanguage(HostSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return ClientLanguage.Find(settings.Launch.ClientLanguage);
    }

    public static string DescribeLanguage(HostSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return ActiveLanguage(settings) is { } language
            ? Loc.F(HostStr.HostClientFolderClientLanguageCodePage, language.EnglishName, language.CodePage.ToString(System.Globalization.CultureInfo.InvariantCulture))
            : Loc.F(HostStr.HostClientFolderClientLanguageNotSet, ClientText.KoreanCodePage.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    public static ClientLaunchPlan Prepare(HostSettings settings)
    {
        var plan = Plan(settings);
        foreach (var copy in plan.Copies)
        {
            CopyFile(copy);
        }

        return plan;
    }

    public static void CopyFile(ClientFileCopy copy)
    {
        ArgumentNullException.ThrowIfNull(copy);
        try
        {
            if (copy.ReplaceWithBackup && File.Exists(copy.Target))
            {
                var backup = copy.Target + ClientAddressPatch.BackupSuffix;
                if (!File.Exists(backup))
                {
                    File.Copy(copy.Target, backup, overwrite: false);
                }

                File.Copy(copy.Source, copy.Target, overwrite: true);
                return;
            }

            File.Copy(copy.Source, copy.Target, overwrite: false);
        }
        catch (IOException ex)
        {
            throw new HostingException(Loc.F(HostStr.HostClientFolderCouldNotCreateFrom, copy.Target, Path.GetFileName(copy.Source), ex.Message), Loc.T(HostStr.HostClientFolderCloseTheGameClientAnd), ex);
        }
        catch (UnauthorizedAccessException ex)
        {
            throw new PlayFailure(PlayFailureReason.ClientNotWritable, Loc.F(HostStr.HostClientFolderCouldNotCreate, copy.Target, ex.Message), Loc.T(HostStr.HostClientFolderMoveTheClientToA), ex);
        }
    }

    public static bool IsCountryMode(ClientLanguage language)
    {
        ArgumentNullException.ThrowIfNull(language);
        return !string.Equals(language.ServiceWord, EnglishService, StringComparison.OrdinalIgnoreCase)
            && !string.Equals(language.ServiceWord, KoreanService, StringComparison.OrdinalIgnoreCase);
    }

    private static (string Target, string? Source)[] CountryFiles(ClientLanguage language)
    {
        var files = new List<(string Target, string? Source)>
        {
            (language.TextFile, "libconfig.dat"),
            (language.IndexFile, "libconfig.idx"),
        };
        if (language.Font is not null)
        {
            files.Add((language.Font, null));
        }

        return [.. files];
    }

    private static ClientLaunchPlan CountryPlan(string data, ClientLanguage language)
    {
        var copies = new List<ClientFileCopy>();
        foreach (var (target, source) in CountryFiles(language))
        {
            var existing = ClientFiles.Locate(Path.Combine(data, target));
            if (source is null)
            {
                var font = ClientFonts.Locate(target);
                if (font is not null && (existing is null || !SameContent(font, existing)))
                {
                    copies.Add(new ClientFileCopy(font, existing ?? Path.Combine(data, target), existing is not null));
                }

                continue;
            }

            if (existing is not null)
            {
                continue;
            }

            var found = ClientFiles.Locate(Path.Combine(data, source));
            if (found is not null)
            {
                copies.Add(new ClientFileCopy(found, Path.Combine(data, target)));
            }
        }

        var text = ClientFiles.Locate(Path.Combine(data, language.TextFile))
            ?? copies.FirstOrDefault(copy => string.Equals(Path.GetFileName(copy.Target), language.TextFile, StringComparison.OrdinalIgnoreCase))?.Source
            ?? Path.Combine(data, language.TextFile);
        var origin = ClientFiles.Locate(Path.Combine(data, language.TextFile));
        var copied = origin is null ? Loc.F(HostStr.HostClientFolderMadeAsACopyOf, language.TextFile) : "";
        var explanation = Loc.F(HostStr.HostClientFolderClientModeTheClientAnd, language.EnglishName, Loc.T(HostStr.HostClientFolderSetInThePanel), language.TextFile, copied);
        return new ClientLaunchPlan(language.ServiceWord, text, copies, explanation);
    }

    private static bool SameContent(string first, string second)
    {
        var left = new FileInfo(first);
        var right = new FileInfo(second);
        return left.Length == right.Length && File.ReadAllBytes(first).AsSpan().SequenceEqual(File.ReadAllBytes(second));
    }

    private static List<ClientFileCopy> MissingFiles(string data, (string Target, string Source)[] files)
    {
        var copies = new List<ClientFileCopy>();
        foreach (var (target, source) in files)
        {
            if (ClientFiles.Locate(Path.Combine(data, target)) is not null)
            {
                continue;
            }

            var found = ClientFiles.Locate(Path.Combine(data, source));
            if (found is not null)
            {
                copies.Add(new ClientFileCopy(found, Path.Combine(data, target)));
            }
        }

        return copies;
    }

    public static ClientLanguage? LanguageOfService(string clientFolder, string? service)
    {
        if (!string.IsNullOrWhiteSpace(service) && !string.Equals(service, AutomaticService, StringComparison.OrdinalIgnoreCase))
        {
            return ClientLanguage.All.FirstOrDefault(language => string.Equals(language.ServiceWord, service.Trim(), StringComparison.OrdinalIgnoreCase));
        }

        return DetectLanguage(clientFolder);
    }

    public static ClientLanguage? DetectLanguage(string clientFolder)
    {
        if (string.IsNullOrWhiteSpace(clientFolder) || !Directory.Exists(clientFolder))
        {
            return null;
        }

        var data = DataFolder(clientFolder);
        var english = ClientFiles.Locate(Path.Combine(data, "libconfig_eng.dat"));
        var korean = ClientFiles.Locate(Path.Combine(data, "libconfig.dat"));
        if (english is null && korean is null)
        {
            return null;
        }

        try
        {
            return string.Equals(DetectService(english, korean), EnglishService, StringComparison.Ordinal) ? ClientLanguage.English : ClientLanguage.Korean;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return null;
        }
    }

    private static string DetectService(string? english, string? korean)
    {
        var sample = english ?? korean;
        if (sample is null)
        {
            return KoreanService;
        }

        var file = new FileInfo(sample);
        var key = $"{file.FullName}|{file.Length}|{file.LastWriteTimeUtc.Ticks}";
        return DetectedServices.GetOrAdd(key, _ => IsKoreanText(LibConfigDatDecryptor.DecryptFile(file.FullName)) ? KoreanService : EnglishService);
    }

    private static string Explain(bool automatic, bool englishMode, string? english, string? korean, string libconfig)
    {
        var mode = englishMode ? Loc.T(HostStr.HostClientFolderEnglish) : Loc.T(HostStr.HostClientFolderKorean);
        var file = Path.GetFileName(libconfig);
        var chosen = automatic ? Loc.T(HostStr.HostClientFolderChosenFromTheGameData) : Loc.T(HostStr.HostClientFolderSetInThePanel);
        var origin = englishMode ? english : korean;
        var copied = origin is null ? Loc.F(HostStr.HostClientFolderMadeAsACopyOf, file) : "";
        return Loc.F(HostStr.HostClientFolderClientModeTheClientAnd, mode, chosen, (englishMode ? "libconfig_eng.dat" : "libconfig.dat"), copied);
    }

    public static string DataFolder(string clientFolder) =>
        LocateDirectory(clientFolder, DataFolderName) ?? Path.Combine(clientFolder, DataFolderName);

    public static string MapFolder(string clientFolder)
    {
        var data = DataFolder(clientFolder);
        return LocateDirectory(data, "map") ?? Path.Combine(data, "map");
    }

    public static string LibConfigFor(string clientFolder, string serviceName) =>
        Plan(clientFolder, serviceName).LibConfig;

    public static string LibConfigFor(HostSettings settings) => Plan(settings).LibConfig;

    public static string Service(HostSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return Plan(settings).Service;
    }

    public static string ServiceFor(string clientFolder, string configuredService) =>
        Plan(clientFolder, configuredService).Service;

    public static bool IsKoreanText(ReadOnlySpan<byte> text)
    {
        var found = 0;
        for (var i = 0; i + 1 < text.Length; i++)
        {
            if (text[i] is >= 0xB0 and <= 0xC8 && text[i + 1] is >= 0xA1 and <= 0xFE)
            {
                if (++found >= KoreanTextCharacters)
                {
                    return true;
                }

                i++;
            }
        }

        return false;
    }

    public static ClientCheck Check(HostSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return Check(settings.ClientFolder, ClientLanguage.Find(settings.Launch.ClientLanguage));
    }

    public static ClientCheck Check(string clientFolder, ClientLanguage? language = null)
    {
        var problems = new List<string>();
        var missing = new List<string>();
        if (!Directory.Exists(clientFolder))
        {
            return new ClientCheck(false, "", new[] { Loc.F(HostStr.HostClientFolderDoesNotExist, clientFolder) });
        }

        var executable = ExecutableCandidates
            .Select(name => ClientFiles.Locate(Path.Combine(clientFolder, name)))
            .FirstOrDefault(found => found is not null);
        if (executable is null)
        {
            problems.Add(Loc.T(HostStr.HostClientFolderNoTricksterBinOrTrickster));
        }

        var data = LocateDirectory(clientFolder, DataFolderName);
        if (data is null)
        {
            problems.Add(Loc.T(HostStr.HostClientFolderNoDataFolder));
        }
        else
        {
            var required = language is not null && IsCountryMode(language)
                ? CountryFiles(language)
                : EnglishModeFiles.Select(file => (file.Target, (string?)file.Source)).ToArray();
            foreach (var (target, source) in required)
            {
                if (ClientFiles.Locate(Path.Combine(data, target)) is not null)
                {
                    continue;
                }

                if (source is null)
                {
                    if (ClientFonts.Locate(target) is null)
                    {
                        problems.Add(Loc.F(HostStr.HostClientFolderNoFont, target));
                        missing.Add($"data/{target}");
                    }
                }
                else if (ClientFiles.Locate(Path.Combine(data, source)) is null)
                {
                    problems.Add(Loc.F(HostStr.HostClientFolderNoDataOrData, target, source));
                    missing.Add(Loc.F(HostStr.HostClientFolderDataOrData, target, source));
                }
            }

            if (LocateDirectory(data, "map") is null)
            {
                problems.Add(Loc.T(HostStr.HostClientFolderNoDataMapFolder));
            }
        }

        return new ClientCheck(problems.Count == 0, executable is null ? "" : Path.GetFileName(executable), problems, missing);
    }

    public static void EnsureUsable(HostSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var check = Check(settings);
        if (!check.Ok)
        {
            throw new HostingException(Loc.F(HostStr.HostClientFolderTheClientFolderIsNot, settings.ClientFolder, string.Join("; ", check.Problems)));
        }
    }

    private static string? LocateDirectory(string parent, string name)
    {
        if (!Directory.Exists(parent))
        {
            return null;
        }

        var exact = Path.Combine(parent, name);
        if (Directory.Exists(exact))
        {
            return exact;
        }

        return Directory.EnumerateDirectories(parent)
            .FirstOrDefault(directory => string.Equals(Path.GetFileName(directory), name, StringComparison.OrdinalIgnoreCase));
    }
}
