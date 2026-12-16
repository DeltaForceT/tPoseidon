using System.Text.Json;
using System.Text.Json.Serialization;

namespace tPoseidon.Core.Common;

public sealed class MonsterOverrideEntry
{
    public string? Name { get; set; }
    public int? Level { get; set; }
    public int? MaxHpLv { get; set; }
    public int? MaxMpLv { get; set; }
    public int? ApLv { get; set; }
    public int? AcLv { get; set; }
    public int? DpLv { get; set; }
    public int? MdLv { get; set; }
    public int? Exp { get; set; }
    public int? Tm { get; set; }
    public int? GMin { get; set; }
    public int? GMax { get; set; }
    public int? ItemDropIdx { get; set; }
    public bool? IsBoss { get; set; }
    public int? HitsPerSwing { get; set; }
}

public sealed class MonsterOverrides
{
    public const string FileName = "monster_overrides.json";

    public const string MonsterTable = "MonsterParamEx2";

    public static IReadOnlyList<string> Fields { get; } = ["Name", "Level", "MaxHpLv", "MaxMpLv", "ApLv", "AcLv", "DpLv", "MdLv", "EXP", "TM", "GMin", "GMax", "ItemDropIdx", "IsBoss", "HitsPerSwing"];

    public Dictionary<int, MonsterOverrideEntry> ById { get; init; } = new();

    public static string? ValueOf(MonsterOverrideEntry entry, string field)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return field switch
        {
            "Name" => entry.Name,
            "Level" => Text(entry.Level),
            "MaxHpLv" => Text(entry.MaxHpLv),
            "MaxMpLv" => Text(entry.MaxMpLv),
            "ApLv" => Text(entry.ApLv),
            "AcLv" => Text(entry.AcLv),
            "DpLv" => Text(entry.DpLv),
            "MdLv" => Text(entry.MdLv),
            "EXP" => Text(entry.Exp),
            "TM" => Text(entry.Tm),
            "GMin" => Text(entry.GMin),
            "GMax" => Text(entry.GMax),
            "ItemDropIdx" => Text(entry.ItemDropIdx),
            "IsBoss" => entry.IsBoss is { } boss ? (boss ? "1" : "0") : null,
            "HitsPerSwing" => Text(entry.HitsPerSwing),
            _ => null,
        };
    }

    public MonsterOverrides Masked(Func<int, string, bool> packSets)
    {
        ArgumentNullException.ThrowIfNull(packSets);
        var masked = new Dictionary<int, MonsterOverrideEntry>(ById.Count);
        foreach (var (id, entry) in ById)
        {
            masked[id] = new MonsterOverrideEntry
            {
                Name = Keep(id, "Name", packSets) ? entry.Name : null,
                Level = Keep(id, "Level", packSets) ? entry.Level : null,
                MaxHpLv = Keep(id, "MaxHpLv", packSets) ? entry.MaxHpLv : null,
                MaxMpLv = Keep(id, "MaxMpLv", packSets) ? entry.MaxMpLv : null,
                ApLv = Keep(id, "ApLv", packSets) ? entry.ApLv : null,
                AcLv = Keep(id, "AcLv", packSets) ? entry.AcLv : null,
                DpLv = Keep(id, "DpLv", packSets) ? entry.DpLv : null,
                MdLv = Keep(id, "MdLv", packSets) ? entry.MdLv : null,
                Exp = Keep(id, "EXP", packSets) ? entry.Exp : null,
                Tm = Keep(id, "TM", packSets) ? entry.Tm : null,
                GMin = Keep(id, "GMin", packSets) ? entry.GMin : null,
                GMax = Keep(id, "GMax", packSets) ? entry.GMax : null,
                ItemDropIdx = Keep(id, "ItemDropIdx", packSets) ? entry.ItemDropIdx : null,
                IsBoss = Keep(id, "IsBoss", packSets) ? entry.IsBoss : null,
                HitsPerSwing = Keep(id, "HitsPerSwing", packSets) ? entry.HitsPerSwing : null,
            };
        }

        return new MonsterOverrides { ById = masked };
    }

    public MonsterOverrides WithHits(IReadOnlyDictionary<int, int> hits)
    {
        ArgumentNullException.ThrowIfNull(hits);
        if (hits.Count == 0)
        {
            return this;
        }

        var merged = new Dictionary<int, MonsterOverrideEntry>(ById);
        foreach (var (id, count) in hits)
        {
            var entry = merged.TryGetValue(id, out var known) ? Copy(known) : new MonsterOverrideEntry();
            entry.HitsPerSwing = count;
            merged[id] = entry;
        }

        return new MonsterOverrides { ById = merged };
    }

    private static MonsterOverrideEntry Copy(MonsterOverrideEntry entry) => new()
    {
        Name = entry.Name,
        Level = entry.Level,
        MaxHpLv = entry.MaxHpLv,
        MaxMpLv = entry.MaxMpLv,
        ApLv = entry.ApLv,
        AcLv = entry.AcLv,
        DpLv = entry.DpLv,
        MdLv = entry.MdLv,
        Exp = entry.Exp,
        Tm = entry.Tm,
        GMin = entry.GMin,
        GMax = entry.GMax,
        ItemDropIdx = entry.ItemDropIdx,
        IsBoss = entry.IsBoss,
        HitsPerSwing = entry.HitsPerSwing,
    };

    private static bool Keep(int id, string field, Func<int, string, bool> packSets) => !packSets(id, field);

    private static string? Text(int? value) => value?.ToString(System.Globalization.CultureInfo.InvariantCulture);

    public static MonsterOverrides Default() => new();

    public static MonsterOverrides LoadFromFile(string path)
    {
        var json = File.ReadAllText(path);
        var raw = JsonSerializer.Deserialize<Dictionary<string, MonsterOverrideEntry>>(json, JsonOpts);
        var dict = new Dictionary<int, MonsterOverrideEntry>(raw?.Count ?? 0);
        if (raw is not null)
        {
            foreach (var (k, v) in raw)
            {
                if (!int.TryParse(k, out var id) || v is null) continue;
                dict[id] = v;
            }
        }
        return new MonsterOverrides { ById = dict };
    }

    public MonsterOverrideEntry? Get(int monsterId) =>
        ById.TryGetValue(monsterId, out var e) ? e : null;

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };
}

public sealed class MonsterOverridesProvider : IDisposable
{
    private readonly string _path;
    private readonly FileSystemWatcher? _watcher;
    private MonsterOverrides _raw;
    private MonsterOverrides _current;
    private Func<int, string, bool>? _packSets;
    private IReadOnlyDictionary<int, int> _packHits = new Dictionary<int, int>();
    private readonly object _lock = new();

    public event Action<MonsterOverrides>? OverridesReloaded;

    public MonsterOverridesProvider(string path, bool watchForChanges = true)
    {
        _path = path;
        _raw = LoadOrDefault();
        _current = _raw;

        if (watchForChanges)
        {
            var dir = Path.GetDirectoryName(Path.GetFullPath(path));
            if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
            {
                _watcher = new FileSystemWatcher(dir, Path.GetFileName(path))
                {
                    NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.CreationTime,
                    EnableRaisingEvents = true,
                };
                _watcher.Changed += OnFileChanged;
                _watcher.Created += OnFileChanged;
                _watcher.Deleted += OnFileChanged;
            }
        }
    }

    public string FilePath => _path;

    public MonsterOverrides Current
    {
        get { lock (_lock) return _current; }
    }

    public MonsterOverrides Raw
    {
        get { lock (_lock) return _raw; }
    }

    public void MaskWith(Func<int, string, bool>? packSets, IReadOnlyDictionary<int, int>? packHits = null)
    {
        lock (_lock)
        {
            _packSets = packSets;
            _packHits = packHits ?? new Dictionary<int, int>();
            _current = Build(_raw);
        }
    }

    private MonsterOverrides Build(MonsterOverrides raw) => (_packSets is null ? raw : raw.Masked(_packSets)).WithHits(_packHits);

    public void Reload()
    {
        var fresh = LoadOrDefault();
        MonsterOverrides toNotify;
        lock (_lock)
        {
            _raw = fresh;
            _current = Build(fresh);
            toNotify = _current;
        }

        OverridesReloaded?.Invoke(toNotify);
    }

    private MonsterOverrides LoadOrDefault()
    {
        if (!File.Exists(_path)) return MonsterOverrides.Default();
        try { return MonsterOverrides.LoadFromFile(_path); }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[monster-overrides] failed to load {_path}: {ex.Message} — using defaults");
            return MonsterOverrides.Default();
        }
    }

    private DateTime _lastReload = DateTime.MinValue;
    private static readonly TimeSpan ReloadDebounce = TimeSpan.FromMilliseconds(500);

    private void OnFileChanged(object sender, FileSystemEventArgs e)
    {
        var now = DateTime.UtcNow;
        if (now - _lastReload < ReloadDebounce) return;
        _lastReload = now;
        try { Reload(); }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[monster-overrides] reload failed: {ex.Message}");
        }
    }

    public void Dispose() => _watcher?.Dispose();
}
