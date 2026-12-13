namespace tPoseidon.Core.Content;

public sealed record ContentOptions
{
    public Func<string, bool>? MapFileExists { get; init; }

    public Func<int, int, bool>? PointExists { get; init; }

    public string? PackFolder { get; init; }

    public string? MapFolder { get; init; }

    public IReadOnlyDictionary<string, int>? PublishedVersions { get; init; }

    public bool CheckReferences { get; init; } = true;
}

public sealed class ContentLedger
{
    internal Dictionary<(string Table, string Key), string> RowOwners { get; } = new();

    internal Dictionary<string, string> TableOwners { get; } = new(StringComparer.Ordinal);

    internal Dictionary<string, List<(PackIdRange Range, string Pack)>> Claims { get; } = new(StringComparer.Ordinal);

    internal Dictionary<string, string> PackSources { get; } = new(StringComparer.Ordinal);
}

public sealed record PackValidation(string PackId, bool Accepted, IReadOnlyList<PackIssue> Issues, int TablesAdded, int RowsAdded)
{
    public int ErrorCount => Issues.Count(issue => issue.Severity == IssueSeverity.Error);

    public int WarningCount => Issues.Count(issue => issue.Severity == IssueSeverity.Warning);
}
