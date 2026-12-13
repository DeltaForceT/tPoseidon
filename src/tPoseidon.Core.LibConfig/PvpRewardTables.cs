namespace tPoseidon.Core.LibConfig;

public sealed record PvpRewardEntry(int ItemId, float Rate);

public sealed record PvpRewardTables(IReadOnlyList<PvpRewardEntry> Rows)
{
    public const string Table = "PvPRewardItem";
    public const int RandomSpan = 0x8000;

    public static PvpRewardTables Empty { get; } = new(Array.Empty<PvpRewardEntry>());

    public int Pick(int random) => Rows.Count == 0 ? 0 : Rows[(int)((uint)random % (uint)Rows.Count)].ItemId;
}
