namespace tPoseidon.Core.MapEdit.Scripts;

public enum EditorMode
{
    Easy,
    Script,
}

public enum ScriptOrigin
{
    Original,
    NoDialogue,
    Saved,
    New,
}

public sealed record NpcEditTarget(int Type, int MapId, int X, int Y, string Name, string SpriteFile);

public sealed record NpcSaveOutcome(string? Path, IReadOnlyList<NpcScriptIssue> Issues, string? Error);

public sealed class NpcDialogueEditor
{
    private readonly NpcScriptStore? _store;
    private readonly Func<IReadOnlyList<tPoseidon.Core.Game.Scripting.Library.ScriptSource>>? _extras;
    private string? _existingPath;
    private string _savedText;
    private readonly int _importedHandBack;
    private IReadOnlyList<NpcBlock> _body;
    private string _text;
    private IReadOnlyList<NpcScriptIssue> _issues = [];
    private NpcScriptReadResult _read;

    public NpcDialogueEditor(NpcEditTarget target, NpcScriptStore? store, IReadOnlyList<OriginalMessage> original, Func<IReadOnlyList<tPoseidon.Core.Game.Scripting.Library.ScriptSource>>? extras = null)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(original);
        Target = target;
        _store = store;
        _extras = extras;
        Script = NpcScriptTarget.Override(target.Type, target.MapId, target.X, target.Y);
        var found = store?.Find(target.Type, target.MapId, target.X, target.Y);
        if (found is not null)
        {
            _existingPath = found.Path;
            _savedText = found.Text;
            _text = found.Text;
            _read = found.Read;
            _body = found.Read.Document?.Body ?? [];
            if (found.Read.Document is { } document) Script = document.Target;
            Origin = ScriptOrigin.Saved;
            Mode = found.Read.InBlockSet ? EditorMode.Easy : EditorMode.Script;
        }
        else
        {
            var import = OriginalDialogue.Import(original);
            _importedHandBack = import.HandedBack;
            _body = import.Body;
            Origin = original.Count > 0 ? ScriptOrigin.Original : ScriptOrigin.NoDialogue;
            _text = _body.Count > 0 ? NpcScriptWriter.Write(new NpcScriptDocument(Script, _body)) : string.Empty;
            _savedText = _text;
            _read = new NpcScriptReadResult(new NpcScriptDocument(Script, _body), NpcScriptReadFailure.None, 0, 0, string.Empty);
            Mode = EditorMode.Easy;
        }

        Revalidate();
    }

    public event Action? Changed;

    public event Action? Saved;

    public NpcEditTarget Target { get; }

    public NpcScriptTarget Script { get; private set; }

    public EditorMode Mode { get; private set; }

    public ScriptOrigin Origin { get; private set; }

    public IReadOnlyList<NpcBlock> Body => _body;

    public string Text => _text;

    public IReadOnlyList<NpcScriptIssue> Issues => _issues;

    public NpcScriptReadResult Read => _read;

    public bool InBlockSet => _read.InBlockSet;

    public int ImportedHandBack => _importedHandBack;

    public string? FilePath => _existingPath;

    public bool Dirty => !string.Equals(_text, _savedText, StringComparison.Ordinal);

    public bool CanSave => Dirty && _issues.Count == 0 && _text.Length > 0 && _store is not null;

    public string ScriptText => _text;

    public void SetBody(IReadOnlyList<NpcBlock> body)
    {
        ArgumentNullException.ThrowIfNull(body);
        _body = body;
        _text = NpcScriptWriter.Write(new NpcScriptDocument(Script, body));
        _read = new NpcScriptReadResult(new NpcScriptDocument(Script, body), NpcScriptReadFailure.None, 0, 0, string.Empty);
        Revalidate();
        Changed?.Invoke();
    }

    public void SetText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        _text = text;
        _read = NpcScriptReader.Read(text);
        if (_read.Document is { } document)
        {
            _body = document.Body;
            Script = document.Target;
        }

        Revalidate();
        Changed?.Invoke();
    }

    public bool SwitchTo(EditorMode mode)
    {
        if (mode == Mode) return true;
        if (mode == EditorMode.Easy)
        {
            if (!_read.InBlockSet || _issues.Count > 0) return false;
            Mode = mode;
            Changed?.Invoke();
            return true;
        }

        Mode = mode;
        Changed?.Invoke();
        return true;
    }

    public NpcSaveOutcome Save()
    {
        if (_store is null) return new NpcSaveOutcome(null, _issues, null);
        if (_issues.Count > 0) return new NpcSaveOutcome(null, _issues, null);
        try
        {
            var text = _text.EndsWith('\n') ? _text : _text + "\n";
            var path = _store.Save(Target.Type, Target.MapId, Target.X, Target.Y, text, _existingPath);
            return Recorded(path, text);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new NpcSaveOutcome(null, _issues, ex.Message);
        }
    }

    public NpcSaveOutcome Delete()
    {
        if (_store is null || _existingPath is null) return new NpcSaveOutcome(null, _issues, null);
        try
        {
            NpcScriptStore.Delete(_existingPath);
            Saved?.Invoke();
            return new NpcSaveOutcome(_existingPath, _issues, null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new NpcSaveOutcome(null, _issues, ex.Message);
        }
    }

    public DialoguePreviewSession Preview(PreviewSample? sample = null, PreviewWorld? world = null) => new(_text, sample, _extras?.Invoke(), world);

    public IReadOnlyList<tPoseidon.Core.Game.Scripting.Library.ScriptSource> Extras => _extras?.Invoke() ?? [];

    public void Recheck()
    {
        Revalidate();
        Changed?.Invoke();
    }

    private NpcSaveOutcome Recorded(string path, string text)
    {
        _existingPath = path;
        _savedText = text;
        _text = text;
        Origin = ScriptOrigin.Saved;
        Saved?.Invoke();
        Changed?.Invoke();
        return new NpcSaveOutcome(path, _issues, null);
    }

    private void Revalidate() => _issues = _text.Length == 0 ? [] : NpcScriptCheck.Validate(_text, null, _extras?.Invoke());
}
