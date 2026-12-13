using tPoseidon.Core.Data;
using tPoseidon.Core.Game.Items;
using tPoseidon.Core.Game.Monsters;

namespace tPoseidon.Core.Net.World;

public static class PresentBoxTrade
{
    public static IReadOnlyList<BagOperation>? Apply(IItemStore store, ulong characterId, PresentBoxOrder order, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(order);
        var box = store.FindByUid(order.BoxUid);
        if (box is null || box.CharacterId != characterId || box.SlotKind != SlotKind.Inventory || (uint)box.ItemIndex != order.BoxItemId) return null;
        var creations = 0;
        foreach (var grant in order.Grants)
        {
            if (grant.JoinUid == 0)
            {
                creations++;
                continue;
            }
            var stack = store.FindByUid(grant.JoinUid);
            if (stack is null || stack.CharacterId != characterId || stack.SlotKind != SlotKind.Inventory || (uint)stack.ItemIndex != grant.ItemId) return null;
        }
        if (creations > PickupRules.BagCapacity - store.BagSlotsInUse(characterId)) return null;

        var operations = new List<BagOperation>(order.Grants.Count + 1);
        var boxOperation = TakeOne(store, box);
        foreach (var grant in order.Grants)
        {
            operations.Add(grant.JoinUid != 0 ? Join(store, grant) : Create(store, characterId, grant, now));
        }
        operations.Add(boxOperation);
        return operations;
    }

    private static BagOperation Join(IItemStore store, PresentBoxGrant grant)
    {
        var total = store.AdjustStack(grant.JoinUid, grant.Count);
        return new BagOperation(QuestResultFrames.StackChanged, grant.ItemClass, grant.ItemId, BagItemIds.OnWire(grant.JoinUid), total);
    }

    private static BagOperation Create(IItemStore store, ulong characterId, PresentBoxGrant grant, DateTimeOffset now)
    {
        var slot = EquipmentRules.FirstFreeBagPosition(store.GetForCharacterBySlotKind(characterId, SlotKind.Inventory));
        var minted = store.GrantToCharacter(characterId, (int)grant.ItemId, grant.ItemClass, SlotKind.Inventory, slot, grant.Count);
        if (grant.PeriodMinutes > 0 && minted.ItemClass == Item.RareClass)
        {
            var expiresAt = now.AddMinutes(grant.PeriodMinutes);
            if (store.SetBreakedAt(minted.ItemUid, expiresAt)) minted = minted with { BreakedAt = expiresAt };
        }
        return new BagOperation(QuestResultFrames.Created, grant.ItemClass, grant.ItemId, BagItemIds.OnWire(minted.ItemUid), minted.Stack, minted.ItemSlot, Options: minted.Rolled);
    }

    private static BagOperation TakeOne(IItemStore store, Item box)
    {
        var wireUid = BagItemIds.OnWire(box.ItemUid);
        if (box.Stack > 1)
        {
            var left = store.AdjustStack(box.ItemUid, -1);
            return new BagOperation(QuestResultFrames.StackChanged, box.ItemClass, (uint)box.ItemIndex, wireUid, left);
        }
        store.Delete(box.ItemUid);
        return new BagOperation(QuestResultFrames.Removed, box.ItemClass, (uint)box.ItemIndex, wireUid, 0);
    }
}
