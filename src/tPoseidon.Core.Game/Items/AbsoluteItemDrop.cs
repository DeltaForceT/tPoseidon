using tPoseidon.Core.Data;

namespace tPoseidon.Core.Game.Items;

public static class AbsoluteItemDrop
{
    public const int Chance = 5;
    public const int CandidateSlots = 3;

    public static ulong? Select(Func<byte, (ulong ItemUid, int Options)?> wornAt, Func<int> rand)
    {
        ArgumentNullException.ThrowIfNull(wornAt);
        ArgumentNullException.ThrowIfNull(rand);
        Span<byte> order = stackalloc byte[CandidateSlots];
        for (byte slot = 0; slot < CandidateSlots; slot++) order[slot] = slot;
        for (var i = 0; i < CandidateSlots; i++)
        {
            var swap = rand() % CandidateSlots;
            (order[i], order[swap]) = (order[swap], order[i]);
        }
        foreach (var slot in order)
        {
            if (wornAt(slot) is not { } worn || (worn.Options & UniqueItemKinds.AbsoluteOption) == 0) continue;
            if (rand() % Chance == 0) return worn.ItemUid;
        }
        return null;
    }

    public static ulong? Select(IReadOnlyList<WornItem> worn, Func<int> rand)
    {
        ArgumentNullException.ThrowIfNull(worn);
        return Select(slot => worn.FirstOrDefault(held => held.Slot == slot) is { } found ? (found.Item.ItemUid, found.Definition.Options) : null, rand);
    }
}
