using System.Globalization;
using tPoseidon.Core.Content;
using tPoseidon.Core.LibConfig;
using tPoseidon.Hosting;

namespace tPoseidon.Panel;

public abstract class RowSessionModel
{
    private readonly IGameDataBackend _backend;
    private readonly PackFlow _flow;
    private readonly Func<ItemEditorSession?> _items;
    private readonly CatalogFollower _follower = new();
    private TableRowSession? _session;
    private bool _loaded;
    private string _loadedClient = string.Empty;

    protected RowSessionModel(IGameDataBackend backend, PackFlow flow, Func<ItemEditorSession?>? items)
    {
        _backend = backend ?? throw new ArgumentNullException(nameof(backend));
        _flow = flow ?? throw new ArgumentNullException(nameof(flow));
        _items = items ?? (() => null);
        _flow.Changed += Raise;
        _flow.Restored += OnRestored;
        _flow.Written += () => _follower.Accept(_backend.CatalogStamp);
    }

    public event Action? Changed;

    public event Action<int>? OpenItemRequested;

    public PackFlow Flow => _flow;

    public bool IsLoaded => _loaded;

    private LoadTracker? _load;

    public LoadTracker Load => _load ??= new LoadTracker(() => LoadingText, () => LoadAsync(_backend.ClientFolder, false));

    public TableRowSession? Session => _session;

    public string NoteText { get; protected set; } = string.Empty;

    public string IssueText { get; protected set; } = string.Empty;

    public string BulkText { get; protected set; } = string.Empty;

    public IReadOnlyList<string> DiffLines { get; private set; } = [];

    public tPoseidon.Core.ClientArt.ClientArtLibrary? Art => _backend.Art;

    public int Total => _session?.Count ?? 0;

    public bool CanSave => !_flow.Busy && _session is not null;

    public bool CanUndo => !_flow.Busy && _session is { CanUndo: true };

    public bool CanRedo => !_flow.Busy && _session is { CanRedo: true };

    public bool CanRevertAll => !_flow.Busy && _session is { ChangeCount: > 0 };

    protected IGameDataBackend Backend => _backend;

    protected ItemEditorSession? Items => _items();

    protected abstract string LoadingText { get; }

    public static string Describe(CellIssue issue) => issue.Code switch
    {
        CellIssueCode.ReadOnlyRow => Loc.T(Str.PetEdFromPack),
        CellIssueCode.UnknownItem => Loc.F(Str.RecipeEdUnknownItem, issue.Detail),
        CellIssueCode.CurveDrop => Loc.F(Str.GrowthEdIssueCurve, issue.Detail),
        CellIssueCode.WeightTotal => Loc.F(Str.GrowthEdIssueWeights, issue.Detail),
        _ => ItemsModel.Describe(issue),
    };

    public RecipeItemInfo ItemInfo(int id)
    {
        if (id <= 0)
        {
            return new RecipeItemInfo(id, string.Empty, null, false);
        }

        if (_items()?.FindAny(id) is { } item)
        {
            return new RecipeItemInfo(id, item.Name, item.IconFile.Length > 0 ? GmArt.Icon(item.IconFile, item.IconBundle) : null, true);
        }

        return new RecipeItemInfo(id, "#" + id.ToString(CultureInfo.InvariantCulture), null, false);
    }

    public IReadOnlyList<ItemListItem> SearchItems(string query, int limit) =>
        _items() is { } items ? [.. items.Search(new ItemFilter { Query = query }).Take(limit)] : [];

    public async Task ShownAsync()
    {
        var folder = _backend.ClientFolder;
        if (!_loaded || !string.Equals(folder, _loadedClient, StringComparison.OrdinalIgnoreCase))
        {
            await LoadAsync(folder, false).ConfigureAwait(true);
        }
        else if (_session is not null && !_follower.IsCurrent(_backend.CatalogStamp))
        {
            await LoadAsync(folder, true).ConfigureAwait(true);
        }
        else
        {
            Reshown();
            _flow.RefreshState();
            Raise();
        }
    }

    public void Undo()
    {
        if (_session?.Undo() == true)
        {
            AfterEdit();
        }
    }

    public void Redo()
    {
        if (_session?.Redo() == true)
        {
            AfterEdit();
        }
    }

    public void RevertAll()
    {
        if (_session?.RevertAll() > 0)
        {
            AfterEdit();
        }
    }

    public void OpenItem(int itemId) => OpenItemRequested?.Invoke(itemId);

    public Task SaveAsync() => _flow.SaveAsync();

    public async Task RestoreBackupAsync(string id)
    {
        if (_session is null)
        {
            return;
        }

        await _flow.RestoreAsync(id).ConfigureAwait(true);
    }

    protected abstract Task<TableRowSession?> OpenAsync(OverridePack pack);

    protected virtual void SessionReady(TableRowSession session)
    {
    }

    protected virtual void Refresh()
    {
    }

    protected virtual void Reshown()
    {
        Refresh();
    }

    protected virtual void ResetSelection()
    {
    }

    protected void AfterEdit()
    {
        _flow.ClearMessages();
        Refresh();
        RefreshDiff();
        _flow.RefreshState();
        Raise();
    }

    protected void RefreshDiff()
    {
        DiffLines = _session is null ? [] : [.. _session.Diff().Select(entry => Loc.F(Str.ItemEdDiffLine, entry.Table, entry.Id, entry.Field, entry.Original, entry.Changed))];
    }

    protected void Raise() => Changed?.Invoke();

    private void OnRestored(OverridePack pack)
    {
        if (_session is null)
        {
            return;
        }

        _session.ReplacePack(pack);
        AfterEdit();
    }

    private async Task LoadAsync(string folder, bool keepDraft)
    {
        NoteText = string.Empty;
        _flow.Fail(string.Empty);
        _flow.StartBusy(LoadingText);
        Load.Begin();
        TableRowSession? session = null;
        var failed = false;
        try
        {
            var pack = keepDraft && _session is not null ? _session.Pack : _backend.LoadPack();
            if (!keepDraft)
            {
                _flow.LoadMeta(pack);
            }

            session = await OpenAsync(pack).ConfigureAwait(true);
            if (session is null)
            {
                NoteText = Loc.T(Str.SkillEdNoData);
            }
        }
        catch (Exception ex) when (PackFlow.IsLoadFailure(ex))
        {
            NoteText = PackFlow.LoadFailureText(ex);
            failed = true;
        }
        finally
        {
            _flow.EndBusy();
        }

        if (session is not null)
        {
            session.ItemName = id => ItemInfo(id).Name;
            session.ItemExists = id => _items() is not { } items || items.FindAny(id) is not null;
            SessionReady(session);
        }

        _session = session;
        _loaded = !failed;
        _loadedClient = folder;
        Load.Finish(session is not null, NoteText);
        _follower.Accept(_backend.CatalogStamp);
        if (!keepDraft)
        {
            ResetSelection();
        }

        Refresh();
        RefreshDiff();
        _flow.RefreshState();
        Raise();
    }
}
