namespace tPoseidon.Core.Content;

public sealed record ContentCheckResult(IReadOnlyList<PackValidation> Packs)
{
    public bool Accepted => Packs.All(pack => pack.Accepted);

    public IEnumerable<PackIssue> Issues => Packs.SelectMany(pack => pack.Issues);
}

public static class ContentChecker
{
    public const string OrderFile = "order.json";

    public static IReadOnlyList<string> FindPackFiles(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        if (File.Exists(path)) return [path];
        if (!Directory.Exists(path)) return [];
        var files = Directory.EnumerateFiles(path, "*" + PackReader.FileSuffix, SearchOption.TopDirectoryOnly)
            .OrderBy(file => Path.GetFileName(file), StringComparer.Ordinal)
            .ToList();
        var order = ReadOrder(Path.Combine(path, OrderFile));
        if (order.Count == 0) return files;
        var rank = order.Select((id, index) => (id, index)).ToDictionary(pair => pair.id + PackReader.FileSuffix, pair => pair.index, StringComparer.Ordinal);
        return files.OrderBy(file => rank.TryGetValue(Path.GetFileName(file), out var index) ? index : int.MaxValue).ToList();
    }

    public static ContentCheckResult Check(IReadOnlyList<string> files, ContentBase baseData, ContentOptions options)
    {
        ArgumentNullException.ThrowIfNull(files);
        return CheckReads(files.Select(file => (Path.GetFileName(file), PackReader.ReadFile(file))), baseData, options);
    }

    public static ContentCheckResult CheckDraft(string folder, string draftId, string draftJson, ContentBase baseData, ContentOptions options)
    {
        ArgumentException.ThrowIfNullOrEmpty(folder);
        ArgumentException.ThrowIfNullOrEmpty(draftId);
        ArgumentNullException.ThrowIfNull(draftJson);
        var draftFile = draftId + PackReader.FileSuffix;
        var reads = new List<(string Label, PackReadResult Read)>();
        var placed = false;
        foreach (var file in Directory.Exists(folder) ? FindPackFiles(folder) : [])
        {
            if (string.Equals(Path.GetFileName(file), draftFile, StringComparison.Ordinal))
            {
                reads.Add((draftFile, PackReader.Read(draftJson, Path.Combine(folder, draftFile))));
                placed = true;
            }
            else
            {
                reads.Add((Path.GetFileName(file), PackReader.ReadFile(file)));
            }
        }

        if (!placed) reads.Add((draftFile, PackReader.Read(draftJson, Path.Combine(folder, draftFile))));
        return CheckReads(reads, baseData, options);
    }

    private static ContentCheckResult CheckReads(IEnumerable<(string Label, PackReadResult Read)> reads, ContentBase baseData, ContentOptions options)
    {
        ArgumentNullException.ThrowIfNull(reads);
        ArgumentNullException.ThrowIfNull(baseData);
        ArgumentNullException.ThrowIfNull(options);
        var validator = new PackValidator(options);
        var ledger = new ContentLedger();
        var results = new List<PackValidation>();
        var current = baseData;
        foreach (var (label, read) in reads)
        {
            if (read.Pack is null)
            {
                results.Add(new PackValidation(label, false, read.Issues, 0, 0));
                continue;
            }

            var (result, merged) = validator.Validate(read.Pack, current, ledger);
            var issues = read.Issues.Concat(result.Issues).ToList();
            results.Add(result with { Issues = issues });
            if (merged is not null) current = merged;
        }

        return new ContentCheckResult(results);
    }

    private static List<string> ReadOrder(string path)
    {
        if (!File.Exists(path)) return [];
        try
        {
            var root = PackJson.Parse(File.ReadAllText(path));
            var list = root.Find("order");
            return list is { Value.Kind: JsonKind.List } ? list.Value.Items.Where(item => item.Kind == JsonKind.Text).Select(item => item.Text).ToList() : [];
        }
        catch (JsonSyntaxException)
        {
            return [];
        }
    }
}
