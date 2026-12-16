using tPoseidon.Core.Game.Scripting.Library;
using tPoseidon.Core.MapEdit.Scripts;

namespace tPoseidon.Core.MapEdit.Quests;

public sealed record QuestSaveOutcome(string? Path, IReadOnlyList<QuestIssue> Issues, string? Error);

public sealed class QuestEditor
{
    private readonly QuestStore _store;
    private readonly Func<string?, QuestCheckContext> _context;
    private readonly Action? _saved;
    private QuestDefinition _draft;
    private string _savedJson;
    private IReadOnlyList<QuestIssue> _issues = [];

    public QuestEditor(QuestStore store, QuestDefinition draft, bool isNew, Func<string?, QuestCheckContext> context, Action? saved = null)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _draft = draft ?? throw new ArgumentNullException(nameof(draft));
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _saved = saved;
        IsNew = isNew;
        HandEdited = !isNew && _store.Find(draft.Id) is { HandEdited: true };
        _savedJson = isNew ? string.Empty : QuestJson.Write(draft);
        Revalidate();
    }

    public event Action? Changed;

    public QuestDefinition Draft => _draft;

    public bool IsNew { get; private set; }

    public bool HandEdited { get; private set; }

    public IReadOnlyList<QuestIssue> Issues => _issues;

    public bool Dirty => !string.Equals(QuestJson.Write(_draft), _savedJson, StringComparison.Ordinal);

    public bool CanSave => Dirty && _issues.Count == 0 && !HandEdited;

    public string ScriptText => QuestScriptWriter.Write(_draft);

    public void Update(Func<QuestDefinition, QuestDefinition> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        if (HandEdited) return;
        _draft = change(_draft);
        Revalidate();
        Changed?.Invoke();
    }

    public QuestSaveOutcome Save()
    {
        if (HandEdited) return new QuestSaveOutcome(null, _issues, null);
        if (_issues.Count > 0) return new QuestSaveOutcome(null, _issues, null);
        try
        {
            if (IsNew && _store.Find(_draft.Id) is not null) return new QuestSaveOutcome(null, [new QuestIssue("id", Loc.F(MapStr.QuestIdTaken, _draft.Id))], null);
            var path = _store.Save(_draft);
            _savedJson = QuestJson.Write(_draft);
            IsNew = false;
            tPoseidon.Core.Content.CatalogHub.Notify(tPoseidon.Core.Content.CatalogSources.QuestEditor);
            _saved?.Invoke();
            Changed?.Invoke();
            return new QuestSaveOutcome(path, _issues, null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new QuestSaveOutcome(null, _issues, ex.Message);
        }
    }

    public QuestSaveOutcome Delete()
    {
        try
        {
            var removed = _store.Delete(_draft.Id);
            if (removed) _saved?.Invoke();
            return new QuestSaveOutcome(removed ? _store.ScriptPathOf(_draft.Id) : null, _issues, null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new QuestSaveOutcome(null, _issues, ex.Message);
        }
    }

    public QuestPlaytest Playtest(PreviewSample? sample = null) => new(_draft, _store.Sources(_draft.Id), sample);

    private void Revalidate() => _issues = QuestCheck.Validate(_draft, _context(_draft.Id));
}

public sealed class QuestPlaytest
{
    private readonly QuestDefinition _quest;
    private readonly IReadOnlyList<ScriptSource> _sources;
    private readonly PreviewSample _sample;
    private DialoguePreviewSession? _session;

    public QuestPlaytest(QuestDefinition quest, IReadOnlyList<ScriptSource> others, PreviewSample? sample = null)
    {
        _quest = quest ?? throw new ArgumentNullException(nameof(quest));
        ArgumentNullException.ThrowIfNull(others);
        _sample = sample ?? PreviewSample.Default;
        _sources = [.. others, new ScriptSource("quest-under-test.tscript", QuestScriptWriter.Write(quest))];
        World = PreviewWorld.From(_sample);
    }

    public PreviewWorld World { get; private set; }

    public PreviewPage? Current => _session?.Current;

    public bool InDialogue => _session is { Current.Kind: PreviewKind.Next or PreviewKind.Menu };

    public long State => World.QuestState(_quest.Id);

    public void Talk()
    {
        var text = NpcScriptWriter.Write(new NpcScriptDocument(NpcScriptTarget.Override(1, null, null, null), [new QuestBlock(_quest.Id)]));
        _session = new DialoguePreviewSession(text, _sample, _sources, World);
        if (!InDialogue) Finish();
    }

    public void Advance()
    {
        _session?.Advance();
        if (!InDialogue) Finish();
    }

    public void Choose(int option)
    {
        _session?.Choose(option);
        if (!InDialogue) Finish();
    }

    public void Finish()
    {
        if (_session is null) return;
        World = _session.ResultingWorld;
    }

    public void Kill(long monsterId) => World = QuestSimulator.Kill(_sources, World, monsterId, _sample);

    public void SetItems(long itemId, long count) => World.Items[itemId] = count;

    public void SetLevel(long level) => World.Level = level;

    public void Reset()
    {
        World = PreviewWorld.From(_sample);
        _session = null;
    }

    public long Counter(int step, long monsterId) => World.Variable(QuestDefinition.CounterName(_quest.Id, step, monsterId));
}
