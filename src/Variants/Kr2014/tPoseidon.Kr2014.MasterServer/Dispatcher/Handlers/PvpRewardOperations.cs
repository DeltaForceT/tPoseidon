using tPoseidon.Core.Data;
using tPoseidon.Core.Net.World;

namespace tPoseidon.Kr2014.MasterServer.Dispatcher.Handlers;

public static class PvpRewardOperations
{
    public static IReadOnlyList<BagOperation> Execute(IItemStore items, ulong ownerId, IReadOnlyList<BagOperation> operations)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(operations);
        var executed = new List<BagOperation>(operations.Count);
        foreach (var operation in operations)
        {
            if (Apply(items, ownerId, operation) is { } result) executed.Add(result);
        }
        return executed;
    }

    private static BagOperation? Apply(IItemStore items, ulong ownerId, BagOperation operation)
    {
        switch (operation.Kind)
        {
            case QuestResultFrames.Created:
                return Create(items, ownerId, operation);
            case QuestResultFrames.StackChanged:
                return ChangeStack(items, ownerId, operation);
            case QuestResultFrames.Removed:
                return Remove(items, ownerId, operation);
            default:
                return null;
        }
    }

    private static BagOperation? Create(IItemStore items, ulong ownerId, BagOperation operation)
    {
        var bag = items.GetForCharacterBySlotKind(ownerId, SlotKind.Inventory);
        var taken = new HashSet<byte>(bag.Select(held => held.SlotPosition));
        byte slot = 0;
        while (slot < byte.MaxValue && taken.Contains(slot)) slot++;
        if (slot == byte.MaxValue) return null;
        var made = items.GrantToCharacter(ownerId, (int)operation.ItemId, operation.ItemClass, SlotKind.Inventory, slot, operation.Count);
        return operation with { ItemUid = BagItemIds.OnWire(made.ItemUid), Count = made.Stack, MixSlot = made.ItemSlot };
    }

    private static BagOperation? ChangeStack(IItemStore items, ulong ownerId, BagOperation operation)
    {
        var held = Owned(items, ownerId, operation);
        if (held is null || !items.SetStack(held.ItemUid, operation.Count)) return null;
        return operation with { ItemUid = BagItemIds.OnWire(held.ItemUid) };
    }

    private static BagOperation? Remove(IItemStore items, ulong ownerId, BagOperation operation)
    {
        var held = Owned(items, ownerId, operation);
        if (held is null || !items.Delete(held.ItemUid)) return null;
        return operation with { ItemUid = BagItemIds.OnWire(held.ItemUid) };
    }

    private static Item? Owned(IItemStore items, ulong ownerId, BagOperation operation)
    {
        var held = items.FindByUid(BagItemIds.Stored(operation.ItemUid));
        return held is not null && held.CharacterId == ownerId && held.ItemIndex == (int)operation.ItemId ? held : null;
    }
}
