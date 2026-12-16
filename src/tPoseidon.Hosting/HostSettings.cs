using System.Text.Json;
using System.Text.Json.Serialization;
using Npgsql;
using tPoseidon.Core.Data;
using tPoseidon.Core.Common.Security;

namespace tPoseidon.Hosting;

public enum PlayerAudience
{
    Local,
    Lan,
    Internet,
}

public sealed class HostSettings
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public const int CurrentFormatVersion = 3;

    private const int AutomaticServiceFormatVersion = 2;

    private const int ClientLanguageFormatVersion = 3;

    public int FormatVersion { get; set; } = CurrentFormatVersion;

    public string ClientFolder { get; set; } = "";

    public string ClientExecutable { get; set; } = "";

    public DatabaseSettings Database { get; set; } = new();

    public NetworkSettings Network { get; set; } = new();

    public PortSettings Ports { get; set; } = new();

    public ClientLaunchSettings Launch { get; set; } = new();

    public bool ShopEnabled { get; set; } = true;

    public string ShopCash { get; set; } = "free";

    public long ShopStartingCash { get; set; }

    public int GuildCoinsPerWin { get; set; } = GuildCoinRules.DefaultPerWin;

    public int CharacterSlots { get; set; } = CharacterSlotRules.Default;

    public int StorageWeightLimit { get; set; } = ClientStorageWeightPatch.OriginalFormula;

    public string LastStartedVersion { get; set; } = "";

    public GuardSettings Security { get; set; } = new();

    public UpdateSettings Updates { get; set; } = new();

    public static HostSettings? Load(InstallPaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        if (!File.Exists(paths.SettingsFile))
        {
            return null;
        }

        var json = File.ReadAllText(paths.SettingsFile);
        HostSettings settings;
        try
        {
            settings = JsonSerializer.Deserialize<HostSettings>(json, JsonOptions)
                ?? throw new HostingException(Loc.F(HostStr.HostHostSettingsIsEmptyOrNotValid, paths.SettingsFile));
        }
        catch (JsonException ex)
        {
            throw new HostingException(Loc.F(HostStr.HostHostSettingsIsNotValidSettings, paths.SettingsFile, ex.Message), Loc.T(HostStr.HostHostSettingsFixTheFileOrRun), ex);
        }

        settings.Security ??= new GuardSettings();
        settings.Launch ??= new ClientLaunchSettings();
        settings.Updates ??= new UpdateSettings();
        settings.Upgrade();
        var problems = settings.Security.Problems();
        if (problems.Count > 0)
        {
            throw new HostingException(
                Loc.F(HostStr.HostHostSettingsHasSecuritySettingsThatDo, paths.SettingsFile, string.Join(" ", problems)),
                Loc.T(HostStr.HostHostSettingsFixThemOrRemoveThe),
                null);
        }

        if (settings.Updates.Problems() is { Count: > 0 } updateProblems)
        {
            throw new HostingException(
                Loc.F(HostStr.HostHostSettingsHasUpdateSettingsThatDo, paths.SettingsFile, string.Join(" ", updateProblems)),
                Loc.T(HostStr.HostHostSettingsFixThemOrRemoveThe2),
                null);
        }

        if (!GuildCoinRules.IsValid(settings.GuildCoinsPerWin))
        {
            throw new HostingException(
                Loc.F(HostStr.HostHostSettingsHasGuildcoinsperwinWhichDoesNot, paths.SettingsFile, settings.GuildCoinsPerWin),
                Loc.F(HostStr.HostHostSettingsUseAWholeNumberFrom, GuildCoinRules.MaxPerWin),
                null);
        }

        if (settings.Launch.Display is { IsOffered: false } display)
        {
            throw new HostingException(
                Loc.F(HostStr.HostHostSettingsHasAGameWindowOf, paths.SettingsFile, display.Resolution.Label),
                Loc.T(HostStr.HostHostSettingsUseXOrXOr),
                null);
        }

        if (!CharacterSlotRules.IsValid(settings.CharacterSlots))
        {
            throw new HostingException(
                Loc.F(HostStr.HostHostSettingsHasCharacterslotsWhichDoesNot, paths.SettingsFile, settings.CharacterSlots),
                Loc.F(HostStr.HostHostSettingsUseAWholeNumberFrom2, CharacterSlotRules.Min, CharacterSlotRules.Max),
                null);
        }

        return settings;
    }

    public static HostSettings LoadRequired(InstallPaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        return Load(paths)
            ?? throw new HostingException(Loc.F(HostStr.HostHostSettingsTposeidonIsNotSetUp, paths.Root));
    }

    public void Upgrade()
    {
        if (FormatVersion < AutomaticServiceFormatVersion
            && string.Equals(Launch.ServiceName, Hosting.ClientFolder.EnglishService, StringComparison.OrdinalIgnoreCase))
        {
            Launch.ServiceName = Hosting.ClientFolder.AutomaticService;
        }

        if (FormatVersion < ClientLanguageFormatVersion && Launch.ClientLanguage.Length == 0)
        {
            Launch.ClientLanguage = Hosting.ClientFolder.LanguageOfService(ClientFolder, Launch.ServiceName)?.Id ?? "";
        }

        if (FormatVersion < CurrentFormatVersion)
        {
            FormatVersion = CurrentFormatVersion;
        }
    }

    public void Save(InstallPaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        Directory.CreateDirectory(paths.Root);
        var json = JsonSerializer.Serialize(this, JsonOptions);
        var temporary = paths.SettingsFile + ".tmp";
        File.WriteAllText(temporary, json);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(temporary, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }

        File.Move(temporary, paths.SettingsFile, overwrite: true);
    }
}

public sealed class DatabaseSettings
{
    public const string DefaultDatabaseName = "tposeidon";
    public const string DefaultAppLogin = "tposeidon";

    public string Connection { get; set; } = "";

    public string Schema { get; set; } = "kr";

    public string Describe()
    {
        var builder = new NpgsqlConnectionStringBuilder(Connection);
        return $"{builder.Username}@{builder.Host}:{builder.Port}/{builder.Database}";
    }
}

public sealed class NetworkSettings
{
    public PlayerAudience Audience { get; set; } = PlayerAudience.Local;

    public string PublicAddress { get; set; } = "127.0.0.1";

    public string BindAddress => Audience == PlayerAudience.Local ? "127.0.0.1" : "0.0.0.0";
}

public sealed class PortSettings
{
    public int Lobby { get; set; } = 9980;

    public int Master { get; set; } = 16646;

    public int Channel { get; set; } = 10006;

    public int System { get; set; } = 13336;

    public int Game1 { get; set; } = 22006;

    public int Game2 { get; set; } = 23006;

    public int Shop { get; set; } = 9990;
}

public sealed class ClientLaunchSettings
{
    public string ServiceName { get; set; } = ClientFolder.AutomaticService;

    public string ClientLanguage { get; set; } = "";

    [JsonIgnore]
    public string EffectiveService => Core.Common.ClientLanguage.Find(ClientLanguage)?.ServiceWord ?? ServiceName;

    public string Account { get; set; } = "";

    public ClientDisplay? Display { get; set; }

    public string ServerDescription { get; set; } = "desc";

    public string WorldName { get; set; } = "Trickster";

    public string GroupName { get; set; } = "Trickster";

    public int WorldId { get; set; } = 1;
}
