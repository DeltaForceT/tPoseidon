using System.Globalization;
using tPoseidon.Core.ClientArt;
using tPoseidon.Core.ClientArt.Import;
using tPoseidon.Core.Common;
using tPoseidon.Core.Content;
using tPoseidon.Core.LibConfig;
using tPoseidon.Hosting;

namespace tPoseidon.Panel;

public enum LookSheetStatus
{
    Ready,
    NoPictures,
    TooManyPictures,
    TooLarge,
    NoImport,
}

public sealed record MonsterFieldRow(string Table, string Name, CellColumn Column);

public sealed record MonsterFieldSection(string Key, IReadOnlyList<MonsterFieldRow> Rows);

public sealed class MonstersModel
{
    public const int ShownLimit = 400;

    private readonly IGameDataBackend _backend;
    private readonly PackFlow _flow;
    private readonly CatalogFollower _follower = new();
    private MonsterEditorSession? _session;
    private bool _loaded;
    private string _loadedClient = string.Empty;
    private string _query = string.Empty;
    private int? _type;
    private int? _minLevel;
    private int? _maxLevel;
    private bool _bossOnly;
    private bool _changedOnly;
    private int? _selected;
    private Task<MonsterUsageIndex>? _usage;
    private MonsterUsageIndex _usageIndex = MonsterUsageIndex.Empty;
    private DropsModel? _dropRules;
    private Task? _dropLoad;

    public MonstersModel(IGameDataBackend backend, PackFlow flow)
    {
        _backend = backend ?? throw new ArgumentNullException(nameof(backend));
        _flow = flow ?? throw new ArgumentNullException(nameof(flow));
        _flow.Changed += Raise;
        _flow.Restored += OnRestored;
        _flow.Written += () => _follower.Accept(_backend.CatalogStamp);
    }

    public event Action? Changed;

    public event Action<int>? OpenItemRequested;

    public event Action? DropsFocusRequested;

    public PackFlow Flow => _flow;

    public DropsModel? DropRules => _dropRules ??= _backend.Drops is { } drops ? new DropsModel(drops) : null;

    public bool IsLoaded => _loaded;

    private LoadTracker? _load;

    public LoadTracker Load => _load ??= new LoadTracker(() => Loc.T(Str.MonsterEdLoading), () => LoadAsync(_backend.ClientFolder, false));

    public MonsterEditorSession? Session => _session;

    public string NoteText { get; private set; } = string.Empty;

    public string IssueText { get; private set; } = string.Empty;

    public string BulkText { get; private set; } = string.Empty;

    public IReadOnlyList<MonsterListItem> Matches { get; private set; } = [];

    public IReadOnlyList<MonsterListItem> Shown { get; private set; } = [];

    public bool Truncated => Matches.Count > ShownLimit;

    public int Total => _session?.Count ?? 0;

    public int FileCount => _session?.FileCount ?? 0;

    public IReadOnlyList<string> DiffLines { get; private set; } = [];

    public IReadOnlyList<MonsterDropLine> Drops { get; private set; } = [];

    public IReadOnlyList<MonsterSpawnLine> Spawns { get; private set; } = [];

    public bool UsageReady { get; private set; }

    public tPoseidon.Core.ClientArt.ClientArtLibrary? Art => _backend.Art;

    public int? Selected => _selected;

    public MonsterListItem? SelectedItem => _selected is { } id ? _session?.Find(id) : null;

    public IReadOnlyList<int> Types => _session?.Types ?? [];

    public IReadOnlyList<string> BulkFields => _session is null ? [] : [.. _session.Columns(MonsterNames.Table).Where(column => column.Writable && !column.IsKey).Select(column => column.Name)];

    public bool CanSave => !_flow.Busy && _session is not null;

    public bool CanUndo => !_flow.Busy && _session is { CanUndo: true };

    public bool CanRedo => !_flow.Busy && _session is { CanRedo: true };

    public bool CanRevertAll => !_flow.Busy && _session is { ChangeCount: > 0 };

    public bool CanClone => !_flow.Busy && _selected is { } id && _session?.IsExternal(id) == false;

    public bool CanDeleteClone => !_flow.Busy && _selected is { } id && _session?.IsClone(id) == true;

    public bool CanRevertMonster => !_flow.Busy && _selected is { } id && _session?.HasChanges(id) == true;

    public bool SelectedIsExternal => _selected is { } id && _session?.IsExternal(id) == true;

    public bool SelectedHasLook => _selected is { } id && _session?.HasLook(id) == true;

    public string Query
    {
        get => _query;
        set
        {
            _query = value ?? string.Empty;
            Refilter();
        }
    }

    public int? TypeFilter
    {
        get => _type;
        set
        {
            _type = value;
            Refilter();
        }
    }

    public int? MinLevel
    {
        get => _minLevel;
        set
        {
            _minLevel = value;
            Refilter();
        }
    }

    public int? MaxLevel
    {
        get => _maxLevel;
        set
        {
            _maxLevel = value;
            Refilter();
        }
    }

    public bool BossOnly
    {
        get => _bossOnly;
        set
        {
            _bossOnly = value;
            Refilter();
        }
    }

    public bool ChangedOnly
    {
        get => _changedOnly;
        set
        {
            _changedOnly = value;
            Refilter();
        }
    }

    public IReadOnlyList<MonsterFieldSection> Sections
    {
        get
        {
            if (_session is null || _selected is null)
            {
                return [];
            }

            var rows = new List<MonsterFieldRow>();
            foreach (var column in _session.Columns(MonsterNames.Table).Where(column => !column.IsKey && column.Name != MonsterNames.NameField && !MonsterNames.TextFields.Contains(column.Name, StringComparer.Ordinal)))
            {
                rows.Add(new MonsterFieldRow(MonsterNames.Table, column.Name, column));
            }

            if (SelectedHasLook)
            {
                foreach (var column in _session.Columns(MonsterNames.LookTable).Where(column => MonsterNames.LookFields.Contains(column.Name, StringComparer.Ordinal)))
                {
                    rows.Add(new MonsterFieldRow(MonsterNames.LookTable, column.Name, column));
                }
            }

            var sections = new List<MonsterFieldSection>();
            foreach (var key in MonsterNames.Groups.Select(group => group.Key).Append("other"))
            {
                var inGroup = rows.Where(row => row.Table == MonsterNames.Table && MonsterNames.GroupOf(row.Name) == key).ToList();
                if (inGroup.Count > 0)
                {
                    sections.Add(new MonsterFieldSection(key, inGroup));
                }
            }

            var look = rows.Where(row => row.Table == MonsterNames.LookTable).ToList();
            if (look.Count > 0)
            {
                sections.Add(new MonsterFieldSection("look", look));
            }

            return sections;
        }
    }

    public IReadOnlyList<string> TextFields => _session is null ? [] : [.. MonsterNames.TextFields.Where(field => _session.Column(MonsterNames.Table, field) is { Writable: true })];

    public static string TypeLabel(int type) => Loc.F(Str.MonsterEdTypeNumber, type);

    public static string SectionTitle(string key) => key switch
    {
        "identity" => Loc.T(Str.MonsterEdGroupIdentity),
        "stats" => Loc.T(Str.MonsterEdGroupStats),
        "rewards" => Loc.T(Str.MonsterEdGroupRewards),
        "speed" => Loc.T(Str.MonsterEdGroupSpeed),
        "ai" => Loc.T(Str.MonsterEdGroupAi),
        "resist" => Loc.T(Str.MonsterEdGroupResist),
        "look" => Loc.T(Str.MonsterEdGroupLook),
        _ => Loc.T(Str.MonsterEdGroupOther),
    };

    public static string ModeLabel(MonsterBulkMode mode) => mode switch
    {
        MonsterBulkMode.Percent => Loc.T(Str.MonsterEdBulkPercent),
        MonsterBulkMode.Add => Loc.T(Str.MonsterEdBulkAdd),
        _ => Loc.T(Str.MonsterEdBulkSet),
    };

    public static string Describe(CellIssue issue) => issue.Code == CellIssueCode.ReadOnlyRow ? Loc.T(Str.MonsterEdFromPack) : ItemsModel.Describe(issue);

    public async Task ShownAsync()
    {
        var folder = _backend.ClientFolder;
        if (!_loaded || !string.Equals(folder, _loadedClient, StringComparison.OrdinalIgnoreCase))
        {
            await LoadAsync(folder, false).ConfigureAwait(true);
        }
        else if (_session is not null && !_follower.IsCurrent(_backend.CatalogStamp))
        {
            var kept = _selected;
            await LoadAsync(folder, true).ConfigureAwait(true);
            if (kept is { } id && _session?.Find(id) is not null)
            {
                Select(id);
            }
        }
        else
        {
            _flow.RefreshState();
            Raise();
        }
    }

    public void ShowDrops(int id)
    {
        Select(id);
        if (_selected == id) DropsFocusRequested?.Invoke();
    }

    public void Select(int id)
    {
        _selected = _session?.Find(id) is null ? null : id;
        IssueText = string.Empty;
        BulkText = string.Empty;
        LookSheetText = string.Empty;
        RefreshDiff();
        RefreshUsage();
        if (DeferredSync.Active)
        {
            var chosen = id;
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                if (_selected == chosen)
                {
                    SyncDropRules();
                }
            }, Avalonia.Threading.DispatcherPriority.Background);
        }
        else
        {
            SyncDropRules();
        }

        Raise();
        if (_selected is not null)
        {
            _ = LoadUsageAsync(id);
        }
    }

    public string Value(string table, string field) => _selected is { } id && _session is not null ? _session.Value(table, id, field) : string.Empty;

    public string Original(string table, string field) => _selected is { } id && _session is not null ? _session.Original(table, id, field) : string.Empty;

    public bool IsChanged(string table, string field) => _selected is { } id && _session?.IsChanged(table, id, field) == true;

    public string? FileValue(string table, string field) => _selected is { } id ? _session?.FileValue(table, id, field) : null;

    public bool IsFromFile(string table, string field) => _selected is { } id && _session?.IsFromFile(table, id, field) == true;

    public static GmArt? SpriteOf(MonsterListItem item) => item.SpriteFile.Length > 0 ? GmArt.Sprite(item.SpriteFile) : null;

    public bool Edit(string table, string field, string text)
    {
        if (_selected is not { } id || _session is null)
        {
            return false;
        }

        var result = _session.Set(table, id, field, text);
        IssueText = string.Join('\n', result.Issues.Select(Describe));
        if (result.Stored)
        {
            AfterEdit();
        }
        else
        {
            Raise();
        }

        return result.Stored;
    }

    public string LookSheetText { get; private set; } = string.Empty;

    public LookSheetStatus LookSheetStatus
    {
        get
        {
            if (_backend.Pictures is null || _selected is not { } id || _session is null || _session.IsExternal(id) || !_session.HasLook(id))
            {
                return LookSheetStatus.NoImport;
            }

            if (SheetFactsOfSelected() is not { } facts || facts.Used == 0)
            {
                return LookSheetStatus.NoPictures;
            }

            if (facts.Used > FashionSheet.MaxPictures)
            {
                return LookSheetStatus.TooManyPictures;
            }

            return facts.CanExport ? LookSheetStatus.Ready : LookSheetStatus.TooLarge;
        }
    }

    public ClientPicture? ExportLookSheet() => LookSheetStatus == LookSheetStatus.Ready && OpenSprite() is { } file ? FashionSheet.Export(file) : null;

    public int LookPictureCount => SheetFactsOfSelected()?.Used ?? 0;

    public void SayLookSheet(string text)
    {
        LookSheetText = text;
        Raise();
    }

    public bool ImportLookSheet(Stream png, string label)
    {
        ArgumentNullException.ThrowIfNull(png);
        try
        {
            return ImportLookSheet(FashionPictures.Read(png), label);
        }
        catch (Exception ex) when (ex is InvalidDataException or ArgumentException or NotSupportedException or IOException)
        {
            LookSheetText = Loc.T(Str.PictureImportNotPicture);
            Raise();
            return false;
        }
    }

    public bool ImportLookSheet(ClientPicture sheet, string label)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        LookSheetText = string.Empty;
        if (_selected is not { } id || _session is null || _backend.Pictures is not { } pictures || LookSheetStatus != LookSheetStatus.Ready || OpenSprite() is not { } file)
        {
            LookSheetText = Loc.T(Str.MonsterEdSheetBlocked);
            Raise();
            return false;
        }

        var art = FashionSheet.Import(file, sheet);
        if (art is null)
        {
            LookSheetText = Loc.T(Str.MonsterEdSheetWrong);
            Raise();
            return false;
        }

        var bits = file.Bits == 24 ? 24 : 16;
        var bytes = NriWriter.Write(art.Pictures, art.Animations, bits);
        var first = art.Pictures[0];
        var picture = pictures.AddFile(PictureKind.MonsterLook, label.Trim().Length == 0 ? _session.Find(id)?.Name ?? "look" : label, bytes, first.Width, first.Height, bits);
        var result = _session.SetLookFile(id, picture.File);
        IssueText = string.Join('\n', result.Issues.Select(Describe));
        if (result.Stored)
        {
            LookSheetText = Loc.F(Str.MonsterEdSheetUsed, picture.File);
            AfterEdit();
        }
        else
        {
            Raise();
        }

        return result.Stored;
    }

    private readonly Dictionary<string, (long Length, DateTime Written, SheetFacts Facts)> _sheetFacts = new(StringComparer.OrdinalIgnoreCase);

    private SheetFacts? SheetFactsOfSelected()
    {
        if (_selected is not { } id || _session?.Find(id)?.SpriteFile is not { Length: > 0 } sprite || _backend.ClientFolder.Length == 0)
        {
            return null;
        }

        try
        {
            if (PatchedClient.Locate(ClientFiles.Combine(_backend.ClientFolder, sprite)) is not { } path)
            {
                return null;
            }

            var info = new FileInfo(path);
            if (_sheetFacts.TryGetValue(path, out var known) && known.Length == info.Length && known.Written == info.LastWriteTimeUtc)
            {
                return known.Facts;
            }

            var file = NriFile.Parse(File.ReadAllBytes(path));
            var facts = new SheetFacts(file.Animations.SelectMany(animation => animation.Frames).SelectMany(frame => frame.Layers).Select(layer => layer.Image).Distinct().Count(), FashionSheet.CanExport(file));
            _sheetFacts[path] = (info.Length, info.LastWriteTimeUtc, facts);
            return facts;
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private sealed record SheetFacts(int Used, bool CanExport);

    private NriFile? OpenSprite()
    {
        if (_selected is not { } id || _session?.Find(id)?.SpriteFile is not { Length: > 0 } sprite || _backend.ClientFolder.Length == 0)
        {
            return null;
        }

        try
        {
            return PatchedClient.Locate(ClientFiles.Combine(_backend.ClientFolder, sprite)) is { } path ? NriFile.Parse(File.ReadAllBytes(path)) : null;
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public bool UseLookOf(int sourceId)
    {
        if (_selected is not { } id || _session is null)
        {
            return false;
        }

        var result = _session.CopyLook(id, sourceId);
        IssueText = string.Join('\n', result.Issues.Select(Describe));
        if (result.Stored)
        {
            AfterEdit();
        }
        else
        {
            Raise();
        }

        return result.Stored;
    }

    public string LookSourceName(int sourceId) => _session?.Find(sourceId) is { } found && _session.HasLook(sourceId) ? $"{found.Name} ({found.Id})" : string.Empty;

    public bool CloneSelected()
    {
        if (_selected is not { } id || _session is null)
        {
            return false;
        }

        var result = _session.Clone(id);
        if (!result.Done)
        {
            IssueText = result.Problem is { } problem ? Describe(new CellIssue(problem, true, string.Empty)) : string.Empty;
            Raise();
            return false;
        }

        IssueText = string.Empty;
        AfterEdit();
        Select(result.Id);
        return true;
    }

    public bool DeleteSelectedClone()
    {
        if (_selected is not { } id || _session is null || !_session.DeleteClone(id))
        {
            return false;
        }

        _selected = null;
        AfterEdit();
        RefreshUsage();
        return true;
    }

    public MonsterBulkResult? Bulk(string field, MonsterBulkMode mode, string amount)
    {
        if (_session is null || field.Length == 0)
        {
            return null;
        }

        var result = _session.Bulk(Matches.Where(item => !item.IsExternal).Select(item => item.Id), field, mode, amount ?? string.Empty);
        IssueText = string.Join('\n', result.Issues.Select(Describe).Distinct());
        BulkText = Loc.F(Str.MonsterEdBulkDone, result.Changed, result.Skipped);
        AfterEdit();
        return result;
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

    public void RevertCell(string table, string field)
    {
        if (_selected is { } id && _session?.RevertCell(table, id, field) == true)
        {
            AfterEdit();
        }
    }

    public void RevertMonster()
    {
        if (_selected is { } id && _session is not null && _session.RevertMonster(id) > 0)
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

    private void OnRestored(OverridePack pack)
    {
        if (_session is null)
        {
            return;
        }

        _session.ReplacePack(pack);
        if (_selected is { } id && _session.Find(id) is null)
        {
            _selected = null;
        }

        AfterEdit();
    }

    private void AfterEdit()
    {
        _flow.ClearMessages();
        Search();
        RefreshDiff();
        RefreshUsage();
        _flow.RefreshState();
        SyncDropRules();
        Raise();
    }

    private void SyncDropRules()
    {
        if (_selected is not { } id || _session is null || DropRules is not { } rules)
        {
            return;
        }

        rules.ShowMonster(id, NumberOf(id, MonsterNames.DropIndexField), NumberOf(id, MonsterNames.DropCountField), SelectedItem?.Name ?? string.Empty);
        if (_dropLoad is { IsCompleted: false })
        {
            return;
        }

        _dropLoad = rules.LoadAsync();
    }

    private int NumberOf(int id, string field) =>
        int.TryParse((_session?.Value(MonsterNames.Table, id, field) ?? string.Empty).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : 0;

    private void Refilter()
    {
        Search();
        Raise();
    }

    private void Search()
    {
        Matches = _session is null ? [] : _session.Search(new MonsterFilter { Query = _query, Type = _type, MinLevel = _minLevel, MaxLevel = _maxLevel, BossOnly = _bossOnly, ChangedOnly = _changedOnly });
        Shown = Truncated ? Matches.Take(ShownLimit).ToList() : Matches;
    }

    private void RefreshDiff()
    {
        DiffLines = _session is null ? [] : [.. _session.Diff().Select(entry => Loc.F(Str.ItemEdDiffLine, entry.Table, entry.Id, entry.Field, entry.Original, entry.Changed))];
    }

    private void RefreshUsage()
    {
        if (_selected is not { } id || _session is null)
        {
            Drops = [];
            Spawns = [];
            return;
        }

        Drops = _usageIndex.DropsOf(DropIndexOf(id));
        Spawns = _usageIndex.SpawnsOf(id);
    }

    private int DropIndexOf(int id) => NumberOf(id, MonsterNames.DropIndexField);

    private async Task LoadAsync(string folder, bool keepDraft)
    {
        NoteText = string.Empty;
        _flow.Fail(string.Empty);
        _flow.StartBusy(Loc.T(Str.MonsterEdLoading));
        Load.Begin();
        MonsterEditorSession? session = null;
        var failed = false;
        try
        {
            var pack = keepDraft && _session is not null ? _session.Pack : _backend.LoadPack();
            if (!keepDraft)
            {
                _flow.LoadMeta(pack);
            }

            session = await _backend.LoadMonstersAsync(pack).ConfigureAwait(true);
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

        _session = session;
        _loaded = !failed;
        _loadedClient = folder;
        Load.Finish(session is not null, NoteText);
        _follower.Accept(_backend.CatalogStamp);
        _selected = null;
        _usage = null;
        _usageIndex = MonsterUsageIndex.Empty;
        UsageReady = false;
        Drops = [];
        Spawns = [];
        Search();
        RefreshDiff();
        _flow.RefreshState();
        Raise();
    }

    private async Task LoadUsageAsync(int id)
    {
        try
        {
            _usage ??= _backend.MonsterUsageAsync();
            _usageIndex = await _usage.ConfigureAwait(true);
            if (_selected == id)
            {
                UsageReady = true;
                RefreshUsage();
                Raise();
            }
        }
        catch (Exception ex) when (PackFlow.IsLoadFailure(ex))
        {
            _usage = null;
            if (_selected == id)
            {
                UsageReady = true;
                Raise();
            }
        }
    }

    private void Raise() => Changed?.Invoke();
}
