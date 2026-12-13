using System.Globalization;

namespace tPoseidon.Core.Content;

public sealed record PackEntry(string Id, string FilePath, bool Enabled, ContentPack? Pack, IReadOnlyList<PackIssue> ReadIssues)
{
    public string Name => Pack?.Name ?? Id;

    public int Version => Pack?.Version ?? 0;

    public bool Readable => Pack is not null;
}

public sealed record PackFolderResult(bool Done, string? Refusal, GuardResult? Guard, string? FilePath)
{
    public static PackFolderResult Ok(string? file = null) => new(true, null, null, file);

    public static PackFolderResult Refuse(string message, GuardResult? guard = null) => new(false, message, guard, null);
}

public sealed class ContentPackFolder
{
    public const string DisabledSuffix = ".off";

    private readonly PackRemovalGuard _guard;
    private readonly Func<ContentBase?>? _data;

    public ContentPackFolder(string folder, PackRemovalGuard guard, Func<ContentBase?>? data = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(folder);
        ArgumentNullException.ThrowIfNull(guard);
        Folder = folder;
        _guard = guard;
        _data = data;
    }

    public string Folder { get; }

    public string EnabledPath(string id) => Path.Combine(Folder, id + PackReader.FileSuffix);

    public string DisabledPath(string id) => EnabledPath(id) + DisabledSuffix;

    public IReadOnlyList<PackEntry> List()
    {
        if (!Directory.Exists(Folder)) return [];
        var entries = new List<PackEntry>();
        foreach (var file in ContentChecker.FindPackFiles(Folder)) entries.Add(Read(file, true));
        foreach (var file in Directory.EnumerateFiles(Folder, "*" + PackReader.FileSuffix + DisabledSuffix, SearchOption.TopDirectoryOnly).OrderBy(file => file, StringComparer.Ordinal)) entries.Add(Read(file, false));
        return entries;
    }

    public PackEntry? Find(string id) => List().FirstOrDefault(entry => string.Equals(entry.Id, id, StringComparison.Ordinal));

    public bool IsFree(string id) => !File.Exists(EnabledPath(id)) && !File.Exists(DisabledPath(id));

    public IReadOnlyList<ContentPack> EnabledPacks(string? except = null) =>
        List().Where(entry => entry.Enabled && entry.Pack is not null && !string.Equals(entry.Id, except, StringComparison.Ordinal)).Select(entry => entry.Pack!).ToList();

    public PackDraft? OpenDraft(string id) => Find(id)?.Pack is { } pack ? PackDraft.From(pack) : null;

    public PackFolderResult Create(PackDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);
        if (!PackDraft.IsValidId(draft.Id)) return PackFolderResult.Refuse(ContentMessages.Text(ContentMessages.FolderIdBad, [draft.Id]));
        if (!IsFree(draft.Id)) return PackFolderResult.Refuse(ContentMessages.Text(ContentMessages.FolderExists, [draft.Id]));
        return Write(draft);
    }

    public PackFolderResult Save(PackDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);
        if (!PackDraft.IsValidId(draft.Id)) return PackFolderResult.Refuse(ContentMessages.Text(ContentMessages.FolderIdBad, [draft.Id]));
        var current = Find(draft.Id);
        if (current is { Enabled: true, Pack: { } before })
        {
            var data = _data?.Invoke();
            var lost = PackRemovalGuard.Lost(before, draft.ToPack(), data);
            if (lost.Count > 0)
            {
                var result = _guard.Check(lost);
                if (!result.Allowed) return PackFolderResult.Refuse(ContentMessages.Text(ContentMessages.GuardRefusedSave, [draft.Id, FormatIds(lost), PackRemovalGuard.Describe(result)]), result);
            }
        }

        return Write(draft);
    }

    public PackFolderResult Remove(string id)
    {
        var entry = Find(id);
        if (entry is null) return PackFolderResult.Refuse(ContentMessages.Text(ContentMessages.FolderNotFound, [id]));
        var guard = GuardFor(entry);
        if (!guard.Allowed) return PackFolderResult.Refuse(ContentMessages.Text(ContentMessages.GuardRefusedRemove, [id, PackRemovalGuard.Describe(guard)]), guard);
        try
        {
            File.Delete(entry.FilePath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return PackFolderResult.Refuse(ContentMessages.Text(ContentMessages.FolderIoFailed, [entry.FilePath, ex.Message]));
        }

        return PackFolderResult.Ok(entry.FilePath);
    }

    public PackFolderResult Disable(string id)
    {
        var entry = Find(id);
        if (entry is null) return PackFolderResult.Refuse(ContentMessages.Text(ContentMessages.FolderNotFound, [id]));
        if (!entry.Enabled) return PackFolderResult.Ok(entry.FilePath);
        var guard = GuardFor(entry);
        if (!guard.Allowed) return PackFolderResult.Refuse(ContentMessages.Text(ContentMessages.GuardRefusedDisable, [id, PackRemovalGuard.Describe(guard)]), guard);
        return Move(entry.FilePath, DisabledPath(id));
    }

    public PackFolderResult Enable(string id)
    {
        var entry = Find(id);
        if (entry is null) return PackFolderResult.Refuse(ContentMessages.Text(ContentMessages.FolderNotFound, [id]));
        if (entry.Enabled) return PackFolderResult.Ok(entry.FilePath);
        if (File.Exists(EnabledPath(id))) return PackFolderResult.Refuse(ContentMessages.Text(ContentMessages.FolderExists, [id]));
        return Move(entry.FilePath, EnabledPath(id));
    }

    public ContentCheckResult Check(PackDraft draft, ContentBase data, ContentOptions options)
    {
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(options);
        return ContentChecker.CheckDraft(Folder, draft.Id, draft.ToJson(), data, options);
    }

    private GuardResult GuardFor(PackEntry entry)
    {
        if (entry.Pack is null) return GuardResult.Free;
        return _guard.Check(PackRemovalGuard.ItemIdsOf(entry.Pack, _data?.Invoke()).ToList());
    }

    private PackFolderResult Write(PackDraft draft)
    {
        var target = Find(draft.Id) is { Enabled: false } disabled ? disabled.FilePath : EnabledPath(draft.Id);
        try
        {
            Directory.CreateDirectory(Folder);
            PackWriter.WriteFile(draft.ToPack(target), target);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return PackFolderResult.Refuse(ContentMessages.Text(ContentMessages.FolderIoFailed, [target, ex.Message]));
        }

        return PackFolderResult.Ok(target);
    }

    private static PackFolderResult Move(string from, string to)
    {
        try
        {
            File.Move(from, to);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return PackFolderResult.Refuse(ContentMessages.Text(ContentMessages.FolderIoFailed, [from, ex.Message]));
        }

        return PackFolderResult.Ok(to);
    }

    private static PackEntry Read(string file, bool enabled)
    {
        var name = Path.GetFileName(file);
        var suffix = PackReader.FileSuffix + (enabled ? string.Empty : DisabledSuffix);
        var id = name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase) ? name[..^suffix.Length] : name;
        var read = PackReader.ReadFile(file);
        return new PackEntry(read.Pack?.Id ?? id, file, enabled, read.Pack, read.Issues);
    }

    private static string FormatIds(IReadOnlyCollection<long> ids)
    {
        var shown = ids.Take(8).Select(id => id.ToString(CultureInfo.InvariantCulture));
        return string.Join(", ", shown) + (ids.Count > 8 ? ", ..." : string.Empty);
    }
}
