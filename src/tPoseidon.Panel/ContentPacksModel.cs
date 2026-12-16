using System.Globalization;
using tPoseidon.Core.Content;

namespace tPoseidon.Panel;

public sealed record ContentPackLine(string Id, string Name, int Version, bool Enabled, bool Readable, int Tables, int Rows, int Errors, int Warnings, bool Checked, bool Accepted);

public sealed record ContentIssueLine(bool IsError, string Text, string? Table, string? Key, string? Column);

public sealed record ContentColumn(string Name, string DataType, bool IsKey, string Inherited);

public sealed record ContentClaimOffer(string Table, PackIdRange? Range, int FreeBlocks, string? Problem);

public sealed record ContentReloadSummary(string State, int MapsChanged, int NpcsPlaced, int NpcsRemoved, int MonstersRespawned, IReadOnlyList<string> Messages);

public sealed record ContentPacksEnvironment(
    ContentPackFolder Folder,
    Func<Task<ContentBase>> LoadBase,
    Func<ContentOptions> Options,
    Func<CancellationToken, Task<ContentReloadSummary?>> Reload,
    Func<Task<string>>? Publish)
{
    public Func<string>? BaseStamp { get; init; }
}

public sealed class ContentPacksModel
{
    private readonly ContentPacksEnvironment _environment;
    private readonly List<ContentPackLine> _packs = [];
    private readonly List<ContentIssueLine> _issues = [];
    private readonly CatalogFollower _follower = new();
    private ContentBase? _base;
    private int _checkTicket;
    private Task _checkTask = Task.CompletedTask;

    public ContentPacksModel(ContentPacksEnvironment environment)
    {
        _environment = environment ?? throw new ArgumentNullException(nameof(environment));
    }

    public event Action? Changed;

    private string _seen = string.Empty;

    public TimeSpan CheckDelay { get; set; } = TimeSpan.FromMilliseconds(700);

    public IReadOnlyList<ContentPackLine> Packs => _packs;

    public IReadOnlyList<ContentIssueLine> Issues => _issues;

    public PackDraft? Draft { get; private set; }

    public bool IsNewDraft { get; private set; }

    public bool Dirty { get; private set; }

    public bool BaseReady => _base is not null;

    public bool BaseFailed { get; private set; }

    public bool Checking { get; private set; }

    public bool? DraftAccepted { get; private set; }

    public string Status { get; private set; } = string.Empty;

    public string? SelectedTable { get; private set; }

    public ContentPackFolder Folder => _environment.Folder;

    public Task CheckTask => _checkTask;

    public async Task LoadBaseAsync()
    {
        var stamp = _environment.BaseStamp?.Invoke() ?? string.Empty;
        if (_base is not null && _follower.IsCurrent(stamp)) return;
        try
        {
            _base = await _environment.LoadBase().ConfigureAwait(true);
            _follower.Accept(stamp);
            BaseFailed = false;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or InvalidOperationException or ArgumentException or UnauthorizedAccessException)
        {
            BaseFailed = true;
            SetStatus(Loc.F(Str.ContentPageTheGameDataCouldNotBe, ex.Message));
        }

        Raise();
        if (_base is not null) await CheckFolderAsync().ConfigureAwait(true);
    }

    public void Refresh()
    {
        Rebuild(null);
        Raise();
    }

    public void CatchUp()
    {
        if (FolderStamp() == _seen)
        {
            return;
        }

        if (Draft is { } draft && !Dirty && !IsNewDraft && Folder.OpenDraft(draft.Id) is { } stored)
        {
            Draft = stored;
            if (SelectedTable is { } table && stored.Tables.All(entry => entry.Name != table))
            {
                SelectedTable = stored.Tables.FirstOrDefault()?.Name;
            }
        }

        Refresh();
        if (_base is not null)
        {
            _ = CheckFolderAsync();
        }
    }

    private string FolderStamp() => Directory.Exists(Folder.Folder)
        ? string.Join('|', new DirectoryInfo(Folder.Folder).EnumerateFiles().OrderBy(file => file.Name, StringComparer.Ordinal).Select(file => $"{file.Name}:{file.Length}:{file.LastWriteTimeUtc.Ticks}"))
        : string.Empty;

    public async Task CheckFolderAsync()
    {
        if (_base is null)
        {
            Refresh();
            return;
        }

        var data = _base;
        if (!TryOptions(out var options))
        {
            Refresh();
            return;
        }

        var files = ContentChecker.FindPackFiles(Folder.Folder);
        var result = await Task.Run(() => ContentChecker.Check(files, data, options)).ConfigureAwait(true);
        Rebuild(result);
        Raise();
    }

    public void SelectTable(string? name)
    {
        SelectedTable = name;
        Raise();
    }

    public ContentClaimOffer Offer(string table, long count)
    {
        var data = RequireBase();
        if (string.IsNullOrWhiteSpace(table) || !data.HasTable(table)) return new ContentClaimOffer(table, null, 0, ContentMessages.Text(ContentMessages.ClaimTableUnknown, [table]));
        if (!ClaimFinder.HasSingleKey(data, table)) return new ContentClaimOffer(table, null, 0, ContentMessages.Text(ContentMessages.FolderNoSingleKey, [table]));
        var taken = ClaimFinder.Taken(table, Folder.EnabledPacks(Draft?.Id), Draft);
        var blocks = ClaimFinder.FreeBlocks(data, table, taken);
        var found = ClaimFinder.Find(data, table, count, taken);
        return found is null
            ? new ContentClaimOffer(table, null, blocks.Count, ContentMessages.Text(ContentMessages.FolderNoFreeBlock, [count.ToString(CultureInfo.InvariantCulture), table]))
            : new ContentClaimOffer(table, found, blocks.Count, null);
    }

    public ContentClaimOffer AddClaim(string table, long count)
    {
        var draft = RequireDraft();
        var offer = Offer(table, count);
        if (offer.Range is { } range)
        {
            draft.AddClaim(table, range);
            Touch();
        }
        else
        {
            SetStatus(offer.Problem ?? string.Empty);
            Raise();
        }

        return offer;
    }

    public void RemoveClaim(string table, PackIdRange range)
    {
        RequireDraft().RemoveClaim(table, range);
        Touch();
    }

    public PackDraft StartNew(string id, string name, string author, string description)
    {
        Draft = new PackDraft(id, name) { Author = author, Description = description };
        IsNewDraft = true;
        Dirty = true;
        DraftAccepted = null;
        SelectedTable = null;
        _issues.Clear();
        Raise();
        return Draft;
    }

    public PackFolderResult CreateDraft()
    {
        var draft = RequireDraft();
        var result = Folder.Create(draft);
        if (result.Done)
        {
            CatalogHub.Notify(CatalogSources.ContentPacks);
            IsNewDraft = false;
            Dirty = false;
            SetStatus(Loc.F(Str.ContentPageCreatedThePack, draft.Id));
            Rebuild(null);
            ScheduleCheck();
        }
        else
        {
            SetStatus(result.Refusal ?? string.Empty);
        }

        Raise();
        return result;
    }

    public bool Open(string id)
    {
        var draft = Folder.OpenDraft(id);
        if (draft is null)
        {
            SetStatus(ContentMessages.Text(ContentMessages.FolderNotFound, [id]));
            Raise();
            return false;
        }

        Draft = draft;
        IsNewDraft = false;
        Dirty = false;
        DraftAccepted = null;
        SelectedTable = draft.Tables.FirstOrDefault()?.Name;
        _issues.Clear();
        ScheduleCheck();
        Raise();
        return true;
    }

    public void CloseDraft()
    {
        Draft = null;
        IsNewDraft = false;
        Dirty = false;
        DraftAccepted = null;
        SelectedTable = null;
        _issues.Clear();
        Interlocked.Increment(ref _checkTicket);
        Raise();
    }

    public void SetHeader(string name, int version, string author, string description)
    {
        var draft = RequireDraft();
        draft.Name = name;
        draft.Version = version;
        draft.Author = author;
        draft.Description = description;
        Touch();
    }

    public DraftTable AddTable(string name, string? like)
    {
        var draft = RequireDraft();
        var data = RequireBase();
        var table = draft.AddTable(name, data.HasTable(name) ? null : (string.IsNullOrWhiteSpace(like) ? null : like.Trim()));
        SelectedTable = table.Name;
        Touch();
        return table;
    }

    public void RemoveTable(string name)
    {
        RequireDraft().RemoveTable(name);
        if (string.Equals(SelectedTable, name, StringComparison.Ordinal)) SelectedTable = RequireDraft().Tables.FirstOrDefault()?.Name;
        Touch();
    }

    public void SetTableLike(string table, string? like)
    {
        RequireDraft().Table(table)!.Like = string.IsNullOrWhiteSpace(like) ? null : like.Trim();
        Touch();
    }

    public string? KeyColumnOf(string table) => _base?.Table(table)?.KeyFields is { Count: 1 } keys ? keys[0].Name : (LikeOf(table) is { } like ? _base?.Table(like)?.KeyFields is { Count: 1 } likeKeys ? likeKeys[0].Name : null : null);

    public string? NextKey(string table)
    {
        var draft = RequireDraft();
        var column = KeyColumnOf(table);
        if (column is null) return null;
        var used = new HashSet<long>();
        foreach (var row in draft.Table(table)?.Rows ?? [])
        {
            if (long.TryParse(row.Get(column), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var key)) used.Add(key);
        }

        foreach (var range in draft.ClaimsOf(table).OrderBy(range => range.From))
        {
            for (var key = range.From; key <= range.To; key++)
            {
                if (!used.Contains(key)) return key.ToString(CultureInfo.InvariantCulture);
            }
        }

        return null;
    }

    public DraftRow AddRow(string table)
    {
        var draft = RequireDraft();
        if (draft.Table(table) is null) throw new ArgumentException(table, nameof(table));
        var row = draft.AddRow(table, KeyColumnOf(table), NextKey(table));
        Touch();
        return row;
    }

    public void RemoveRow(string table, DraftRow row)
    {
        RequireDraft().RemoveRow(table, row);
        Touch();
    }

    public void SetCell(string table, DraftRow row, string column, string value)
    {
        RequireDraft();
        row.Set(column, value);
        Touch();
    }

    public void RemoveCell(string table, DraftRow row, string column)
    {
        RequireDraft();
        row.Remove(column);
        Touch();
    }

    public void SetRowLike(string table, string key, string? source)
    {
        RequireDraft().SetRowLike(table, key, source);
        Touch();
    }

    public string? RowKey(string table, DraftRow row) => KeyColumnOf(table) is { } column ? row.Get(column) : null;

    public IReadOnlyList<ContentColumn> ColumnsOf(string table, DraftRow? row = null)
    {
        var data = _base;
        if (data is null) return [];
        var info = data.Table(table) ?? (LikeOf(table) is { } like ? data.Table(like) : null);
        if (info is null) return [];
        var inherited = InheritedValues(table, row);
        return info.Fields.Select(field => new ContentColumn(field.Name, field.DataType, field.IsKey, inherited.TryGetValue(field.Name, out var value) ? value : string.Empty)).ToList();
    }

    public string Label(string table, DraftRow row)
    {
        var key = RowKey(table, row) ?? string.Empty;
        var info = _base?.Table(table) ?? (LikeOf(table) is { } like ? _base?.Table(like) : null);
        var name = info?.Fields.FirstOrDefault(field => field.IsText && !field.IsKey && row.Has(field.Name));
        var shown = name is null ? string.Empty : row.Get(name.Name) ?? string.Empty;
        return shown.Length == 0 ? key : key + "  " + shown;
    }

    public async Task<PackFolderResult> SaveAsync()
    {
        var draft = RequireDraft();
        PackFolderResult result;
        if (IsNewDraft)
        {
            result = Folder.Create(draft);
        }
        else
        {
            result = await Task.Run(() => Folder.Save(draft)).ConfigureAwait(true);
        }

        if (result.Done)
        {
            CatalogHub.Notify(CatalogSources.ContentPacks);
            IsNewDraft = false;
            Dirty = false;
            SetStatus(Loc.F(Str.ContentPageSavedThePack, draft.Id, draft.Version));
            ScheduleCheck();
            await CheckFolderAsync().ConfigureAwait(true);
        }
        else
        {
            SetStatus(result.Refusal ?? string.Empty);
            Raise();
        }

        return result;
    }

    public async Task<PackFolderResult> RemoveAsync(string id)
    {
        var result = await Task.Run(() => Folder.Remove(id)).ConfigureAwait(true);
        return await AfterChange(result, Str.ContentPageRemovedThePack, id).ConfigureAwait(true);
    }

    public async Task<PackFolderResult> SwitchAsync(string id, bool on)
    {
        var result = await Task.Run(() => on ? Folder.Enable(id) : Folder.Disable(id)).ConfigureAwait(true);
        return await AfterChange(result, on ? Str.ContentPageSwitchedThePackOn : Str.ContentPageSwitchedThePackOff, id).ConfigureAwait(true);
    }

    public async Task<ContentReloadSummary?> ApplyAsync(CancellationToken ct)
    {
        if (Draft is not null && Dirty)
        {
            var saved = await SaveAsync().ConfigureAwait(true);
            if (!saved.Done) return null;
        }

        if (!AllAccepted())
        {
            SetStatus(Loc.T(Str.ContentPageAPackHasErrorsFixThem));
            Raise();
            return null;
        }

        SetStatus(Loc.T(Str.ContentPageAskingTheTestServerToReload));
        Raise();
        ContentReloadSummary? summary;
        try
        {
            summary = await _environment.Reload(ct).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            SetStatus(Loc.F(Str.ContentPageTheTestServerCouldNotReload, ex.Message));
            Raise();
            return null;
        }

        SetStatus(Describe(summary));
        Raise();
        return summary;
    }

    public async Task<string?> PublishAsync()
    {
        if (_environment.Publish is null)
        {
            SetStatus(Loc.T(Str.ContentPageNoPublishTargetIsSet));
            Raise();
            return null;
        }

        if (Draft is not null && Dirty)
        {
            var saved = await SaveAsync().ConfigureAwait(true);
            if (!saved.Done) return null;
        }

        SetStatus(Loc.T(Str.ContentPagePublishing));
        Raise();
        try
        {
            var text = await _environment.Publish().ConfigureAwait(true);
            SetStatus(text);
            Raise();
            return text;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or tPoseidon.Hosting.HostingException)
        {
            SetStatus(Loc.F(Str.ContentPagePublishFailed, ex.Message));
            Raise();
            return null;
        }
    }

    public bool AllAccepted() => _packs.Where(pack => pack.Enabled).All(pack => !pack.Checked || pack.Accepted);

    public Task CheckDraftAsync()
    {
        ScheduleCheck();
        return _checkTask;
    }

    private string? LikeOf(string table) => Draft?.Table(table)?.Like;

    private Dictionary<string, string> InheritedValues(string table, DraftRow? row)
    {
        var data = _base;
        if (data is null || row is null || Draft is null) return new Dictionary<string, string>();
        var key = RowKey(table, row);
        var source = key is null ? null : Draft.RowLikeOf(table, key);
        if (source is null || source.IndexOf(':') is var colon && colon <= 0) return new Dictionary<string, string>();
        var sourceTable = source[..colon];
        var sourceKey = source[(colon + 1)..];
        var column = data.Table(sourceTable)?.KeyFields is { Count: 1 } keys ? keys[0].Name : null;
        return column is not null && data.TryGetRow(sourceTable, column, sourceKey, out var values) ? values.ToDictionary(pair => pair.Key, pair => pair.Value) : new Dictionary<string, string>();
    }

    private async Task<PackFolderResult> AfterChange(PackFolderResult result, Str done, string id)
    {
        if (result.Done)
        {
            CatalogHub.Notify(CatalogSources.ContentPacks);
            SetStatus(Loc.F(done, id));
            if (Draft is not null && string.Equals(Draft.Id, id, StringComparison.Ordinal) && done == Str.ContentPageRemovedThePack) CloseDraft();
            await CheckFolderAsync().ConfigureAwait(true);
        }
        else
        {
            SetStatus(result.Refusal ?? string.Empty);
            Raise();
        }

        return result;
    }

    private static string Describe(ContentReloadSummary? summary)
    {
        if (summary is null) return Loc.T(Str.ContentPageTheTestServerDidNotAnswer);
        var detail = summary.Messages.Count > 0 ? summary.Messages[0] : string.Empty;
        return summary.State switch
        {
            "Applied" => Loc.F(Str.ContentPageAppliedToTheTestServer, summary.MapsChanged, summary.NpcsPlaced, summary.NpcsRemoved, summary.MonstersRespawned),
            "Unchanged" => Loc.T(Str.ContentPageTheTestServerAlreadyHasThese),
            "Refused" => Loc.F(Str.ContentPageTheTestServerRefusedThePacks, detail),
            _ => Loc.F(Str.ContentPageTheTestServerCouldNotReload, detail),
        };
    }

    private bool TryOptions(out ContentOptions options)
    {
        try
        {
            options = _environment.Options();
            return true;
        }
        catch (tPoseidon.Hosting.HostingException ex)
        {
            options = new ContentOptions();
            SetStatus(ex.Message);
            return false;
        }
    }

    private void Touch()
    {
        Dirty = true;
        DraftAccepted = null;
        ScheduleCheck();
        Raise();
    }

    private void ScheduleCheck()
    {
        var draft = Draft;
        var data = _base;
        var ticket = Interlocked.Increment(ref _checkTicket);
        if (draft is null || data is null)
        {
            _checkTask = Task.CompletedTask;
            return;
        }

        Checking = true;
        _checkTask = RunCheckAsync(draft, data, ticket);
    }

    private async Task RunCheckAsync(PackDraft draft, ContentBase data, int ticket)
    {
        if (CheckDelay > TimeSpan.Zero) await Task.Delay(CheckDelay).ConfigureAwait(true);
        if (ticket != Volatile.Read(ref _checkTicket)) return;
        var json = draft.ToJson();
        if (!TryOptions(out var options))
        {
            Checking = false;
            Raise();
            return;
        }

        var folder = Folder.Folder;
        var id = draft.Id;
        ContentCheckResult result;
        try
        {
            result = await Task.Run(() => ContentChecker.CheckDraft(folder, id, json, data, options)).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or InvalidOperationException)
        {
            if (ticket != Volatile.Read(ref _checkTicket)) return;
            Checking = false;
            SetStatus(Loc.F(Str.ContentPageTheCheckFailed, ex.Message));
            Raise();
            return;
        }

        if (ticket != Volatile.Read(ref _checkTicket)) return;
        _issues.Clear();
        var own = result.Packs.FirstOrDefault(pack => string.Equals(pack.PackId, id, StringComparison.Ordinal)) ?? (result.Packs.Count > 0 ? result.Packs[^1] : null);
        if (own is not null)
        {
            foreach (var issue in own.Issues) _issues.Add(new ContentIssueLine(issue.Severity == IssueSeverity.Error, issue.Describe(), issue.Table, issue.RowKey, issue.ColumnName));
            DraftAccepted = own.Accepted;
        }

        Checking = false;
        Raise();
    }

    private void Rebuild(ContentCheckResult? result)
    {
        _seen = FolderStamp();
        _packs.Clear();
        var byId = result?.Packs.ToDictionary(pack => pack.PackId, pack => pack, StringComparer.Ordinal) ?? [];
        foreach (var entry in Folder.List())
        {
            var validation = entry.Enabled && entry.Pack is not null && byId.TryGetValue(entry.Id, out var found) ? found : null;
            var unreadable = entry.Pack is null;
            var errors = validation?.ErrorCount ?? (unreadable ? entry.ReadIssues.Count(issue => issue.Severity == IssueSeverity.Error) : 0);
            _packs.Add(new ContentPackLine(
                entry.Id,
                entry.Name,
                entry.Version,
                entry.Enabled,
                entry.Readable,
                entry.Pack?.Tables.Count ?? 0,
                entry.Pack?.RowCount ?? 0,
                errors,
                validation?.WarningCount ?? 0,
                validation is not null || unreadable,
                unreadable ? false : validation?.Accepted ?? false));
        }
    }

    private ContentBase RequireBase() => _base ?? throw new InvalidOperationException(Loc.T(Str.ContentPageTheGameDataIsStillLoading));

    private PackDraft RequireDraft() => Draft ?? throw new InvalidOperationException(Loc.T(Str.ContentPageNoPackIsOpen));

    private void SetStatus(string text) => Status = text;

    private void Raise() => Changed?.Invoke();
}
