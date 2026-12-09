namespace tPoseidon.Core.LibConfig;

public readonly record struct NpcLevelBand(ushort Min, ushort Max, int Message);

public sealed record NpcLevelMessageEntry(int Id, IReadOnlyList<NpcLevelBand> Bands, int RejectMessage)
{
    public const int Slots = 6;
}
