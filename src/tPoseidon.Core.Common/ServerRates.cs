using System.Text.Json;
using System.Text.Json.Serialization;

namespace tPoseidon.Core.Common;

public sealed class ServerRates
{
    public sealed class GlobalSection
    {
        public double ExpRate { get; init; } = 1.0;
        public double TmxpRate { get; init; } = 1.0;
        public double GalderRate { get; init; } = 1.0;
        public double DropRate { get; init; } = 1.0;
    }

    public sealed class ExpHelperSection
    {
        [JsonPropertyName("EXP_PCRoom")]
        public double ExpPcRoom { get; init; }

        [JsonPropertyName("EXP_Event")]
        public double ExpEvent { get; init; }

        [JsonPropertyName("TM_PCRoom")]
        public double TmPcRoom { get; init; }

        [JsonPropertyName("TM_Event")]
        public double TmEvent { get; init; }
    }

    public sealed class CapsSection
    {
        public ushort MaxLevel { get; init; }
        public ushort MaxTmLevel { get; init; } = 600;
        public ushort StatPtsPerLevel { get; init; } = 4;
        public ushort MaxStatPtsPerStat { get; init; } = 65535;
        public ulong MaxDamagePerHit { get; init; }
        public ulong MaxHpPool { get; init; }
        public ulong MaxMpPool { get; init; }
        public ulong MaxGalder { get; init; }
        public ulong MaxBankGalder { get; init; }

        public int LevelCapFor(int highestLevelWithData)
        {
            var top = Math.Min(highestLevelWithData, ushort.MaxValue);
            return MaxLevel == 0 ? top : Math.Min(MaxLevel, top);
        }

        public const long KrWalletCap = 2_100_000_000;
        public const long KrBankCap = 99_999_999;

        public static long Limit(ulong cap) => cap == 0 ? long.MaxValue : (long)Math.Min(cap, long.MaxValue);

        public static long WalletLimit(ulong cap) => cap == 0 ? KrWalletCap : Limit(cap);

        public static long BankLimit(ulong cap) => cap == 0 ? KrBankCap : Limit(cap);
    }

    public sealed class CombatSection
    {
        public float CritMultiplier { get; init; } = 1.5f;
        public float PhysFactor { get; init; } = 0.75f;
        public float MagicFactor { get; init; } = 0.9f;
        public float GunFactor { get; init; } = 30f;
        public float GunAccuracyOffset { get; init; } = 48f;
        public bool MobCanCrit { get; init; }
    }

    public sealed class CadenceSection
    {
        public int PlayerBaseMs { get; init; } = 1900;
        public int MobBaseMs { get; init; } = 1500;
        public int MsPerDxPoint { get; init; } = 20;
        public int MinPlayerMs { get; init; } = 600;
        public int MaxPlayerMs { get; init; } = 3000;
        public int MinMobMs { get; init; } = 400;
        public int MaxMobMs { get; init; } = 4000;
    }

    public sealed class FeaturesSection
    {
        public bool JumpUp { get; init; }
        public bool AbyssDungeon { get; init; }
        public bool ShadowSanctuary { get; init; } = true;
        public bool RosemaryExchange { get; init; } = true;
        public bool GuildMembersSafeInPvp { get; init; }
    }

    public sealed class ChancesSection
    {
        public const double None = 1.0;

        public double Compound { get; init; } = None;
        public double Maturing { get; init; } = None;
        public double Refine { get; init; } = None;
        public double Spot { get; init; } = None;
    }

    public GlobalSection Global { get; init; } = new();
    [JsonIgnore]
    public ChancesSection Chances { get; init; } = new();
    public ExpHelperSection ExpHelper { get; init; } = new();
    public CapsSection Caps { get; init; } = new();
    public CombatSection Combat { get; init; } = new();
    public CadenceSection Cadence { get; init; } = new();
    public FeaturesSection Features { get; init; } = new();

    public ServerRates Boosted(EventBoost boost)
    {
        ArgumentNullException.ThrowIfNull(boost);
        if (boost == EventBoost.None) return this;
        return new ServerRates
        {
            Global = new GlobalSection { ExpRate = Global.ExpRate * boost.Exp, TmxpRate = Global.TmxpRate * boost.Tm, GalderRate = Global.GalderRate * boost.Galder, DropRate = Global.DropRate * boost.Drop },
            ExpHelper = ExpHelper,
            Caps = Caps,
            Combat = Combat,
            Cadence = Cadence,
            Features = Features,
            Chances = new ChancesSection { Compound = Chances.Compound * boost.Compound, Maturing = Chances.Maturing * boost.Maturing, Refine = Chances.Refine * boost.Refine, Spot = Chances.Spot * boost.Spot },
        };
    }

    public int ScaleCompoundPercent(int percent) => percent <= 0 || Chances.Compound == ChancesSection.None ? percent : (int)Math.Min(CompoundPercentCeiling, Math.Round(percent * Chances.Compound, MidpointRounding.AwayFromZero));

    public int ScaleMaturingChance(int chance) => chance <= 0 || Chances.Maturing == ChancesSection.None ? chance : (int)Math.Min(int.MaxValue, Math.Round(chance * Chances.Maturing, MidpointRounding.AwayFromZero));

    public float ScaleRefineChance(float chance) => chance <= 0 || Chances.Refine == ChancesSection.None ? chance : (float)Math.Min(RefineChanceCeiling, chance * Chances.Refine);

    public double ScaleSpotChance(double chance) => chance <= 0 || Chances.Spot == ChancesSection.None ? chance : Math.Min(1.0, chance * Chances.Spot);

    public const int CompoundPercentCeiling = 100;
    public const double RefineChanceCeiling = 10000;

    public double ExpBonus(bool member) => (member ? ExpHelper.ExpPcRoom : 0.0) + ExpHelper.ExpEvent;

    public double TmBonus(bool member) => (member ? ExpHelper.TmPcRoom : 0.0) + ExpHelper.TmEvent;

    public long ScaleExp(long baseExp, bool member)
    {
        if (baseExp <= 0) return 0;
        return RoundToLong(baseExp * (1.0 + ExpBonus(member)) * Global.ExpRate);
    }

    public long ScaleTmxp(long baseTmxp, bool member)
    {
        if (baseTmxp <= 0) return 0;
        return RoundToLong(baseTmxp * (1.0 + TmBonus(member)) * Global.TmxpRate);
    }

    public long ScaleGalder(long baseGalder)
    {
        if (baseGalder <= 0) return 0;
        return RoundToLong(baseGalder * Global.GalderRate);
    }

    public double ScaleDropChance(double baseChance)
    {
        if (baseChance <= 0.0) return 0.0;
        var scaled = baseChance * Global.DropRate;
        return scaled > 1.0 ? 1.0 : scaled;
    }

    public static long Multiply(long amount, double rate)
    {
        if (amount <= 0 || rate == 1.0) return amount;
        return RoundToLong(amount * rate);
    }

    public long FieldExp(long gain) => Multiply(gain, Global.ExpRate);

    public long FieldTm(long gain) => Multiply(gain, Global.TmxpRate);

    public int FieldMoney(int amount) => (int)Math.Min(int.MaxValue, Multiply(amount, Global.GalderRate));

    public int DropPasses(Func<double> draw)
    {
        ArgumentNullException.ThrowIfNull(draw);
        var rate = Math.Clamp(Global.DropRate, 0.0, MostDropPasses);
        var whole = (int)rate;
        var part = rate - whole;
        return part > 0 && draw() < part ? whole + 1 : whole;
    }

    public const int MostDropPasses = 20;

    private static long RoundToLong(double v)
    {
        if (v <= 0) return 0;
        if (v >= long.MaxValue) return long.MaxValue;
        return (long)Math.Round(v);
    }

    public static ServerRates LoadFromFile(string path)
    {
        var json = File.ReadAllText(path);
        var rates = JsonSerializer.Deserialize<ServerRates>(json, JsonOpts)
            ?? throw new InvalidDataException($"Failed to deserialize {path}");
        return rates;
    }

    public static ServerRates Default() => new();

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    public string Summary() =>
        $"rates: exp×{Global.ExpRate:0.##} tm×{Global.TmxpRate:0.##} galder×{Global.GalderRate:0.##} drop×{Global.DropRate:0.##}" +
        (HasExpHelperBonuses() ? $" + bonuses[exp_pc={ExpHelper.ExpPcRoom:+0.##;-0.##;0} exp_evt={ExpHelper.ExpEvent:+0.##;-0.##;0} tm_pc={ExpHelper.TmPcRoom:+0.##;-0.##;0} tm_evt={ExpHelper.TmEvent:+0.##;-0.##;0}]" : "") +
        $" caps[lvl={Caps.MaxLevel} tmlvl={Caps.MaxTmLevel} pts/lvl={Caps.StatPtsPerLevel} maxStat={Caps.MaxStatPtsPerStat}]";

    private bool HasExpHelperBonuses() =>
        ExpHelper.ExpPcRoom != 0 || ExpHelper.ExpEvent != 0 ||
        ExpHelper.TmPcRoom != 0 || ExpHelper.TmEvent != 0;
}

public sealed class ServerRatesProvider : IDisposable
{
    private readonly string _path;
    private readonly FileSystemWatcher? _watcher;
    private ServerRates _current;
    private ServerRates _inUse;
    private EventBoost _boost = EventBoost.None;
    private readonly object _lock = new();

    public event Action<ServerRates>? RatesReloaded;

    public ServerRatesProvider(string path, bool watchForChanges = true)
    {
        _path = path;
        _settled = new Timer(_ => Reload(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        _inUse = _current = LoadOrDefault();

        var dir = Path.GetDirectoryName(Path.GetFullPath(path))
            ?? throw new InvalidOperationException($"Cannot resolve directory for {path}");
        if (watchForChanges && Directory.Exists(dir))
        {
            _watcher = new FileSystemWatcher(dir, Path.GetFileName(path))
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName,
                EnableRaisingEvents = true,
            };
            _watcher.Changed += OnFileChanged;
            _watcher.Created += OnFileChanged;
        }
    }

    public ServerRates Current
    {
        get { lock (_lock) return _inUse; }
    }

    public EventBoost Boost
    {
        get { lock (_lock) return _boost; }
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            lock (_lock)
            {
                _boost = value;
                _inUse = _current.Boosted(value);
            }
        }
    }

    public void Reload()
    {
        ServerRates fresh;
        try
        {
            fresh = File.Exists(_path) ? ServerRates.LoadFromFile(_path) : ServerRates.Default();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        {
            Console.Error.WriteLine($"[rates] failed to load {_path}: {ex.Message}; the rates in use stay");
            return;
        }

        ServerRates? toNotify = null;
        lock (_lock)
        {
            _current = fresh;
            _inUse = fresh.Boosted(_boost);
            toNotify = _inUse;
        }
        RatesReloaded?.Invoke(toNotify);
    }

    private ServerRates LoadOrDefault()
    {
        if (!File.Exists(_path))
        {
            return ServerRates.Default();
        }
        try
        {
            return ServerRates.LoadFromFile(_path);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[rates] failed to load {_path}: {ex.Message} — falling back to defaults");
            return ServerRates.Default();
        }
    }

    private readonly Timer _settled;
    private static readonly TimeSpan ReloadDelay = TimeSpan.FromMilliseconds(300);

    private void OnFileChanged(object sender, FileSystemEventArgs e)
    {
        try
        {
            _settled.Change(ReloadDelay, Timeout.InfiniteTimeSpan);
        }
        catch (ObjectDisposedException)
        {
            return;
        }
    }

    public void Dispose()
    {
        _watcher?.Dispose();
        _settled.Dispose();
    }
}
