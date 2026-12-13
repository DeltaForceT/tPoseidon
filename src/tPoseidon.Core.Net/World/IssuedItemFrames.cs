using tPoseidon.Core.Data;

namespace tPoseidon.Core.Net.World;

public static class IssuedItemFrames
{
    public static byte[] Issued(Item created, byte itemClass, IReadOnlyList<ItemProperty> options)
    {
        ArgumentNullException.ThrowIfNull(created);
        ArgumentNullException.ThrowIfNull(options);
        return QuestResultFrames.ItemOperation(new BagOperation(
            QuestResultFrames.Created,
            itemClass,
            (uint)created.ItemIndex,
            BagItemIds.OnWire(created.ItemUid),
            created.Stack,
            created.ItemSlot,
            (byte)created.RefineType,
            created.RefineLevel,
            created.RefineState,
            options));
    }
}
