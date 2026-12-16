using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace tPoseidon.Core.Common;

[JsonConverter(typeof(JsonStringEnumConverter<EventSwitch>))]
public enum EventSwitch
{
    Off,
    On,
    ByDate,
}

public sealed record EventPerson
{
    public int Map { get; init; }

    public int Point { get; init; }

    public int Type { get; init; }

    public string Talk { get; init; } = string.Empty;

    public string EventTalk { get; init; } = string.Empty;

    public IReadOnlyList<int> Quests { get; init; } = [];

    public IReadOnlyList<int> AfterQuests { get; init; } = [];

    public int Teleport { get; init; }

    public string Exchange { get; init; } = string.Empty;

    public string Compounder { get; init; } = string.Empty;
}

public sealed record EventGuest(int Map, int Point);

public sealed record EventMonster(int Map, int Monster, int Count)
{
    public const int MaxCount = 300;
}

public sealed record EventLook(int Map, string File);

public sealed record EventBoost(double Exp, double Tm, double Galder, double Drop)
{
    public const double Most = 100;

    public static EventBoost None { get; } = new(1, 1, 1, 1);

    public double Compound { get; init; } = 1;

    public double Maturing { get; init; } = 1;

    public double Refine { get; init; } = 1;

    public double Spot { get; init; } = 1;

    [JsonIgnore]
    public bool IsValid => Fits(Exp) && Fits(Tm) && Fits(Galder) && Fits(Drop) && Fits(Compound) && Fits(Maturing) && Fits(Refine) && Fits(Spot);

    [JsonIgnore]
    public bool ChangesChances => Compound != 1 || Maturing != 1 || Refine != 1 || Spot != 1;

    public EventBoost And(EventBoost other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return new EventBoost(Exp * other.Exp, Tm * other.Tm, Galder * other.Galder, Drop * other.Drop)
        {
            Compound = Compound * other.Compound,
            Maturing = Maturing * other.Maturing,
            Refine = Refine * other.Refine,
            Spot = Spot * other.Spot,
        };
    }

    private static bool Fits(double value) => double.IsFinite(value) && value is >= 0 and <= Most;
}

public sealed record ServerEvent
{
    public const string RatesKind = "rates";
    public const int MaxName = 60;
    public const int MaxMessage = 120;

    public string Id { get; init; } = string.Empty;

    public string Name { get; init; } = string.Empty;

    public string Kind { get; init; } = string.Empty;

    public EventSwitch Switch { get; init; }

    public DateTime? From { get; init; }

    public DateTime? Until { get; init; }

    public bool EveryYear { get; init; }

    public EventBoost Boost { get; init; } = EventBoost.None;

    public string StartMessage { get; init; } = string.Empty;

    public string EndMessage { get; init; } = string.Empty;

    public int RemindMinutes { get; init; }

    public IReadOnlyList<ZoneDropRule> Drops { get; init; } = [];

    public IReadOnlyList<EventPerson> People { get; init; } = [];

    public IReadOnlyList<EventGuest> Guests { get; init; } = [];

    public IReadOnlyList<EventMonster> Monsters { get; init; } = [];

    public IReadOnlyList<EventLook> Looks { get; init; } = [];

    public IReadOnlyList<string> Packs { get; init; } = [];

    [JsonIgnore]
    public bool IsValid => Id.Length > 0 && Boost.IsValid && RemindMinutes >= 0
        && Drops.All(rule => rule is { Maps: not null, IsValid: true })
        && People.All(person => person is { Map: > 0 and <= ushort.MaxValue, Point: >= 0 and <= ushort.MaxValue, Type: > 0, Quests: not null, AfterQuests: not null })
        && Monsters.All(monster => monster is { Map: > 0 and <= ushort.MaxValue, Monster: > 0, Count: > 0 and <= EventMonster.MaxCount })
        && Looks.All(look => look is { Map: > 0, File.Length: > 0 })
        && Guests.All(guest => guest is { Map: > 0 });

    [JsonIgnore]
    public bool IsRateEvent => Kind == RatesKind;

    public bool IsRunning(DateTime now) => Switch switch
    {
        EventSwitch.On => true,
        EventSwitch.ByDate => Window(now) is { } window && now >= window.From && now < window.Until,
        _ => false,
    };

    public IReadOnlyList<(DateTime From, DateTime Until)> Occurrences(DateTime rangeFrom, DateTime rangeUntil)
    {
        if (From is null && Until is null || rangeUntil <= rangeFrom) return [];
        if (From is not { } from || Until is not { } until)
        {
            var open = (From ?? DateTime.MinValue, Until ?? DateTime.MaxValue);
            return EveryYear || open.Item2 <= rangeFrom || open.Item1 >= rangeUntil ? [] : [open];
        }

        if (until <= from) return [];
        if (!EveryYear) return until > rangeFrom && from < rangeUntil ? [(from, until)] : [];
        var found = new List<(DateTime From, DateTime Until)>();
        for (var years = rangeFrom.Year - until.Year - 1; years <= rangeUntil.Year - from.Year + 1; years++)
        {
            var start = from.AddYears(years);
            var end = until.AddYears(years);
            if (end > rangeFrom && start < rangeUntil) found.Add((start, end));
        }

        return found;
    }

    public (DateTime From, DateTime Until)? Window(DateTime now)
    {
        if (From is null && Until is null) return null;
        if (From is not { } from || Until is not { } until) return EveryYear ? null : (From ?? DateTime.MinValue, Until ?? DateTime.MaxValue);
        if (until <= from) return null;
        if (!EveryYear) return (from, until);
        for (var years = now.Year - from.Year - 1; years <= now.Year - from.Year + 1; years++)
        {
            var end = until.AddYears(years);
            if (now < end) return (from.AddYears(years), end);
        }

        return null;
    }
}

public sealed record ServerEvents(IReadOnlyList<ServerEvent> Events)
{
    public const string FileName = "events.json";
    public const int MostEvents = 500;

    private static readonly JsonSerializerOptions Format = new() { WriteIndented = true, PropertyNameCaseInsensitive = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    public static ServerEvents Empty { get; } = new([]);

    public static ServerEvents Parse(string json)
    {
        var read = JsonSerializer.Deserialize<ServerEvents>(json, Format);
        return read?.Events is { } events
            ? new ServerEvents(events.Where(item => item is { Boost: not null, Drops: not null, People: not null, Guests: not null, Monsters: not null, Looks: not null, Packs: not null, IsValid: true }).DistinctBy(item => item.Id, StringComparer.Ordinal).Take(MostEvents).ToList())
            : Empty;
    }

    public static ServerEvents Load(string path) => File.Exists(path) ? Parse(File.ReadAllText(path, Encoding.UTF8)) : Empty;

    public static LiveFile<ServerEvents> Watch(string path, bool watchForChanges = true, Action<string>? log = null) =>
        new(path, Empty, Load, events => $"events: {events.Events.Count}", watchForChanges, log);

    public string ToJson() => JsonSerializer.Serialize(this, Format);

    public void Save(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        if (Path.GetDirectoryName(Path.GetFullPath(path)) is { } folder) Directory.CreateDirectory(folder);
        var staging = path + ".new";
        File.WriteAllText(staging, ToJson(), new UTF8Encoding(false));
        File.Move(staging, path, overwrite: true);
    }

    public IReadOnlyList<ServerEvent> Running(DateTime now) => Events.Where(item => item.IsRunning(now)).ToList();

    public IReadOnlyDictionary<int, string> Looks(DateTime now)
    {
        var looks = new SortedDictionary<int, string>();
        foreach (var look in Running(now).SelectMany(item => item.Looks)) looks.TryAdd(look.Map, look.File);
        return looks;
    }
}
