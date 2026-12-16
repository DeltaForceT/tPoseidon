using System.Globalization;
using System.Text.Json;
using tPoseidon.Core.Common;
using tPoseidon.Core.Content;
using tPoseidon.Core.DataCatalog;
using tPoseidon.Hosting;
using tPoseidon.Hosting.Content;
using tPoseidon.Hosting.Events;

namespace tPoseidon.Panel;

public sealed record EventPlace(int Map, string Name, IReadOnlyList<string> Looks);

public sealed record EventStander(int Map, int Point, int Type);

public sealed record EventPack(string Id, string Name);

public sealed record EventHunt(string Name, string Giver);

public sealed record EventsData(DropsData Drops, EventFacts Facts, IReadOnlyList<EventPlace> Places, IReadOnlyList<EventStander> Standers, IReadOnlyDictionary<int, string> Quests, IReadOnlyDictionary<int, EventHunt> Hunts, string ClientFolder);

public interface IEventsBackend
{
    bool ServersRunning { get; }

    string CatalogStamp => string.Empty;

    Task<EventsData> LoadAsync();

    ServerEvents LoadEvents();

    void SaveEvents(ServerEvents events);

    IReadOnlyList<EventPack> Packs();

    void TurnPackOn(string id);

    Task<KeeperOutcome> DressAsync();
}

public sealed class EventsBackend(PanelHost host) : IEventsBackend
{
    private readonly DropsBackend _drops = new(host);

    public bool ServersRunning => host.AnyServerRunning();

    public string CatalogStamp => _drops.CatalogStamp;

    public async Task<EventsData> LoadAsync()
    {
        var drops = await _drops.LoadAsync().ConfigureAwait(false);
        return await Task.Run(() =>
        {
            var settings = host.Settings ?? throw new HostingException(Loc.T(Str.DropsNoGameData));
            var catalog = HostingContent.Catalog(ServerClientData.LibConfigOrClient(settings), host.Paths, settings);
            return Describe(drops, catalog, settings.ClientFolder);
        }).ConfigureAwait(false);
    }

    public static EventsData Describe(DropsData drops, StoreCatalog catalog, string clientFolder)
    {
        ArgumentNullException.ThrowIfNull(drops);
        ArgumentNullException.ThrowIfNull(catalog);
        const string prefix = "NpcTalk_";
        var maps = catalog.Maps.ToMapInfo();
        var folder = string.IsNullOrWhiteSpace(clientFolder) ? string.Empty : ClientFolder.MapFolder(clientFolder);
        var places = maps.Where(map => map.Md3FileName.Length > 0).DistinctBy(map => Path.GetFileName(map.Md3FileName), StringComparer.OrdinalIgnoreCase)
            .Select(map => new EventPlace(map.Id, map.Name.Trim(), HasLooks(folder, map.Md3FileName) ? MapLooks.Find(folder, map.Md3FileName) : []))
            .Where(place => place.Looks.Count > 0).ToList();
        var byTable = catalog.Npcs.NpcTalkTables.ToLookup(row => row.MapName, StringComparer.Ordinal);
        var standers = maps.Where(map => map.NpcTable.Length > 0).SelectMany(map => byTable[map.NpcTable.StartsWith(prefix, StringComparison.Ordinal) ? map.NpcTable[prefix.Length..] : map.NpcTable].Select(row => new EventStander(map.Id, row.PosId, row.Type))).Distinct().ToList();
        var quests = catalog.Quests.Info.Rows.GroupBy(quest => quest.Id).ToDictionary(group => group.Key, group => group.First().Name.Trim());
        var hunts = catalog.Monsters.MonsterQuestInfo.GroupBy(hunt => hunt.Id).ToDictionary(group => group.Key, group => new EventHunt(group.First().Name.Trim(), group.First().Client.Trim()));
        var talks = catalog.Npcs.NpcMsgTables.Select(row => row.TableName).ToHashSet(StringComparer.Ordinal);
        var mapIds = maps.Select(map => (int)map.Id).ToHashSet();
        var monsters = catalog.Monsters.MonsterParamEx2.Select(monster => monster.Id).ToHashSet();
        var facts = new EventFacts(id => quests.ContainsKey(id) || hunts.ContainsKey(id), talks.Contains, item => drops.Catalog.Items.Find(item) is not null, monsters.Contains, mapIds.Contains, (map, look) => places.Any(place => place.Map == map && place.Looks.Contains(look, StringComparer.OrdinalIgnoreCase)));
        return new EventsData(drops, facts, places, standers, quests, hunts, clientFolder);
    }

    public ServerEvents LoadEvents() => ServerEvents.Load(host.Keeper.EventsFile);

    public void SaveEvents(ServerEvents events)
    {
        ArgumentNullException.ThrowIfNull(events);
        events.Save(host.Keeper.EventsFile);
    }

    public IReadOnlyList<EventPack> Packs()
    {
        using var packs = new ContentPacksBackend(host.Paths, () => host.Settings);
        return packs.OpenFolder().List().Where(entry => entry.Readable && entry.Id != MapLooks.PackId).Select(entry => new EventPack(entry.Id, entry.Name)).ToList();
    }

    public void TurnPackOn(string id)
    {
        using var packs = new ContentPacksBackend(host.Paths, () => host.Settings);
        EventDressing.Switch(packs.OpenFolder(), id, on: true);
    }

    public Task<KeeperOutcome> DressAsync() => host.Keeper.RunAsync();

    private static bool HasLooks(string folder, string file) =>
        folder.Length > 0 && Directory.Exists(folder) && Directory.EnumerateFiles(folder, Path.GetFileNameWithoutExtension(ClientFiles.Normalize(file.Trim())) + MapLooks.Marker + "*.md3").Any();
}

public enum PlanView
{
    Month,
    Week,
    Day,
}

public sealed class EventsModel(IEventsBackend backend)
{
    private readonly IEventsBackend _backend = backend ?? throw new ArgumentNullException(nameof(backend));
    private readonly CatalogFollower _follower = new();
    private List<ServerEvent> _events = [];

    public event Action? Changed;

    public Func<DateTime> Now { get; init; } = () => DateTime.Now;

    public EventsData? Data { get; private set; }

    public string Problem { get; private set; } = string.Empty;

    public string Status { get; private set; } = string.Empty;

    public bool StatusIsProblem { get; private set; }

    public bool Busy { get; private set; }

    public string SelectedId { get; private set; } = string.Empty;

    public IReadOnlyList<ServerEvent> Events => _events;

    public ServerEvent? Selected => _events.Find(item => item.Id == SelectedId);

    public IReadOnlyList<EventPack> Packs { get; private set; } = [];

    public bool PlannerOpen { get; private set; }

    public PlanView View { get; private set; } = PlanView.Month;

    public DateTime Anchor { get; private set; }

    public DateTime PickedDay { get; private set; }

    public void OpenPlanner(bool open)
    {
        PlannerOpen = open;
        if (open && Anchor == default)
        {
            Anchor = Now().Date;
            PickedDay = Anchor;
        }

        Changed?.Invoke();
    }

    public void ShowView(PlanView view)
    {
        View = view;
        Changed?.Invoke();
    }

    public void StepPlanner(int direction)
    {
        Anchor = View switch
        {
            PlanView.Month => new DateTime(Anchor.Year, Anchor.Month, 1).AddMonths(direction),
            PlanView.Week => Anchor.AddDays(7 * direction),
            _ => Anchor.AddDays(direction),
        };
        Changed?.Invoke();
    }

    public void PlannerToday()
    {
        Anchor = Now().Date;
        PickedDay = Anchor;
        Changed?.Invoke();
    }

    public void PickDay(DateTime day)
    {
        PickedDay = day.Date;
        if (View == PlanView.Day) Anchor = PickedDay;
        Changed?.Invoke();
    }

    public DateTime FirstDay() => View switch
    {
        PlanView.Month => StartOfWeek(new DateTime(Anchor.Year, Anchor.Month, 1)),
        PlanView.Week => StartOfWeek(Anchor),
        _ => Anchor.Date,
    };

    public int DayCount() => View switch
    {
        PlanView.Month => 42,
        PlanView.Week => 7,
        _ => 1,
    };

    public static DateTime StartOfWeek(DateTime day) => day.Date.AddDays(-(int)day.DayOfWeek);

    public IReadOnlyList<PlanEntry> PlanEntries(DateTime from, DateTime until) => EventPlanner.Entries(_events, from, until, Now());

    public IReadOnlyList<PlanEntry> PlanEntriesShown() => PlanEntries(FirstDay(), FirstDay().AddDays(DayCount()));

    public bool PlanEvent(string id, DateTime from, DateTime until, bool everyYear)
    {
        if (until <= from) return Say(Loc.T(Str.DropsBadDate), problem: true);
        return EditEvent(id, old => EventPlanner.Plan(old, from, until) with { EveryYear = everyYear }, Loc.F(Str.EventsPlanned, _events.Find(item => item.Id == id)?.Name ?? string.Empty));
    }

    public bool MoveEntry(PlanEntry entry, DateTime day)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return EditEvent(entry.Event.Id, old => EventPlanner.Move(old, entry.From, day), Loc.F(Str.EventsPlanned, entry.Event.Name));
    }

    public bool Unplan(string id) => EditEvent(id, EventPlanner.Unplan, Loc.F(Str.EventsUnplanned, _events.Find(item => item.Id == id)?.Name ?? string.Empty));

    public bool NewOnDay(bool rates, DateTime day)
    {
        if (!(rates ? AddRates() : AddEmpty())) return false;
        return Selected is { } made && EditEvent(made.Id, old => EventPlanner.PlanOnDay(old, day), Loc.F(Str.EventsPlanned, made.Name));
    }

    public static string RatesText(EventBoost boost)
    {
        ArgumentNullException.ThrowIfNull(boost);
        var parts = new List<(Str Label, double Value)> { (Str.RatesExp, boost.Exp), (Str.RatesTm, boost.Tm), (Str.RatesGalder, boost.Galder), (Str.RatesDrop, boost.Drop), (Str.EventsRateCompound, boost.Compound), (Str.EventsRateMaturing, boost.Maturing), (Str.EventsRateRefine, boost.Refine), (Str.EventsRateSpot, boost.Spot) };
        return string.Join(", ", parts.Where(part => part.Value != 1).Select(part => Loc.F(Str.EventsRateTimes, Loc.T(part.Label), part.Value.ToString("0.##", Loc.Culture))));
    }

    public EventBoost ActiveBoost() => _events.Where(item => item.IsRunning(Now())).Aggregate(EventBoost.None, (boost, item) => boost.And(item.Boost));

    public string ActiveRatesText() => RatesText(ActiveBoost()) is { Length: > 0 } text ? Loc.F(Str.EventsRatesNow, text) : Loc.T(Str.EventsRatesNoneNow);

    public async Task LoadAsync()
    {
        try
        {
            var stamp = _backend.CatalogStamp;
            if (Data is null || !_follower.IsCurrent(stamp))
            {
                Problem = string.Empty;
                Data = await _backend.LoadAsync().ConfigureAwait(true);
                _follower.Accept(stamp);
            }

            _events = _backend.LoadEvents().Events.ToList();
            Packs = _backend.Packs();
        }
        catch (Exception ex) when (FashionBackend.IsFailure(ex) || ex is HostingException or JsonException)
        {
            Problem = ex.Message;
        }

        if (Selected is null) SelectedId = _events.FirstOrDefault()?.Id ?? string.Empty;
        Changed?.Invoke();
    }

    public void Choose(string id)
    {
        if (SelectedId == id) return;
        SelectedId = id;
        Status = string.Empty;
        Changed?.Invoke();
    }

    public IReadOnlyList<string> ReadyKinds() => Data is { } data ? ReadyEvents.Kinds.Where(kind => _events.TrueForAll(item => item.Kind != kind) && ReadyEvents.Make(kind, data.Facts, Now()) is not null).ToList() : [];

    public static string KindName(string kind) => Loc.T(kind switch
    {
        ReadyEvents.Halloween => Str.EventsHalloween,
        ReadyEvents.Christmas => Str.EventsChristmas,
        ReadyEvents.NewYear => Str.EventsNewYear,
        ReadyEvents.Valentine => Str.EventsValentine,
        ServerEvent.RatesKind => Str.EventsRatesKind,
        _ => Str.EventsMyEvent,
    });

    public bool AddReady(string kind)
    {
        if (Data is not { } data || ReadyEvents.Make(kind, data.Facts, Now()) is not { } made) return false;
        var name = KindName(kind);
        var start = Loc.T(kind switch
        {
            ReadyEvents.Halloween => Str.EventsHalloweenStart,
            ReadyEvents.Christmas => Str.EventsChristmasStart,
            ReadyEvents.NewYear => Str.EventsNewYearStart,
            _ => Str.EventsValentineStart,
        });
        return Add(made with { Name = name, StartMessage = start, EndMessage = Loc.F(Str.EventsOverMessage, name), RemindMinutes = 60 });
    }

    public bool AddRates()
    {
        var name = KindName(ServerEvent.RatesKind);
        for (var number = 2; _events.Exists(item => item.Name == name); number++) name = KindName(ServerEvent.RatesKind) + " " + number.ToString(CultureInfo.InvariantCulture);
        var start = new DateTime(Now().Year, Now().Month, Now().Day, Now().Hour, 0, 0).AddHours(1);
        return Add(new ServerEvent
        {
            Id = Guid.NewGuid().ToString("N"),
            Name = name,
            Kind = ServerEvent.RatesKind,
            From = start,
            Until = start.AddDays(2),
            Boost = new EventBoost(2, 2, 1, 1),
            StartMessage = Loc.F(Str.EventsRatesStart, name),
            EndMessage = Loc.F(Str.EventsOverMessage, name),
        });
    }

    public bool AddEmpty()
    {
        var name = KindName(string.Empty);
        for (var number = 2; _events.Exists(item => item.Name == name); number++) name = KindName(string.Empty) + " " + number.ToString(CultureInfo.InvariantCulture);
        return Add(new ServerEvent { Id = Guid.NewGuid().ToString("N"), Name = name });
    }

    public bool Edit(Func<ServerEvent, ServerEvent> change, string? done = null) => EditEvent(SelectedId, change, done);

    public bool EditEvent(string id, Func<ServerEvent, ServerEvent> change, string? done = null)
    {
        ArgumentNullException.ThrowIfNull(change);
        if (_events.Find(item => item.Id == id) is not { } old) return false;
        var changed = change(old);
        if (!changed.IsValid) return Say(Loc.T(Str.EventsNotValid), problem: true);
        var events = _events.ToList();
        events[events.FindIndex(item => item.Id == old.Id)] = changed;
        return Save(events, (done ?? Loc.F(Str.EventsSaved, changed.Name)) + " " + Loc.T(_backend.ServersRunning ? Str.DropsLive : Str.DropsAtStart));
    }

    public async Task<bool> SwitchAsync(EventSwitch to)
    {
        if (Selected is not { } item || Busy) return false;
        if (to == EventSwitch.ByDate && (item.From is null || item.Until is null)) return Say(Loc.T(Str.EventsNeedsDates), problem: true);
        var now = Now();
        var after = item with { Switch = to };
        var text = after.IsRunning(now) ? Loc.F(Str.EventsIsOn, item.Name) : to == EventSwitch.ByDate ? Loc.F(Str.EventsWillStart, item.Name, StateOf(after)) : Loc.F(Str.EventsIsOff, item.Name);
        return Edit(old => old with { Switch = to }, text) && await DressAsync().ConfigureAwait(true);
    }

    public async Task<bool> WearAsync(int map, string look)
    {
        if (!Edit(old => old with { Looks = old.Looks.Where(other => other.Map != map).Concat(look.Length == 0 ? [] : [new EventLook(map, look)]).ToList() })) return false;
        return await DressAsync().ConfigureAwait(true);
    }

    public async Task<bool> UsePackAsync(string id, bool use)
    {
        if (!Edit(old => old with { Packs = old.Packs.Where(other => other != id).Concat(use ? [id] : Array.Empty<string>()).ToList() })) return false;
        return Release(use ? [] : [id]) && await DressAsync().ConfigureAwait(true);
    }

    public async Task<bool> RemoveAsync()
    {
        if (Selected is not { } item) return false;
        if (!Save(_events.Where(other => other.Id != item.Id).ToList(), Loc.F(Str.EventsRemoved, item.Name))) return false;
        SelectedId = _events.FirstOrDefault()?.Id ?? string.Empty;
        return Release(item.Packs) && await DressAsync().ConfigureAwait(true);
    }

    public async Task<bool> RefreshLooksAsync(string id)
    {
        if (_events.Find(item => item.Id == id) is not { } item || (item.Looks.Count == 0 && item.Packs.Count == 0) || Busy) return false;
        return await DressAsync().ConfigureAwait(true);
    }

    public IDropsBackend DropsOfSelected() => new EventDrops(this, SelectedId);

    public string StateOf(ServerEvent item)
    {
        ArgumentNullException.ThrowIfNull(item);
        var now = Now();
        if (item.IsRunning(now)) return item.Switch == EventSwitch.ByDate && item.Window(now) is { } running && running.Until < DateTime.MaxValue ? Loc.F(Str.EventsRunningUntil, DropsModel.Text(running.Until)) : Loc.T(Str.EventsRunning);
        if (item.Switch != EventSwitch.ByDate || item.Window(now) is not { } window) return Loc.T(Str.DropsOff);
        return now < window.From ? Loc.F(Str.EventsStarts, DropsModel.Text(window.From)) : Loc.T(Str.EventsOver);
    }

    public bool IsRunning(ServerEvent item) => item is not null && item.IsRunning(Now());

    public string NpcName(int type) => Data?.Drops.Catalog.CharacterNames.GetValueOrDefault(type) is { Length: > 0 } name ? name : "#" + type.ToString(CultureInfo.InvariantCulture);

    public GmArt? NpcArt(int type) => Data?.Drops.Catalog.CharacterFile(type) is { Length: > 0 } file ? GmArt.Sprite(file) : null;

    public string MapName(int map) => Data?.Drops.Catalog.MapName(map) ?? "#" + map.ToString(CultureInfo.InvariantCulture);

    public string QuestNames(EventPerson person)
    {
        ArgumentNullException.ThrowIfNull(person);
        return string.Join(", ", person.Quests.Select(id => QuestName(id, NpcName(person.Type))));
    }

    private string QuestName(int id, string giver)
    {
        var quest = Data?.Quests.GetValueOrDefault(id);
        var hunt = Data?.Hunts.GetValueOrDefault(id);
        if (hunt is { Name.Length: > 0 } && (string.IsNullOrEmpty(quest) || hunt.Giver == giver)) return hunt.Name;
        return string.IsNullOrEmpty(quest) ? "#" + id.ToString(CultureInfo.InvariantCulture) : quest;
    }

    public IReadOnlyList<EventStander> StandersOn(int map) => Data?.Standers.Where(stander => stander.Map == map && Selected?.Guests.Contains(new EventGuest(map, stander.Point)) != true).ToList() ?? [];

    public static string LookName(string look)
    {
        ArgumentNullException.ThrowIfNull(look);
        return look.ToLowerInvariant() switch
        {
            "" => Loc.T(Str.EventsLookNormal),
            "map_sq00_event01" => Loc.T(Str.EventsChristmas),
            "map_sq00_event02" => Loc.T(Str.EventsHalloween),
            "map_sq00_event03" => Loc.T(Str.EventsLookStatue),
            "map_sq00_event04" => Loc.T(Str.EventsLookBarriers),
            _ => look[(look.LastIndexOf(MapLooks.Marker, StringComparison.OrdinalIgnoreCase) + 1)..],
        };
    }

    public bool Say(string text, bool problem)
    {
        Status = text;
        StatusIsProblem = problem;
        Changed?.Invoke();
        return !problem;
    }

    private bool Add(ServerEvent item)
    {
        SelectedId = item.Id;
        return Save([.. _events, item], Loc.F(Str.EventsAdded, item.Name));
    }

    private bool Save(List<ServerEvent> events, string done)
    {
        try
        {
            _backend.SaveEvents(new ServerEvents(events));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Say(Loc.F(Str.EventsNotSaved, ex.Message), problem: true);
        }

        _events = events;
        return Say(done, problem: false);
    }

    private bool Release(IReadOnlyList<string> packs)
    {
        try
        {
            foreach (var id in packs.Where(id => !_events.Exists(item => item.Packs.Contains(id)))) _backend.TurnPackOn(id);
            return true;
        }
        catch (Exception ex) when (ex is HostingException or IOException or UnauthorizedAccessException)
        {
            return Say(ex.Message, problem: true);
        }
    }

    private async Task<bool> DressAsync()
    {
        var done = Status;
        Busy = true;
        Changed?.Invoke();
        var outcome = await _backend.DressAsync().ConfigureAwait(true);
        Busy = false;
        if (outcome.Problem.Length > 0) return Say(done + " " + Loc.T(Str.EventsNotDressed) + " " + outcome.Problem, problem: true);
        return Say(outcome.Changed ? done + " " + EventKeeper.Describe(outcome) : done, problem: false);
    }

    private sealed class EventDrops(EventsModel model, string id) : IDropsBackend
    {
        public bool ServersRunning => model._backend.ServersRunning;

        public Task<DropsData> LoadAsync() => Task.FromResult(model.Data!.Drops);

        public ZoneDrops LoadRules() => new(model._events.Find(item => item.Id == id)?.Drops ?? []);

        public void SaveRules(ZoneDrops rules)
        {
            var events = model._events.Select(item => item.Id == id ? item with { Drops = rules.Rules } : item).ToList();
            model._backend.SaveEvents(new ServerEvents(events));
            model._events = events;
            model.Changed?.Invoke();
        }
    }
}
