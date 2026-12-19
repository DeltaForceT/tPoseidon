using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using tPoseidon.Core.Common;

namespace tPoseidon.Hosting;

public enum RatesSaveOutcome
{
    Saved,
    ConflictReloaded,
}

public enum ServerRate
{
    Exp,
    Tm,
    Galder,
    Drop,
}

public sealed class ServerRatesFile
{
    public const string FileName = "server_rates.json";
    public const ulong BankCapMaximum = 9007199254740991;
    public const string FeaturesSection = "Features";
    public const string CapsSection = "Caps";
    public const string JumpUpKey = "JumpUp";
    public const string AbyssDungeonKey = "AbyssDungeon";
    public const string GuildMembersSafeInPvpKey = "GuildMembersSafeInPvp";
    public const string BankCapKey = "MaxBankGalder";
    public const string LevelCapKey = "MaxLevel";
    public const int LevelCapMaximum = ushort.MaxValue;

    private static readonly JsonSerializerOptions WriteOptions = new() { WriteIndented = true };

    private JsonObject _root = new();
    private string _loadedHash = string.Empty;
    private bool _loadedExisted;
    private bool? _jumpUp;
    private bool? _abyssDungeon;
    private bool? _guildMembersSafeInPvp;
    private ulong? _bankCap;
    private int? _levelCap;
    private readonly Dictionary<ServerRate, double> _rates = [];

    public ServerRatesFile(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        Path = path;
    }

    public string Path { get; }

    public bool Existed => _loadedExisted;

    public bool HasChanges => _jumpUp is not null || _abyssDungeon is not null || _guildMembersSafeInPvp is not null || _bankCap is not null || _levelCap is not null || _rates.Count > 0;

    public const string GlobalSection = "Global";
    public const double RateMaximum = 1000;

    public static double MaximumOf(ServerRate rate) => rate == ServerRate.Drop ? ServerRates.MostDropPasses : RateMaximum;

    public static string KeyOf(ServerRate rate) => rate switch
    {
        ServerRate.Exp => nameof(ServerRates.GlobalSection.ExpRate),
        ServerRate.Tm => nameof(ServerRates.GlobalSection.TmxpRate),
        ServerRate.Galder => nameof(ServerRates.GlobalSection.GalderRate),
        _ => nameof(ServerRates.GlobalSection.DropRate),
    };

    public static bool IsValidRate(ServerRate rate, double value) => double.IsFinite(value) && value >= 0 && value <= MaximumOf(rate);

    public double Rate(ServerRate rate) =>
        _rates.TryGetValue(rate, out var pending) ? pending
        : Find(_root, GlobalSection, KeyOf(rate)) is { } node && node.GetValueKind() == JsonValueKind.Number ? node.GetValue<double>()
        : 1;

    public void SetRate(ServerRate rate, double value)
    {
        if (!IsValidRate(rate, value))
        {
            throw new ArgumentOutOfRangeException(nameof(value));
        }

        _rates[rate] = value;
    }

    public static string For(InstallPaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        return System.IO.Path.Combine(paths.ServerData, FileName);
    }

    public static ulong OriginalBankCap => (ulong)ServerRates.CapsSection.KrBankCap;

    public bool JumpUp
    {
        get => _jumpUp ?? ReadBool(_root, FeaturesSection, JumpUpKey) ?? ServerRates.Default().Features.JumpUp;
        set => _jumpUp = value;
    }

    public bool AbyssDungeon
    {
        get => _abyssDungeon ?? ReadBool(_root, FeaturesSection, AbyssDungeonKey) ?? ServerRates.Default().Features.AbyssDungeon;
        set => _abyssDungeon = value;
    }

    public bool GuildMembersSafeInPvp
    {
        get => _guildMembersSafeInPvp ?? ReadBool(_root, FeaturesSection, GuildMembersSafeInPvpKey) ?? ServerRates.Default().Features.GuildMembersSafeInPvp;
        set => _guildMembersSafeInPvp = value;
    }

    public ulong BankCap
    {
        get => _bankCap ?? ReadNumber(_root, CapsSection, BankCapKey) ?? ServerRates.Default().Caps.MaxBankGalder;
        set
        {
            if (value > BankCapMaximum)
            {
                throw new HostingException(Loc.F(HostStr.HostServerRatesFileTheBankLimitCannotBe, BankCapMaximum), Loc.T(HostStr.HostServerRatesFileUseForTheOriginalLimit), null);
            }

            _bankCap = value;
        }
    }

    public int LevelCap
    {
        get => _levelCap ?? (ReadNumber(_root, CapsSection, LevelCapKey) is { } stored && stored <= LevelCapMaximum ? (int)stored : 0);
        set
        {
            if (value is < 0 or > LevelCapMaximum)
            {
                throw new ArgumentOutOfRangeException(nameof(value));
            }

            _levelCap = value;
        }
    }

    public void Load()
    {
        _jumpUp = null;
        _abyssDungeon = null;
        _guildMembersSafeInPvp = null;
        _bankCap = null;
        _levelCap = null;
        _rates.Clear();
        if (!File.Exists(Path))
        {
            _root = new JsonObject();
            _loadedHash = string.Empty;
            _loadedExisted = false;
            return;
        }

        try
        {
            var bytes = File.ReadAllBytes(Path);
            _root = JsonNode.Parse(bytes) as JsonObject
                ?? throw new HostingException(Loc.F(HostStr.HostServerRatesFileMustHoldAJsonObject, Path), Loc.T(HostStr.HostServerRatesFileFixOrDeleteTheFile), null);
            _loadedHash = Hash(bytes);
            _loadedExisted = true;
        }
        catch (JsonException ex)
        {
            throw new HostingException(Loc.F(HostStr.HostServerRatesFileIsNotValidJson, Path, ex.Message), Loc.T(HostStr.HostServerRatesFileFixOrDeleteTheFile), ex);
        }
    }

    public bool HasExternalChange()
    {
        if (!File.Exists(Path))
        {
            return _loadedExisted;
        }

        return !_loadedExisted || Hash(File.ReadAllBytes(Path)) != _loadedHash;
    }

    public RatesSaveOutcome Save()
    {
        if (HasExternalChange())
        {
            Load();
            return RatesSaveOutcome.ConflictReloaded;
        }

        if (_jumpUp is { } jumpUp)
        {
            Section(FeaturesSection)[Existing(Section(FeaturesSection), JumpUpKey)] = jumpUp;
        }

        if (_abyssDungeon is { } abyssDungeon)
        {
            Section(FeaturesSection)[Existing(Section(FeaturesSection), AbyssDungeonKey)] = abyssDungeon;
        }

        if (_guildMembersSafeInPvp is { } guildSafe)
        {
            Section(FeaturesSection)[Existing(Section(FeaturesSection), GuildMembersSafeInPvpKey)] = guildSafe;
        }

        if (_bankCap is { } bankCap)
        {
            Section(CapsSection)[Existing(Section(CapsSection), BankCapKey)] = JsonValue.Create(bankCap);
        }

        if (_levelCap is { } levelCap)
        {
            Section(CapsSection)[Existing(Section(CapsSection), LevelCapKey)] = JsonValue.Create(levelCap);
        }

        foreach (var (rate, value) in _rates)
        {
            Section(GlobalSection)[Existing(Section(GlobalSection), KeyOf(rate))] = JsonValue.Create(value);
        }

        var bytes = Encoding.UTF8.GetBytes(_root.ToJsonString(WriteOptions));
        var directory = System.IO.Path.GetDirectoryName(Path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        try
        {
            using var stream = new FileStream(Path, FileMode.OpenOrCreate, FileAccess.Write, FileShare.ReadWrite);
            stream.Write(bytes, 0, bytes.Length);
            stream.SetLength(bytes.Length);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new HostingException(Loc.F(HostStr.HostServerRatesFileCouldNotBeSaved, Path, ex.Message), Loc.T(HostStr.HostServerRatesFileCloseWhateverHoldsTheFile), ex);
        }

        _jumpUp = null;
        _abyssDungeon = null;
        _guildMembersSafeInPvp = null;
        _bankCap = null;
        _levelCap = null;
        _rates.Clear();
        _loadedHash = Hash(bytes);
        _loadedExisted = true;
        return RatesSaveOutcome.Saved;
    }

    private JsonObject Section(string name)
    {
        var key = Existing(_root, name);
        if (_root[key] is JsonObject section)
        {
            return section;
        }

        section = new JsonObject();
        _root[key] = section;
        return section;
    }

    private static bool? ReadBool(JsonObject root, string section, string key)
    {
        var node = Find(root, section, key);
        return node is not null && node.GetValueKind() is JsonValueKind.True or JsonValueKind.False ? node.GetValue<bool>() : null;
    }

    private static ulong? ReadNumber(JsonObject root, string section, string key)
    {
        var node = Find(root, section, key);
        if (node is null || node.GetValueKind() != JsonValueKind.Number)
        {
            return null;
        }

        var value = node.GetValue<double>();
        return value is >= 0 and <= BankCapMaximum ? (ulong)value : null;
    }

    private static JsonNode? Find(JsonObject root, string section, string key) =>
        root[Existing(root, section)] is JsonObject found ? found[Existing(found, key)] : null;

    private static string Existing(JsonObject container, string name)
    {
        foreach (var pair in container)
        {
            if (string.Equals(pair.Key, name, StringComparison.OrdinalIgnoreCase))
            {
                return pair.Key;
            }
        }

        return name;
    }

    private static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));
}
