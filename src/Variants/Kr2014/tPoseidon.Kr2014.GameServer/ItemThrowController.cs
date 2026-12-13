using tPoseidon.Core.Common;
using tPoseidon.Core.Data;
using tPoseidon.Core.Game.Items;
using tPoseidon.Core.Game.Monsters;
using tPoseidon.Core.LibConfig;
using tPoseidon.Core.Net.World;

internal sealed class ItemThrowController
{
    private readonly IItemStore _items;
    private readonly IItemParamLookup _catalog;
    private readonly GroundItemField _groundItems;
    private readonly Func<ushort> _newEntityId;
    private readonly Func<InGameSessionState, Opcode, byte[], Task> _sendToScene;
    private readonly Func<ushort, ZoneGeometry?> _geometry;
    private readonly string _logTag;
    private readonly Random _rng = new();
    private readonly object _lock = new();

    public ItemThrowController(
        IItemStore items,
        IItemParamLookup catalog,
        GroundItemField groundItems,
        Func<ushort> newEntityId,
        Func<InGameSessionState, Opcode, byte[], Task> sendToScene,
        Func<ushort, ZoneGeometry?> geometry,
        string logTag)
    {
        _items = items ?? throw new ArgumentNullException(nameof(items));
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        _groundItems = groundItems ?? throw new ArgumentNullException(nameof(groundItems));
        _newEntityId = newEntityId ?? throw new ArgumentNullException(nameof(newEntityId));
        _sendToScene = sendToScene ?? throw new ArgumentNullException(nameof(sendToScene));
        _geometry = geometry ?? throw new ArgumentNullException(nameof(geometry));
        _logTag = logTag ?? throw new ArgumentNullException(nameof(logTag));
    }

    public async Task ThrowAsync(InGameSessionState thrower, ReadOnlyMemory<byte> body)
    {
        if (thrower.Character is not { } character) return;
        if (!ItemThrowRules.TryRead(body.Span, out var request))
        {
            await SendAsync(thrower, Opcode.S2C_ITEM_THROW_REFUSED, Array.Empty<byte>()).ConfigureAwait(false);
            return;
        }
        var held = _items.FindByUid(BagItemIds.Stored(request.WireUid));
        var keptInBag = _catalog.GetById((int)request.ItemId)?.IsKeptInBag ?? false;
        var outcome = ItemThrowRules.Judge(held, character.CharacterId, request.Count, keptInBag);
        if (outcome == ThrowOutcome.Ignored)
        {
            Console.WriteLine($"{_logTag} [items] 0x{thrower.PlayerEntityId:X4} cannot throw item {request.ItemId}: it stays in the bag");
            return;
        }
        if (outcome == ThrowOutcome.Refused || held is null)
        {
            Console.WriteLine($"{_logTag} [items] 0x{thrower.PlayerEntityId:X4} throw of item {request.ItemId} uid 0x{request.WireUid:X} x{request.Count} refused");
            await SendAsync(thrower, Opcode.S2C_ITEM_THROW_REFUSED, Array.Empty<byte>()).ConfigureAwait(false);
            return;
        }

        BagOperation operation;
        var rare = held.ItemClass == Item.RareClass;
        if (outcome == ThrowOutcome.PartOfStack)
        {
            var left = _items.AdjustStack(held.ItemUid, -request.Count);
            operation = ItemDropOperations.Part(held, left);
        }
        else
        {
            var removed = rare ? _items.UnassignFromCharacter(held.ItemUid) : _items.Delete(held.ItemUid);
            if (!removed)
            {
                await SendAsync(thrower, Opcode.S2C_ITEM_THROW_REFUSED, Array.Empty<byte>()).ConfigureAwait(false);
                return;
            }
            operation = ItemDropOperations.Whole(held);
        }
        await SendAsync(thrower, Opcode.S2C_ITEM_OPERATION, QuestResultFrames.ItemOperation(operation)).ConfigureAwait(false);
        thrower.Pet?.Speech.Raise(tPoseidon.Core.Game.Pets.PetSpeechState.ItemDropEvent);

        var (x, y) = ItemThrowRules.Landing(thrower.PlayerX, thrower.PlayerY, request.X, request.Y, CellOpen(_geometry(thrower.MapId)));
        var item = new FieldItem(
            _newEntityId(),
            thrower.MapId,
            x,
            y,
            held.ItemIndex,
            rare ? held.Stack : request.Count,
            held.ItemClass,
            IsMoney: false,
            thrower.PlayerEntityId,
            FieldItem.NoOwner,
            DateTimeOffset.UtcNow)
        {
            ItemUid = rare ? held.ItemUid : 0,
            InstanceKey = thrower.InstanceKey,
        };
        _groundItems.Add(item);
        await _sendToScene(thrower, Opcode.S2C_ITEM_THROWN, GroundItemFrames.Thrown(item, thrower.PlayerX, thrower.PlayerY)).ConfigureAwait(false);
        Console.WriteLine($"{_logTag} [items] 0x{thrower.PlayerEntityId:X4} throws item {held.ItemIndex} x{item.Count} as 0x{item.EntityId:X4} at ({x},{y})");
    }

    private static Func<int, int, bool> CellOpen(ZoneGeometry? geometry)
        => geometry is null
            ? (_, _) => true
            : (cellX, cellY) => geometry.ContainsCell(cellX, cellY) && !geometry.IsBlocked(cellX, cellY);

    private Task SendAsync(InGameSessionState player, Opcode opcode, byte[] payload)
    {
        byte randKey;
        lock (_lock) randKey = (byte)_rng.Next(1, 256);
        return player.SendFrameAsync(opcode, payload, randKey, default);
    }
}
