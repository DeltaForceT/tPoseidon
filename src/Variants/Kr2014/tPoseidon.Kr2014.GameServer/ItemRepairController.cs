using tPoseidon.Core.Common;
using tPoseidon.Core.Data;
using tPoseidon.Core.Game.Items;
using tPoseidon.Core.LibConfig;
using tPoseidon.Core.Net.World;

internal sealed class ItemRepairController
{
    private readonly Func<EquipStatusUpgrade, CancellationToken, Task<EquipStatusUpgradeResult>> _apply;
    private readonly IItemStore _items;
    private readonly IItemParamLookup _catalog;
    private readonly int _bagCapacity;
    private readonly string _logTag;
    private readonly Random _rng = new();
    private readonly object _rngGate = new();

    public ItemRepairController(
        Func<EquipStatusUpgrade, CancellationToken, Task<EquipStatusUpgradeResult>> apply,
        IItemStore items,
        IItemParamLookup catalog,
        int bagCapacity,
        string logTag)
    {
        _apply = apply ?? throw new ArgumentNullException(nameof(apply));
        _items = items ?? throw new ArgumentNullException(nameof(items));
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        _bagCapacity = bagCapacity;
        _logTag = logTag ?? throw new ArgumentNullException(nameof(logTag));
    }

    public async Task RepairAsync(InGameSessionState player, ReadOnlyMemory<byte> payload)
    {
        ArgumentNullException.ThrowIfNull(player);
        if (player.UpgradeBusy || player.PlayerStateWordSet)
        {
            await CancelAsync(player, "another request is pending").ConfigureAwait(false);
            return;
        }
        if (!ItemRepairFrames.TryReadRequest(payload.Span, out var wireUid) || player.Character is not { } character)
        {
            await CancelAsync(player, $"request of {payload.Length} bytes").ConfigureAwait(false);
            return;
        }
        var bag = _items.GetForCharacterBySlotKind(character.CharacterId, SlotKind.Inventory);
        var target = bag.FirstOrDefault(held => held.ItemUid == BagItemIds.Stored(wireUid));
        if (target is null || _catalog.GetById(target.ItemIndex) is not { } targetDefinition || !ItemRepairRules.Repairable(targetDefinition, target))
        {
            await CancelAsync(player, $"item 0x{wireUid:X} cannot be repaired").ConfigureAwait(false);
            return;
        }
        var cost = ItemRepairRules.Cost(target);
        var material = ItemRepairRules.Material(bag);
        if (material is null || _catalog.GetById(material.ItemIndex) is not { } materialDefinition || !ItemRepairRules.MaterialUsable(materialDefinition, material, cost))
        {
            await CancelAsync(player, $"item {target.ItemIndex} needs {cost} x {ItemRepairRules.MaterialItemId}").ConfigureAwait(false);
            return;
        }
        var rows = new List<EquipUpgradeItem>(2)
        {
            EquipUpgradeOperations.Update(target with { RefineState = ItemRepairRules.Repaired }, target.Stack, target.ItemSlot),
            EquipUpgradeOperations.Take(material, cost),
        };
        player.UpgradeBusy = true;
        EquipStatusUpgradeResult result;
        try
        {
            result = await _apply(new EquipStatusUpgrade(character.CharacterId, 0, _bagCapacity, rows), default).ConfigureAwait(false);
        }
        finally
        {
            player.UpgradeBusy = false;
        }
        if (!result.Succeeded)
        {
            await CancelAsync(player, $"store refused with code {result.Error}").ConfigureAwait(false);
            return;
        }
        var consumed = material.Stack <= cost;
        var materialOperation = new BagOperation(
            consumed ? QuestResultFrames.Removed : QuestResultFrames.StackChanged,
            materialDefinition.ObjectClass,
            (uint)material.ItemIndex,
            BagItemIds.OnWire(material.ItemUid),
            consumed ? cost : (ushort)(material.Stack - cost));
        if (consumed) player.TimedItems.Forget(material.ItemUid);
        await SendAsync(player, Opcode.S2C_OP_02BC_TBD, ItemRepairFrames.Repaired(target.ItemUid, materialOperation)).ConfigureAwait(false);
        Log(player, $"item {target.ItemIndex} level {target.RefineLevel} repaired with {cost} x {material.ItemIndex}");
    }

    private async Task CancelAsync(InGameSessionState player, string reason)
    {
        Log(player, $"cancelled: {reason}");
        await SendAsync(player, Opcode.S2C_OP_02BD_TBD, ItemRepairFrames.Cancelled()).ConfigureAwait(false);
    }

    private void Log(InGameSessionState player, string message) =>
        Console.WriteLine($"{_logTag} [item-repair] 0x{player.PlayerEntityId:X4} {message}");

    private Task SendAsync(InGameSessionState player, Opcode opcode, byte[] payload)
    {
        byte randKey;
        lock (_rngGate) randKey = (byte)_rng.Next(1, 256);
        return player.SendFrameAsync(opcode, payload, randKey, default);
    }
}
