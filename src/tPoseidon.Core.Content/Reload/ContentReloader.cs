using System.Globalization;
using System.Text.Json;
using tPoseidon.Core.LibConfig;

namespace tPoseidon.Core.Content;

public interface IContentWorld
{
    ContentWorldOutcome Apply(WorldContent content, IReadOnlyList<MapReloadChange> changes);
}

public sealed record ContentWorldOutcome(int NpcsPlaced, int NpcsRemoved, int MonstersRespawned);

public enum ContentReloadState
{
    Applied,
    Unchanged,
    Refused,
    Failed,
}

public sealed record ContentReloadResult(ContentReloadState State, int PacksLoaded, int PacksRefused, IReadOnlyList<MapReloadChange> Changes, ContentWorldOutcome Outcome, IReadOnlyList<string> Messages, string Fingerprint, DateTimeOffset At)
{
    public bool Ok => State is ContentReloadState.Applied or ContentReloadState.Unchanged;
}

public sealed class PreparedContentReload
{
    internal PreparedContentReload(List<string> messages, ContentReloadResult? final, ServerContent? next, WorldContent? built, WorldContent? baseline, IReadOnlyList<MapReloadChange> changes)
    {
        Messages = messages;
        Final = final;
        Next = next;
        Built = built;
        Baseline = baseline;
        Changes = changes;
    }

    public ContentReloadResult? Final { get; }

    public IReadOnlyList<MapReloadChange> Changes { get; }

    internal List<string> Messages { get; }

    internal ServerContent? Next { get; }

    internal WorldContent? Built { get; }

    internal WorldContent? Baseline { get; }
}

public sealed class ContentReloader
{
    private static readonly string[] HotTablePrefixes = ["NpcTalk_", "NpcMsg_", "Mon_", "CharacterInfo"];

    private readonly ServerContentSettings _settings;
    private readonly IContentWorld _world;
    private readonly Action<string>? _log;
    private readonly object _baselineGate = new();
    private ServerContent _current;
    private WorldContent? _baseline;
    private Task<WorldContent>? _baselineTask;

    public ContentReloader(ServerContentSettings settings, ServerContent current, IContentWorld world, Action<string>? log = null)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _current = current ?? throw new ArgumentNullException(nameof(current));
        _world = world ?? throw new ArgumentNullException(nameof(world));
        _log = log;
    }

    public ServerContent Current => _current;

    public Task StartBaseline() => BaselineTask();

    public ContentReloadResult Reload() => Commit(Prepare());

    public PreparedContentReload Prepare()
    {
        var messages = new List<string>();
        void Say(string text)
        {
            messages.Add(text);
            _log?.Invoke(text);
        }

        Say(ContentMessages.Text(ContentMessages.ReloadStart));
        ServerContent next;
        WorldContent built;
        WorldContent baseline;
        try
        {
            baseline = BaselineTask().GetAwaiter().GetResult();
            next = ServerContent.Probe(_settings);
            var refused = next.Packs.Where(pack => !pack.Accepted).ToList();
            if (refused.Count > 0)
            {
                foreach (var pack in refused)
                {
                    Say(ContentMessages.Text(ContentMessages.ReloadRefused, [pack.Id, Number(pack.Issues.Count(issue => issue.Severity == IssueSeverity.Error))]));
                    foreach (var issue in pack.Issues.Where(issue => issue.Severity == IssueSeverity.Error).Take(20)) Say(issue.Describe());
                }

                return Finished(Result(ContentReloadState.Refused, next, [], new ContentWorldOutcome(0, 0, 0), messages), messages);
            }

            built = WorldContentBuilder.Build(next);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or InvalidOperationException or UnauthorizedAccessException or JsonException or FormatException)
        {
            Say(ContentMessages.Text(ContentMessages.ReloadFailed, [ex.GetType().Name + ": " + ex.Message]));
            return Finished(Result(ContentReloadState.Failed, _current, [], new ContentWorldOutcome(0, 0, 0), messages), messages);
        }

        foreach (var note in built.Notes) Say(note);
        var restart = HotOnly(next);
        if (restart.Count > 0) Say(ContentMessages.Text(ContentMessages.ReloadRestart, [string.Join(", ", restart)]));
        var changes = WorldContentBuilder.Compare(baseline, built);
        if (changes.Count == 0 && string.Equals(next.Fingerprint, _current.Fingerprint, StringComparison.Ordinal))
        {
            Say(ContentMessages.Text(ContentMessages.ReloadUnchanged));
            return Finished(Result(ContentReloadState.Unchanged, next, changes, new ContentWorldOutcome(0, 0, 0), messages), messages);
        }

        return new PreparedContentReload(messages, null, next, built, baseline, changes);
    }

    public ContentReloadResult Commit(PreparedContentReload prepared)
    {
        ArgumentNullException.ThrowIfNull(prepared);
        if (prepared.Final is { } final) return final;
        var messages = prepared.Messages;
        var next = prepared.Next!;
        var built = prepared.Built!;
        var changes = prepared.Changes;
        if (!ReferenceEquals(prepared.Baseline, _baseline)) throw new InvalidOperationException("The prepared content reload was built against an older world and is not applied.");
        void Say(string text)
        {
            messages.Add(text);
            _log?.Invoke(text);
        }

        ContentWorldOutcome outcome;
        try
        {
            outcome = _world.Apply(built, changes);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or InvalidOperationException or UnauthorizedAccessException)
        {
            Say(ContentMessages.Text(ContentMessages.ReloadFailed, [ex.GetType().Name + ": " + ex.Message]));
            return Result(ContentReloadState.Failed, _current, changes, new ContentWorldOutcome(0, 0, 0), messages);
        }

        tPoseidon.Core.DataCatalog.SharedCatalog.Register(_settings.LibConfigPath, built.Catalog, next.Supplement.Name);
        ServerContent.Adopt(next);
        _current = next;
        lock (_baselineGate)
        {
            _baseline = built;
            _baselineTask = Task.FromResult(built);
        }

        Say(ContentMessages.Text(ContentMessages.ReloadApplied, [Number(changes.Count), Number(outcome.NpcsPlaced), Number(outcome.NpcsRemoved), Number(outcome.MonstersRespawned), Number(changes.Count(change => change.Portals)), Number(changes.Count(change => change.Geometry))]));
        return Result(ContentReloadState.Applied, next, changes, outcome, messages);
    }

    private static PreparedContentReload Finished(ContentReloadResult result, List<string> messages) => new(messages, result, null, null, null, result.Changes);

    private Task<WorldContent> BaselineTask()
    {
        lock (_baselineGate)
        {
            if (_baselineTask is { IsFaulted: false, IsCanceled: false } running) return running;
            var content = _current;
            _baselineTask = Task.Run(() =>
            {
                var built = WorldContentBuilder.Build(content);
                lock (_baselineGate) _baseline ??= built;
                return built;
            });
            _baselineTask.ContinueWith(
                task => _log?.Invoke(ContentMessages.Text(ContentMessages.ReloadFailed, [task.Exception!.GetBaseException().GetType().Name + ": " + task.Exception.GetBaseException().Message])),
                CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
            return _baselineTask;
        }
    }

    private static IReadOnlyList<string> HotOnly(ServerContent content) =>
        [.. content.AcceptedPacks.SelectMany(pack => pack.Tables).Select(table => table.Name).Where(name => !HotTablePrefixes.Any(prefix => name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase)];

    private static ContentReloadResult Result(ContentReloadState state, ServerContent content, IReadOnlyList<MapReloadChange> changes, ContentWorldOutcome outcome, IReadOnlyList<string> messages) =>
        new(state, content.Packs.Count(pack => pack.Accepted), content.Packs.Count(pack => !pack.Accepted), changes, outcome, messages, content.Fingerprint, DateTimeOffset.UtcNow);

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);
}
