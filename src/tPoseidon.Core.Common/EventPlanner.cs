namespace tPoseidon.Core.Common;

public enum PlanLook
{
    NotPlanned,
    Past,
    Active,
    Upcoming,
}

public sealed record PlanEntry(ServerEvent Event, DateTime From, DateTime Until, PlanLook Look)
{
    public bool Planned => Look != PlanLook.NotPlanned;

    public bool Touches(DateTime start, DateTime end) => Until > start && From < end;

    public bool Overlaps(PlanEntry other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return Planned && other.Planned && !ReferenceEquals(Event, other.Event) && Event.Id != other.Event.Id && Until > other.From && From < other.Until;
    }
}

public static class EventPlanner
{
    public static readonly TimeSpan DefaultLength = TimeSpan.FromDays(1);

    public static IReadOnlyList<PlanEntry> Entries(IEnumerable<ServerEvent> events, DateTime from, DateTime until, DateTime now)
    {
        ArgumentNullException.ThrowIfNull(events);
        return events.SelectMany(item => item.Occurrences(from, until).Select(span => new PlanEntry(item, span.From, span.Until, LookOf(item, span.From, span.Until, now))))
            .OrderBy(entry => entry.From).ThenBy(entry => entry.Event.Name, StringComparer.Ordinal).ToList();
    }

    public static PlanLook LookOf(ServerEvent item, DateTime from, DateTime until, DateTime now)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (item.Switch == EventSwitch.Off) return PlanLook.NotPlanned;
        if (now >= until) return PlanLook.Past;
        return now >= from ? PlanLook.Active : PlanLook.Upcoming;
    }

    public static IReadOnlyList<PlanEntry> Clashes(PlanEntry entry, IEnumerable<PlanEntry> all)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(all);
        return all.Where(entry.Overlaps).ToList();
    }

    public static bool HasClash(PlanEntry entry, IEnumerable<PlanEntry> all) => Clashes(entry, all).Count > 0;

    public static EventBoost BoostAt(IEnumerable<PlanEntry> all, DateTime moment)
    {
        ArgumentNullException.ThrowIfNull(all);
        return all.Where(entry => entry.Planned && entry.From <= moment && moment < entry.Until).Aggregate(EventBoost.None, (boost, entry) => boost.And(entry.Event.Boost));
    }

    public static EventBoost BoostOverlap(PlanEntry entry, IEnumerable<PlanEntry> all)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(all);
        var group = Clashes(entry, all).Prepend(entry).ToList();
        var start = group.Max(item => item.From);
        var end = group.Min(item => item.Until);
        return start < end ? group.Aggregate(EventBoost.None, (boost, item) => boost.And(item.Event.Boost)) : entry.Event.Boost;
    }

    public static ServerEvent Plan(ServerEvent item, DateTime from, DateTime until)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(until, from);
        return item with { From = from, Until = until, Switch = EventSwitch.ByDate };
    }

    public static ServerEvent Unplan(ServerEvent item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return item with { Switch = EventSwitch.Off };
    }

    public static ServerEvent Move(ServerEvent item, DateTime occurrenceFrom, DateTime toDay)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (item is not { From: { } from, Until: { } until }) return Plan(item, toDay.Date, toDay.Date + DefaultLength);
        var shift = toDay.Date - occurrenceFrom.Date;
        return Plan(item, from + shift, until + shift);
    }

    public static ServerEvent PlanOnDay(ServerEvent item, DateTime day)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (item is { From: { } from, Until: { } until } && until > from) return Plan(item, day.Date + from.TimeOfDay, day.Date + from.TimeOfDay + (until - from));
        return Plan(item, day.Date, day.Date + DefaultLength);
    }
}
