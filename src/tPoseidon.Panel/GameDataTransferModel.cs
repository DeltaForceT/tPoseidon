using System.Globalization;
using tPoseidon.Core.Content;
using tPoseidon.Core.LibConfig;

namespace tPoseidon.Panel;

public sealed class GameDataTransferModel
{
    public const int PreviewLimit = 300;

    private readonly IGameDataBackend _backend;
    private readonly PackFlow _flow;
    private readonly HashSet<string> _chosen = new(PackSections.All, StringComparer.Ordinal);
    private PackImportContext? _context;
    private OverridePack? _current;

    public GameDataTransferModel(IGameDataBackend backend, PackFlow flow)
    {
        _backend = backend ?? throw new ArgumentNullException(nameof(backend));
        _flow = flow ?? throw new ArgumentNullException(nameof(flow));
        _flow.Changed += () => Changed?.Invoke();
    }

    public event Action? Changed;

    public PackFlow Flow => _flow;

    public ImportSource? Source { get; private set; }

    public ImportPlan? Plan { get; private set; }

    public string SourcePath { get; private set; } = string.Empty;

    public string Message { get; private set; } = string.Empty;

    public string ErrorText { get; private set; } = string.Empty;

    public IReadOnlyList<string> PreviewLines { get; private set; } = [];

    public string SummaryLine { get; private set; } = string.Empty;

    public string SourceLine { get; private set; } = string.Empty;

    public bool Busy => _flow.Busy;

    public bool Reading { get; private set; }

    public bool CanImport => !Busy && Plan is { HasWork: true };

    public IReadOnlyCollection<string> Chosen => _chosen;

    public static Str TitleOf(string section) => section switch
    {
        PackSections.Skills => Str.ShareSectionSkills,
        PackSections.Items => Str.ShareSectionItems,
        PackSections.Monsters => Str.ShareSectionMonsters,
        PackSections.Recipes => Str.ShareSectionRecipes,
        PackSections.Music => Str.ShareSectionMusic,
        _ => Str.ShareSectionOther,
    };

    public bool IsChosen(string section) => _chosen.Contains(section);

    public void Choose(string section, bool on)
    {
        var changed = on ? _chosen.Add(section) : _chosen.Remove(section);
        if (changed && Source is not null)
        {
            Replan();
        }

        if (changed)
        {
            Changed?.Invoke();
        }
    }

    public OverridePack CurrentPack() => _flow.Compose() ?? _backend.LoadPack();

    public int Export(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ErrorText = string.Empty;
        Message = string.Empty;
        var pack = CurrentPack();
        var filtered = PackSections.Filter(pack, _chosen);
        if (filtered.Count == 0)
        {
            ErrorText = Loc.T(Str.ShareNothingToExport);
            Changed?.Invoke();
            return 0;
        }

        try
        {
            GamePackExchange.Export(path, pack, _chosen, DateTime.UtcNow);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ErrorText = ex.Message;
            Changed?.Invoke();
            return 0;
        }

        Message = Loc.F(Str.ShareExported, filtered.Count, path);
        Changed?.Invoke();
        return filtered.Count;
    }

    public async Task LoadAsync(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        Reading = true;
        Changed?.Invoke();
        try
        {
            await ReadAsync(path).ConfigureAwait(true);
        }
        finally
        {
            Reading = false;
            Changed?.Invoke();
        }
    }

    private async Task ReadAsync(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ErrorText = string.Empty;
        Message = string.Empty;
        Source = null;
        Plan = null;
        PreviewLines = [];
        SummaryLine = string.Empty;
        SourceLine = string.Empty;
        if (GamePackExchange.Read(path) is not { } source)
        {
            ErrorText = Loc.T(Str.ShareNotExport);
            Changed?.Invoke();
            return;
        }

        _context = await _backend.ImportContextAsync().ConfigureAwait(true);
        if (_context is null)
        {
            ErrorText = Loc.T(Str.ShareNoClient);
            Changed?.Invoke();
            return;
        }

        Source = source;
        SourcePath = path;
        _current = CurrentPack();
        foreach (var section in PackSections.All)
        {
            if (source.Sections.Contains(section))
            {
                _chosen.Add(section);
            }
        }

        Replan();
        Changed?.Invoke();
    }

    public async Task ApplyAsync()
    {
        if (!CanImport || Plan is not { } plan)
        {
            return;
        }

        ErrorText = string.Empty;
        var backup = string.Empty;
        try
        {
            backup = _backend.BackupPackFile() ?? string.Empty;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ErrorText = ex.Message;
            Changed?.Invoke();
            return;
        }

        var count = plan.NewCount + plan.ChangedCount;
        await _flow.ImportAsync(plan.Merged, Loc.F(Str.ShareDone, count, backup.Length > 0 ? backup : "-")).ConfigureAwait(true);
        if (_flow.ErrorText.Length == 0)
        {
            Source = null;
            Plan = null;
            PreviewLines = [];
            SummaryLine = string.Empty;
            SourceLine = string.Empty;
        }

        Changed?.Invoke();
    }

    private void Replan()
    {
        if (Source is not { } source || _context is not { } context || _current is not { } current)
        {
            return;
        }

        var sections = _chosen.Where(section => source.Sections.Contains(section)).ToList();
        var plan = GamePackExchange.Plan(current, source.Pack, sections, context.Base, context.Claims);
        Plan = plan;
        SourceLine = Loc.F(Str.ShareSourceLine, source.Name, source.CreatedUtc?.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) ?? "-", string.Join(", ", source.Sections.Select(section => Loc.T(TitleOf(section)))));
        SummaryLine = plan.HasWork ? Loc.F(Str.ShareSummary, plan.NewCount, plan.ChangedCount, plan.SameCount, plan.Skipped.Count) : Loc.T(Str.ShareNothingNew);
        var lines = new List<string>();
        foreach (var remap in plan.Remaps)
        {
            lines.Add(Loc.F(Str.ShareLineRemap, remap.Table, remap.From, remap.To));
        }

        foreach (var change in plan.Changes.Where(change => change.Kind != ImportKind.Same))
        {
            lines.Add(change.IsRow
                ? Loc.F(Str.ShareLineRow, change.Table, change.Row, change.Incoming)
                : change.Kind == ImportKind.New
                    ? Loc.F(Str.ShareLineNew, change.Table, change.Row, change.Field, change.Incoming)
                    : Loc.F(Str.ShareLineChanged, change.Table, change.Row, change.Field, change.Current ?? string.Empty, change.Incoming));
        }

        foreach (var skip in plan.Skipped)
        {
            lines.Add(Loc.F(Str.ShareLineSkipped, skip.Table, skip.Row, skip.Field));
        }

        PreviewLines = lines.Count > PreviewLimit ? [.. lines.Take(PreviewLimit), Loc.F(Str.ShareMore, lines.Count - PreviewLimit)] : lines;
    }
}
