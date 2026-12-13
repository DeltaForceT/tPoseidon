using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace tPoseidon.Core.Common;

[JsonConverter(typeof(JsonStringEnumConverter<ZoneDropSource>))]
public enum ZoneDropSource
{
    Monsters,
    Drilling,
}

public sealed record ZoneDropRule
{
    public const int MaxCount = 999;

    public bool Enabled { get; init; } = true;

    public ZoneDropSource Source { get; init; }

    public IReadOnlyList<int> Maps { get; init; } = [];

    public int Monster { get; init; }

    public int Item { get; init; }

    public int Count { get; init; } = 1;

    public double Chance { get; init; }

    public bool ReplacesOriginal { get; init; }

    public DateTime? From { get; init; }

    public DateTime? Until { get; init; }

    [JsonIgnore]
    public bool IsValid => Item > 0 && Count is >= 1 and <= MaxCount && double.IsFinite(Chance) && Chance is >= 0 and <= 100 && Monster >= 0 && (From is null || Until is null || From < Until);

    public bool IsActive(DateTime now) => Enabled && (From is not { } from || now >= from) && (Until is not { } until || now < until);

    public bool Covers(ZoneDropSource source, int map, int monster) =>
        Source == source && (Maps.Count == 0 || Maps.Contains(map)) && (Source == ZoneDropSource.Drilling || Monster == 0 || Monster == monster);

    public bool SameScope(ZoneDropRule other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return Source == other.Source && Monster == other.Monster && Maps.Count == other.Maps.Count && Maps.All(other.Maps.Contains);
    }
}

public sealed record ZoneDrops(IReadOnlyList<ZoneDropRule> Rules)
{
    public const string FileName = "zone_drops.json";
    public const int MostRules = 5000;

    private const int MostDraws = 60;
    private static readonly JsonSerializerOptions Format = new() { WriteIndented = true, PropertyNameCaseInsensitive = true };

    public static ZoneDrops Empty { get; } = new([]);

    public static ZoneDrops Parse(string json)
    {
        var read = JsonSerializer.Deserialize<ZoneDrops>(json, Format);
        return read?.Rules is { } rules ? new ZoneDrops(rules.Where(rule => rule is { Maps: not null, IsValid: true }).Take(MostRules).ToList()) : Empty;
    }

    public static ZoneDrops Load(string path) => File.Exists(path) ? Parse(File.ReadAllText(path, Encoding.UTF8)) : Empty;

    public static LiveFile<ZoneDrops> Watch(string path, bool watchForChanges = true, Action<string>? log = null) =>
        new(path, Empty, Load, drops => $"zone drops: {drops.Rules.Count} rules", watchForChanges, log);

    public ZoneDrops With(IEnumerable<ZoneDropRule> more) => new([.. Rules, .. more]);

    public string ToJson() => JsonSerializer.Serialize(this, Format);

    public void Save(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        if (Path.GetDirectoryName(Path.GetFullPath(path)) is { } folder) Directory.CreateDirectory(folder);
        var staging = path + ".new";
        File.WriteAllText(staging, ToJson(), new UTF8Encoding(false));
        File.Move(staging, path, overwrite: true);
    }

    public bool Blocks(ZoneDropSource source, int map, int monster, int item, DateTime now) =>
        Rules.Any(rule => rule.ReplacesOriginal && rule.Item == item && rule.Covers(source, map, monster) && rule.IsActive(now));

    public IReadOnlyList<(int Item, int Count)> MonsterExtras(int map, int monster, DateTime now, Random rng)
    {
        ArgumentNullException.ThrowIfNull(rng);
        if (Rules.Count == 0) return [];
        var extras = new List<(int, int)>();
        foreach (var rule in Rules)
        {
            if (rule.Chance > 0 && rule.Covers(ZoneDropSource.Monsters, map, monster) && rule.IsActive(now) && rng.NextDouble() * 100 < rule.Chance) extras.Add((rule.Item, rule.Count));
        }

        return extras;
    }

    public int Dig(int map, Func<int> original, DateTime now, Random rng)
    {
        ArgumentNullException.ThrowIfNull(original);
        ArgumentNullException.ThrowIfNull(rng);
        if (!Rules.Any(rule => rule.Covers(ZoneDropSource.Drilling, map, 0) && rule.IsActive(now))) return original();
        var roll = rng.NextDouble() * 100;
        var upper = 0.0;
        foreach (var rule in Rules)
        {
            if (!rule.Covers(ZoneDropSource.Drilling, map, 0) || !rule.IsActive(now)) continue;
            upper += rule.Chance;
            if (roll < upper) return rule.Item;
        }

        for (var draw = 0; draw < MostDraws; draw++)
        {
            var item = original();
            if (item == 0 || !Blocks(ZoneDropSource.Drilling, map, 0, item, now)) return item;
        }

        return 0;
    }
}
