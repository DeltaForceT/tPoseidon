using tPoseidon.Core.Game.Quests;
using tPoseidon.Core.LibConfig;

namespace tPoseidon.Core.Game.Monsters;

public enum TimerMonsterEvent
{
    WarnCreate = 0,
    Create = 1,
    WarnRemove = 2,
    Remove = 3,
}

public sealed record TimerMonsterNotice(TimerMonsterState State, TimerMonsterEvent Event);

public sealed class TimerMonsterState
{
    public TimerMonsterState(TimerMonsterRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        Row = row;
        In = row.In;
        Out = row.Out;
        InDaily = row.InDaily;
        OutDaily = row.OutDaily;
        DayOfWeek = row.DayOfWeek;
    }

    public TimerMonsterRow Row { get; }

    public int TimerId => Row.TimerId;

    public int Map => Row.Map;

    public int MonsterId => Row.MonsterId;

    public int TimeType => Row.TimeType;

    public bool Active { get; internal set; }

    public bool Warned { get; internal set; }

    public DateTime? In { get; internal set; }

    public DateTime? Out { get; internal set; }

    public int InDaily { get; internal set; }

    public int OutDaily { get; internal set; }

    public int DayOfWeek { get; internal set; }
}

public sealed class TimerMonsterSchedule
{
    public const int WarnLeadMinutes = 2;
    public const float WarnLeadCycleMinutes = 2.0f;

    private readonly List<TimerMonsterState> _states;
    private readonly IReadOnlySet<int> _allTypeZones;
    private readonly DailyCycle _cycle;
    private readonly object _gate = new();

    public TimerMonsterSchedule(TimerMonsterTables tables, DailyCycle cycle)
    {
        ArgumentNullException.ThrowIfNull(tables);
        ArgumentNullException.ThrowIfNull(cycle);
        _states = tables.Rows.Select(row => new TimerMonsterState(row)).ToList();
        _allTypeZones = tables.AllTypeZones;
        _cycle = cycle;
    }

    public static TimerMonsterSchedule Empty { get; } = new(TimerMonsterTables.Empty, DailyCycle.Empty);

    public IReadOnlyList<TimerMonsterState> States
    {
        get
        {
            lock (_gate)
            {
                return _states.ToArray();
            }
        }
    }

    public IReadOnlySet<int> AllTypeZones => _allTypeZones;

    public IReadOnlyList<TimerMonsterRow> RowsForZone(int mapId) =>
        _states
            .Where(state => state.Map == mapId || (state.Map == TimerMonsterTables.AllZones && _allTypeZones.Contains(mapId)))
            .Select(state => state.Row)
            .ToArray();

    public bool Blocks(int mapId, int monsterId)
    {
        lock (_gate)
        {
            return _states.Any(state => (state.Map == mapId || state.Map == TimerMonsterTables.AllZones) && state.MonsterId == monsterId && !state.Active);
        }
    }

    public IReadOnlyList<TimerMonsterNotice> Tick(DateTimeOffset now, Func<int, bool> hostsZone)
    {
        ArgumentNullException.ThrowIfNull(hostsZone);
        var local = now.LocalDateTime;
        var minute = new DateTime(local.Year, local.Month, local.Day, local.Hour, local.Minute, 0, DateTimeKind.Local);
        var cycleMinute = _cycle.MinuteOfCycle(now);
        var notices = new List<TimerMonsterNotice>();
        lock (_gate)
        {
            foreach (var state in _states)
            {
                if (state.Map != TimerMonsterTables.AllZones && !hostsZone(state.Map)) continue;
                Evaluate(state, minute, cycleMinute, notices);
            }
        }
        return notices;
    }

    public bool TryModify(bool incoming, int timerId, string field, int value, out string log)
    {
        ArgumentNullException.ThrowIfNull(field);
        lock (_gate)
        {
            var state = _states.FirstOrDefault(entry => entry.TimerId == timerId);
            if (state is null)
            {
                log = string.Empty;
                return false;
            }
            var date = incoming ? state.In : state.Out;
            switch (field)
            {
                case "y":
                    date = date is { } y ? TimerMonsterTables.MakeDate(value, y.Month, y.Day, y.Hour, y.Minute) : null;
                    break;
                case "m":
                    date = date is { } m ? TimerMonsterTables.MakeDate(m.Year, value, m.Day, m.Hour, m.Minute) : null;
                    break;
                case "d":
                    date = date is { } d ? TimerMonsterTables.MakeDate(d.Year, d.Month, value, d.Hour, d.Minute) : null;
                    break;
                case "h":
                    date = date is { } h ? TimerMonsterTables.MakeDate(h.Year, h.Month, h.Day, value, h.Minute) : null;
                    break;
                case "min":
                    date = date is { } n ? TimerMonsterTables.MakeDate(n.Year, n.Month, n.Day, n.Hour, value) : null;
                    break;
                case "daily":
                    if (incoming) state.InDaily = value;
                    else state.OutDaily = value;
                    break;
                case "dow":
                    state.DayOfWeek = value;
                    break;
            }
            if (field is "y" or "m" or "d" or "h" or "min")
            {
                if (incoming) state.In = date;
                else state.Out = date;
            }
            log = $"------TIMER MON {(incoming ? "IN" : "OUT")} TIME SET : {field} / {value}-----";
            return true;
        }
    }

    private static bool Less(DateTime? left, DateTime? right) => left is { } a && right is { } b && a < b;

    private static bool LessOrEqual(DateTime? left, DateTime? right) => left is { } a && right is { } b && a <= b;

    private static bool Same(DateTime? left, DateTime? right) => left is { } a && right is { } b && a == b;

    private static int OleDayOfWeek(DateTime value) => (int)value.DayOfWeek + 1;

    private static void Fire(TimerMonsterState state, TimerMonsterEvent kind, List<TimerMonsterNotice> notices)
    {
        switch (kind)
        {
            case TimerMonsterEvent.WarnCreate:
            case TimerMonsterEvent.WarnRemove:
                state.Warned = true;
                break;
            case TimerMonsterEvent.Create:
                state.Warned = false;
                state.Active = true;
                break;
            case TimerMonsterEvent.Remove:
                state.Warned = false;
                state.Active = false;
                break;
        }
        notices.Add(new TimerMonsterNotice(state, kind));
    }

    private void Evaluate(TimerMonsterState state, DateTime now, float? cycleMinute, List<TimerMonsterNotice> notices)
    {
        switch (state.TimeType)
        {
            case 0:
                Absolute(state, now, notices);
                break;
            case 1:
                Daily(state, now, cycleMinute, notices);
                break;
            case 2:
                Weekly(state, now, notices);
                break;
            case 3:
                WeeklyDaily(state, now, cycleMinute, notices);
                break;
        }
    }

    private static void Absolute(TimerMonsterState state, DateTime now, List<TimerMonsterNotice> notices)
    {
        var soon = now.AddMinutes(WarnLeadMinutes);
        if (Less(now, state.In))
        {
            if (Same(soon, state.In) && !state.Warned) Fire(state, TimerMonsterEvent.WarnCreate, notices);
        }
        else if (Same(now, state.In))
        {
            if (!state.Active) Fire(state, TimerMonsterEvent.Create, notices);
        }
        else if (Less(now, state.Out))
        {
            if (Same(soon, state.Out))
            {
                if (!state.Warned) Fire(state, TimerMonsterEvent.WarnRemove, notices);
            }
            else if (!state.Active)
            {
                Fire(state, TimerMonsterEvent.Create, notices);
            }
        }
        else if (LessOrEqual(state.Out, now))
        {
            if (state.Active) Fire(state, TimerMonsterEvent.Remove, notices);
        }
    }

    private static bool InRange(TimerMonsterState state, DateTime now) => LessOrEqual(state.In, now) && LessOrEqual(now, state.Out);

    private void Daily(TimerMonsterState state, DateTime now, float? cycleMinute, List<TimerMonsterNotice> notices)
    {
        if (!InRange(state, now))
        {
            if (state.Active) Fire(state, TimerMonsterEvent.Remove, notices);
            return;
        }
        PhaseWindow(state, cycleMinute, notices);
    }

    private static void Weekly(TimerMonsterState state, DateTime now, List<TimerMonsterNotice> notices)
    {
        if (!InRange(state, now))
        {
            if (state.Active) Fire(state, TimerMonsterEvent.Remove, notices);
            return;
        }
        var soon = now.AddMinutes(WarnLeadMinutes);
        if (OleDayOfWeek(soon) == state.DayOfWeek && !state.Warned && !state.Active) Fire(state, TimerMonsterEvent.WarnCreate, notices);
        if (OleDayOfWeek(now) == state.DayOfWeek && !state.Active) Fire(state, TimerMonsterEvent.Create, notices);
        if (OleDayOfWeek(soon) != state.DayOfWeek && !state.Warned && state.Active) Fire(state, TimerMonsterEvent.WarnRemove, notices);
        if (OleDayOfWeek(now) != state.DayOfWeek && state.Active) Fire(state, TimerMonsterEvent.Remove, notices);
    }

    private void WeeklyDaily(TimerMonsterState state, DateTime now, float? cycleMinute, List<TimerMonsterNotice> notices)
    {
        if (!InRange(state, now))
        {
            if (state.Active) Fire(state, TimerMonsterEvent.Remove, notices);
            return;
        }
        if (OleDayOfWeek(now) == state.DayOfWeek)
        {
            PhaseWindow(state, cycleMinute, notices);
        }
        else if (state.Active)
        {
            Fire(state, TimerMonsterEvent.Remove, notices);
        }
    }

    private void PhaseWindow(TimerMonsterState state, float? cycleMinute, List<TimerMonsterNotice> notices)
    {
        if (cycleMinute is not { } minute) return;
        var inPhase = state.InDaily;
        var outPhase = state.OutDaily;
        var ahead = minute + WarnLeadCycleMinutes;
        if (_cycle.PhaseOfMinute(ahead) == inPhase && !state.Warned && !state.Active) Fire(state, TimerMonsterEvent.WarnCreate, notices);
        var phase = _cycle.PhaseOfMinute(minute);
        if (phase < inPhase || outPhase <= phase)
        {
            if (outPhase < inPhase && (inPhase <= phase || phase < outPhase) && !state.Active) Fire(state, TimerMonsterEvent.Create, notices);
        }
        else if (!state.Active)
        {
            Fire(state, TimerMonsterEvent.Create, notices);
        }
        if (_cycle.PhaseOfMinute(ahead) == outPhase && !state.Warned && state.Active) Fire(state, TimerMonsterEvent.WarnRemove, notices);
        if (phase == outPhase && state.Active) Fire(state, TimerMonsterEvent.Remove, notices);
    }
}
