namespace tPoseidon.Core.LibConfig;

public enum BulkMode
{
    Percent,
    Add,
    Set,
}

public sealed record BulkResult(int Changed, int Skipped, IReadOnlyList<CellIssue> Issues);
