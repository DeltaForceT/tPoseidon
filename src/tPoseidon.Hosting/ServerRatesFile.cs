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

public sealed class ServerRatesFile
{
    public const string FileName = "server_rates.json";
    public const ulong BankCapMaximum = 9007199254740991;
    public const string FeaturesSection = "Features";
    public const string CapsSection = "Caps";
    public const string JumpUpKey = "JumpUp";
    public const string BankCapKey = "MaxBankGalder";

    private static readonly JsonSerializerOptions WriteOptions = new() { WriteIndented = true };

    private JsonObject _root = new();
    private string _loadedHash = string.Empty;
    private bool _loadedExisted;
    private bool? _jumpUp;
    private ulong? _bankCap;

    public ServerRatesFile(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        Path = path;
    }

    public string Path { get; }

    public bool Existed => _loadedExisted;

    public bool HasChanges => _jumpUp is not null || _bankCap is not null;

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

    public ulong BankCap
    {
        get => _bankCap ?? ReadNumber(_root, CapsSection, BankCapKey) ?? ServerRates.Default().Caps.MaxBankGalder;
        set
        {
            if (value > BankCapMaximum)
            {
                throw new HostingException($"The bank limit cannot be more than {BankCapMaximum:N0}.", "Use 0 for the original limit of 99,999,999, or a smaller number.", null);
            }

            _bankCap = value;
        }
    }

    public void Load()
    {
        _jumpUp = null;
        _bankCap = null;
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
                ?? throw new HostingException($"{Path} must hold a JSON object.", "Fix or delete the file, then open the settings again.", null);
            _loadedHash = Hash(bytes);
            _loadedExisted = true;
        }
        catch (JsonException ex)
        {
            throw new HostingException($"{Path} is not valid JSON: {ex.Message}", "Fix or delete the file, then open the settings again.", ex);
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

        if (_bankCap is { } bankCap)
        {
            Section(CapsSection)[Existing(Section(CapsSection), BankCapKey)] = JsonValue.Create(bankCap);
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
            throw new HostingException($"{Path} could not be saved: {ex.Message}", "Close whatever holds the file open, then try again.", ex);
        }

        _jumpUp = null;
        _bankCap = null;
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
