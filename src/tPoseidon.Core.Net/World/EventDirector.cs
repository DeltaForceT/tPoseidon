using tPoseidon.Core.Common;
using tPoseidon.Core.LibConfig;

namespace tPoseidon.Core.Net.World;

public sealed class EventDirectorParts
{
    public required Func<ServerEvents> Events { get; init; }

    public required Func<int, string?> NpcTableOf { get; init; }

    public required Func<ushort, IReadOnlyList<(ushort Id, NpcPoint Point)>> PointsOf { get; init; }

    public required Action<IReadOnlyList<ushort>> PeopleChanged { get; init; }

    public required Action<ushort> MonstersChanged { get; init; }

    public required Action<EventBoost> BoostChanged { get; init; }

    public required Func<string, CancellationToken, Task> Announce { get; init; }

    public Func<int, IEnumerable<int>>? AlsoTaken { get; init; }

    public Action<string>? Log { get; init; }
}

public sealed class EventDirector(EventDirectorParts parts)
{
    private const string NpcTablePrefix = "NpcTalk_";

    private readonly Dictionary<string, DateTime> _reminded = new(StringComparer.Ordinal);
    private IReadOnlyList<ServerEvent> _running = [];
    private ServerEvents? _seen;
    private (ZoneDrops Base, IReadOnlyList<ServerEvent> Running, ZoneDrops Result)? _drops;

    public IReadOnlyList<ServerEvent> Running => _running;

    public async Task TickAsync(DateTime now, CancellationToken ct = default)
    {
        var events = parts.Events();
        var running = events.Running(now);
        var first = _seen is null;
        if (first || !ReferenceEquals(events, _seen) || !running.SequenceEqual(_running))
        {
            var before = _running;
            var known = _seen ?? ServerEvents.Empty;
            _running = running;
            _seen = events;
            parts.BoostChanged(running.Aggregate(EventBoost.None, (boost, item) => boost.And(item.Boost)));
            var people = MapsOf(before, known).Union(MapsOf(running, events)).Where(map => map is > 0 and <= ushort.MaxValue).Select(map => (ushort)map).ToList();
            if (people.Count > 0) parts.PeopleChanged(people);
            foreach (var map in before.Concat(running).SelectMany(item => item.Monsters).Select(monster => monster.Map).Distinct())
            {
                if (!MonstersIn(before, map).SequenceEqual(MonstersIn(running, map))) parts.MonstersChanged((ushort)map);
            }

            foreach (var item in running.Where(item => before.All(old => old.Id != item.Id)))
            {
                parts.Log?.Invoke($"event '{item.Name}' is running");
                _reminded[item.Id] = now;
                if (!first && item.StartMessage.Length > 0) await parts.Announce(item.StartMessage, ct).ConfigureAwait(false);
            }

            foreach (var item in before.Where(item => running.All(next => next.Id != item.Id)))
            {
                parts.Log?.Invoke($"event '{item.Name}' is over");
                _reminded.Remove(item.Id);
                if (item.EndMessage.Length > 0) await parts.Announce(item.EndMessage, ct).ConfigureAwait(false);
            }
        }

        foreach (var item in running.Where(item => item is { RemindMinutes: > 0, StartMessage.Length: > 0 }))
        {
            if (now - _reminded.GetValueOrDefault(item.Id, now) < TimeSpan.FromMinutes(item.RemindMinutes)) continue;
            _reminded[item.Id] = now;
            await parts.Announce(item.StartMessage, ct).ConfigureAwait(false);
        }
    }

    public ZoneDrops Drops(ZoneDrops rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        var running = _running;
        if (running.Count == 0) return rules;
        if (_drops is { } known && ReferenceEquals(known.Base, rules) && ReferenceEquals(known.Running, running)) return known.Result;
        var result = rules.With(running.SelectMany(item => item.Drops));
        _drops = (rules, running, result);
        return result;
    }

    public IReadOnlyDictionary<int, int> MonstersOn(int map) =>
        MonstersIn(_running, map).GroupBy(monster => monster.Monster).ToDictionary(group => group.Key, group => Math.Min(EventMonster.MaxCount, group.Sum(monster => monster.Count)));

    public IReadOnlyList<NpcTalkEntry> People(IReadOnlyList<NpcTalkEntry> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var events = parts.Events();
        var running = _running;
        var here = running.SelectMany(item => item.Guests).ToHashSet();
        var away = events.Events.SelectMany(item => item.Guests).Where(guest => !here.Contains(guest)).Select(guest => (Name: TableOf(guest.Map), guest.Point)).Where(guest => guest.Name is not null).ToHashSet();
        var people = running.SelectMany(item => item.People).ToList();
        if (away.Count == 0 && people.Count == 0) return rows;
        var result = rows.Where(row => !away.Contains((row.MapName, row.PosId))).ToList();
        foreach (var group in people.GroupBy(person => person.Map))
        {
            if (TableOf(group.Key) is not { } table)
            {
                parts.Log?.Invoke($"map {group.Key} has no NPC list; its event people stay away");
                continue;
            }

            var points = parts.PointsOf((ushort)group.Key);
            var taken = rows.Where(row => row.MapName == table).Select(row => row.PosId).Concat(parts.AlsoTaken?.Invoke(group.Key) ?? []).ToHashSet();
            foreach (var person in group)
            {
                if (FreePoint(person.Point, points, taken) is not { } point)
                {
                    parts.Log?.Invoke($"no free place on map {group.Key} for event NPC {person.Type}");
                    continue;
                }

                taken.Add(point);
                result.Add(RowOf(person, table, point));
            }
        }

        return result;
    }

    private static int? FreePoint(int wanted, IReadOnlyList<(ushort Id, NpcPoint Point)> points, HashSet<int> taken)
    {
        var free = points.Where(point => !taken.Contains(point.Id)).ToList();
        if (free.Count == 0) return null;
        if (free.Any(point => point.Id == wanted)) return wanted;
        var spot = points.FirstOrDefault(point => point.Id == wanted).Point;
        return free.MinBy(point => Square(point.Point.X - spot.X) + Square(point.Point.Y - spot.Y)).Id;
    }

    private static double Square(double value) => value * value;

    private static NpcTalkEntry RowOf(EventPerson person, string table, int point) => new()
    {
        Type = person.Type,
        PosId = point,
        MapName = table,
        MsgTable = person.Talk,
        EventMsgTable = person.EventTalk,
        TeleportId = person.Teleport,
        ExchangeShopTable = person.Exchange,
        CompounderTable = person.Compounder,
        QuestId0 = person.Quests.ElementAtOrDefault(0),
        QuestId1 = person.Quests.ElementAtOrDefault(1),
        QuestId2 = person.Quests.ElementAtOrDefault(2),
        QuestId3 = person.Quests.ElementAtOrDefault(3),
        QuestId4 = person.Quests.ElementAtOrDefault(4),
        ActiveQuestId0 = person.AfterQuests.ElementAtOrDefault(0),
        ActiveQuestId1 = person.AfterQuests.ElementAtOrDefault(1),
        ActiveQuestId2 = person.AfterQuests.ElementAtOrDefault(2),
    };

    private static List<EventMonster> MonstersIn(IReadOnlyList<ServerEvent> running, int map) => running.SelectMany(item => item.Monsters).Where(monster => monster.Map == map).ToList();

    private static IEnumerable<int> MapsOf(IReadOnlyList<ServerEvent> running, ServerEvents all) =>
        running.SelectMany(item => item.People).Select(person => person.Map).Concat(all.Events.SelectMany(item => item.Guests).Select(guest => guest.Map)).Distinct();

    private string? TableOf(int map)
    {
        var table = parts.NpcTableOf(map)?.Trim() ?? string.Empty;
        if (table.StartsWith(NpcTablePrefix, StringComparison.Ordinal)) table = table[NpcTablePrefix.Length..];
        return table.Length == 0 ? null : table;
    }
}
