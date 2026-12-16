namespace tPoseidon.Core.LibConfig;

public static class JobGrowthWeights
{
    public const int Total = 10;

    public const int OthersRow = 4;

    public static IReadOnlyList<string> GroupFields { get; } = ["Group0", "Group1", "Group2", "Group3"];

    public static IReadOnlyList<short[]> Defaults { get; } =
    [
        [4, 2, 1, 3],
        [1, 4, 3, 2],
        [2, 3, 4, 1],
        [3, 1, 2, 4],
    ];

    public static IReadOnlyList<short> Others { get; } = [3, 2, 3, 2];
}
