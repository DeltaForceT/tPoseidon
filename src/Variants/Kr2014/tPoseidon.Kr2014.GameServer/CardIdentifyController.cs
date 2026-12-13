using tPoseidon.Core.Common;
using tPoseidon.Core.Data;
using tPoseidon.Core.Game.Cards;
using tPoseidon.Core.Game.Items;
using tPoseidon.Core.Game.Monsters;
using tPoseidon.Core.Game.SoulSeed;
using tPoseidon.Core.LibConfig;
using tPoseidon.Core.Net.World;

internal sealed class CardIdentifyController
{
    private readonly Func<CardIdentifyTables> _tables;
    private readonly IItemStore _items;
    private readonly IItemParamLookup _catalog;
    private readonly ItemManager _itemManager;
    private readonly GroundItemField _groundItems;
    private readonly Func<ushort> _newEntityId;
    private readonly Func<InGameSessionState, Opcode, byte[], Task> _sendToScene;
    private readonly Func<InGameSessionState, Opcode, byte[], Task> _sendToViewers;
    private readonly Func<InGameSessionState, int, int, Task> _seedEvent;
    private readonly int _bagCapacity;
    private readonly string _logTag;
    private readonly Func<ushort, ZoneGeometry?> _geometryOf;
    private readonly Random _rng = new();
    private readonly object _rngGate = new();

    public CardIdentifyController(
        Func<CardIdentifyTables> tables,
        IItemStore items,
        IItemParamLookup catalog,
        ItemManager itemManager,
        GroundItemField groundItems,
        Func<ushort> newEntityId,
        Func<InGameSessionState, Opcode, byte[], Task> sendToScene,
        Func<InGameSessionState, Opcode, byte[], Task> sendToViewers,
        Func<InGameSessionState, int, int, Task> seedEvent,
        Func<ushort, ZoneGeometry?> geometryOf,
        int bagCapacity,
        string logTag)
    {
        _tables = tables ?? throw new ArgumentNullException(nameof(tables));
        _items = items ?? throw new ArgumentNullException(nameof(items));
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        _itemManager = itemManager ?? throw new ArgumentNullException(nameof(itemManager));
        _groundItems = groundItems ?? throw new ArgumentNullException(nameof(groundItems));
        _newEntityId = newEntityId ?? throw new ArgumentNullException(nameof(newEntityId));
        _sendToScene = sendToScene ?? throw new ArgumentNullException(nameof(sendToScene));
        _sendToViewers = sendToViewers ?? throw new ArgumentNullException(nameof(sendToViewers));
        _seedEvent = seedEvent ?? throw new ArgumentNullException(nameof(seedEvent));
        _geometryOf = geometryOf ?? throw new ArgumentNullException(nameof(geometryOf));
        _bagCapacity = bagCapacity;
        _logTag = logTag ?? throw new ArgumentNullException(nameof(logTag));
    }

    public static void CardUsed(InGameSessionState player, ItemParamEntry card)
    {
        ArgumentNullException.ThrowIfNull(player);
        player.PendingMonsterCard = card;
    }

    public async Task StartAsync(InGameSessionState player)
    {
        ArgumentNullException.ThrowIfNull(player);
        if (player.CardIdentify) return;
        player.CardIdentify = true;
        player.CardGame = new CardIdentifyGame();
        await SendAsync(player, Opcode.S2C_CARD_IDENTIFY_STARTED, Array.Empty<byte>()).ConfigureAwait(false);
        await _sendToViewers(player, Opcode.S2C_CARD_IDENTIFY_MARKER_SHOWN, CardIdentifyFrames.Marker(player.PlayerEntityId)).ConfigureAwait(false);
        Log(player, "starts");
    }

    public async Task DealAsync(InGameSessionState player, ReadOnlyMemory<byte> payload)
    {
        ArgumentNullException.ThrowIfNull(player);
        if (!CardIdentifyFrames.TryReadCard(payload.Span, out var cardItemId))
        {
            Log(player, $"deal ignored: payload of {payload.Length} bytes is too short to hold a card item id");
            return;
        }
        if (!player.CardIdentify)
        {
            Log(player, $"deal with card {cardItemId} ignored: card identification is not running");
            return;
        }
        if (player.CardGame is not { } game)
        {
            Log(player, $"deal with card {cardItemId} ignored: no card identification game is open");
            return;
        }
        if (player.PendingMonsterCard is not { } card || card.Id != (int)cardItemId)
        {
            Log(player, $"deal with card {cardItemId} refused: no such monster card was used since the last deal; the game ends so the client does not wait for a deal");
            await EndAsync(player).ConfigureAwait(false);
            return;
        }
        player.PendingMonsterCard = null;
        bool dealt;
        lock (_rngGate) dealt = game.Deal(card.CardNum, _tables(), _rng.Next);
        if (!dealt)
        {
            Log(player, $"stage {game.Stage}: no CardIdentify_GradeInfo / ResultTable rows to deal from; the game ends so the client does not wait for a deal");
            await EndAsync(player).ConfigureAwait(false);
            return;
        }
        await SendAsync(player, Opcode.S2C_CARD_IDENTIFY_LIFE, CardIdentifyFrames.Life(game.Life)).ConfigureAwait(false);
        await SendAsync(player, Opcode.S2C_CARD_IDENTIFY_DEALT, CardIdentifyFrames.Dealt(game.Stage, game.SpecialPosition)).ConfigureAwait(false);
        await _seedEvent(player, SoulSeedRules.CardIdentifyDealEvent, 1).ConfigureAwait(false);
        Log(player, $"stage {game.Stage} dealt with card {card.Id} (value {card.CardNum}), life {game.Life}, special {game.SpecialPosition}");
    }

    public async Task FlipAsync(InGameSessionState player, ReadOnlyMemory<byte> payload)
    {
        ArgumentNullException.ThrowIfNull(player);
        if (!CardIdentifyFrames.TryReadPosition(payload.Span, out var position) || !player.CardIdentify || player.CardGame is not { } game) return;
        if (game.Flip(position) is not { } card) return;
        await SendAsync(player, Opcode.S2C_CARD_IDENTIFY_FLIPPED, CardIdentifyFrames.Flipped((uint)position, (uint)card.ItemId, (ushort)card.Group)).ConfigureAwait(false);
    }

    public async Task PairAsync(InGameSessionState player, ReadOnlyMemory<byte> payload)
    {
        ArgumentNullException.ThrowIfNull(player);
        if (!CardIdentifyFrames.TryReadPair(payload.Span, out var first, out var second) || !player.CardIdentify || player.CardGame is not { } game) return;
        if (game.Pair(first, second, _tables().ComboRatios) is not { } outcome) return;
        if (!outcome.Matched)
        {
            await SendAsync(player, Opcode.S2C_CARD_IDENTIFY_LIFE, CardIdentifyFrames.Life(game.Life)).ConfigureAwait(false);
            await SendAsync(player, Opcode.S2C_CARD_IDENTIFY_MISSED, Array.Empty<byte>()).ConfigureAwait(false);
            Log(player, $"cards {first} / {second} differ, life {game.Life}");
            if (outcome.Ends) await EndAsync(player).ConfigureAwait(false);
            return;
        }
        var rewardResult = GiveItem(player, outcome.ItemId);
        await SendAsync(player, Opcode.S2C_CARD_IDENTIFY_LIFE, CardIdentifyFrames.Life(game.Life)).ConfigureAwait(false);
        await SendAsync(player, Opcode.S2C_CARD_IDENTIFY_MATCHED, CardIdentifyFrames.Matched((uint)outcome.ItemId, game.Combo, (uint)Math.Max(0, game.Score), rewardResult.Dropped)).ConfigureAwait(false);
        await SendGiveResultAsync(player, rewardResult).ConfigureAwait(false);
        if (SoulSeedRules.CardIdentifyComboEvent(game.Combo) is { } comboEvent) await _seedEvent(player, comboEvent, 1).ConfigureAwait(false);
        if (SoulSeedRules.SecretCardEvent(outcome.ItemId) is { } secretEvent) await _seedEvent(player, secretEvent, 1).ConfigureAwait(false);
        Log(player, $"pair of item {outcome.ItemId}: combo {game.Combo}, score {game.Score}, life {game.Life}{(rewardResult.Dropped ? ", dropped at the feet" : string.Empty)}");
    }

    public async Task TakeAsync(InGameSessionState player, ReadOnlyMemory<byte> payload)
    {
        ArgumentNullException.ThrowIfNull(player);
        if (!CardIdentifyFrames.TryReadPosition(payload.Span, out var position) || !player.CardIdentify || player.CardGame is not { } game) return;
        if (game.Take(position) is not { } taken) return;
        var rewardResult = GiveItem(player, taken.ItemId);
        if (taken.LifeChanged) await SendAsync(player, Opcode.S2C_CARD_IDENTIFY_LIFE, CardIdentifyFrames.Life(game.Life)).ConfigureAwait(false);
        await SendAsync(player, Opcode.S2C_CARD_IDENTIFY_TAKEN, CardIdentifyFrames.Taken((uint)taken.ItemId)).ConfigureAwait(false);
        await SendGiveResultAsync(player, rewardResult).ConfigureAwait(false);
        if (SoulSeedRules.SecretCardEvent(taken.ItemId) is { } secretEvent) await _seedEvent(player, secretEvent, 1).ConfigureAwait(false);
        Log(player, $"single card {position} taken: item {taken.ItemId}, life {game.Life}{(rewardResult.Dropped ? ", dropped at the feet" : string.Empty)}");
    }

    public async Task EndAsync(InGameSessionState player)
    {
        ArgumentNullException.ThrowIfNull(player);
        if (!player.CardIdentify) return;
        var game = player.CardGame;
        player.CardIdentify = false;
        player.CardGame = null;
        player.PendingMonsterCard = null;
        var score = game?.Score ?? 0;
        var tables = _tables();
        var level = player.Stats?.Level ?? 0;
        var reward = CardIdentifyGame.Reward(score, level, tables.ExpRatio, tables.TmExpRatio);
        var frames = new List<(Opcode Opcode, byte[] Payload)>();
        if (reward.Exp > 0 && player.GainRewardExp is { } gainExp)
        {
            frames.AddRange(gainExp((int)Math.Min(reward.Exp, int.MaxValue)).Select(frame => (frame.Opcode, frame.Payload)));
        }
        if (reward.TmExp > 0 && player.GainRewardTmExp is { } gainTm) frames.AddRange(gainTm((int)Math.Min(reward.TmExp, int.MaxValue)));
        foreach (var (opcode, framePayload) in frames) await SendAsync(player, opcode, framePayload).ConfigureAwait(false);
        await _sendToViewers(player, Opcode.S2C_CARD_IDENTIFY_MARKER_HIDDEN, CardIdentifyFrames.Marker(player.PlayerEntityId)).ConfigureAwait(false);
        await SendAsync(player, Opcode.CARD_IDENTIFY_END, CardIdentifyFrames.Ended((uint)Math.Max(0, score), reward.Exp, reward.TmExp)).ConfigureAwait(false);
        Log(player, $"CardIdentifyEnd() - score {score}, exp {reward.Exp}, TM exp {reward.TmExp} (level {level}, {game?.Stage ?? 0} stages)");
    }

    private readonly record struct CardGiveResult(bool Dropped, byte[]? AddPacket, FieldItem? GroundItem);

    private CardGiveResult GiveItem(InGameSessionState player, int itemId)
    {
        if (player.Character is not { } character || _catalog.GetById(itemId) is not { } definition)
        {
            Log(player, $"reward item {itemId} has no item row");
            return new CardGiveResult(false, null, null);
        }
        var bag = _items.GetForCharacterBySlotKind(character.CharacterId, SlotKind.Inventory);
        var stack = definition.IsStackable ? bag.FirstOrDefault(held => held.ItemIndex == itemId) : null;
        var bagWeight = bag.Sum(held => (_catalog.GetById(held.ItemIndex)?.Weight ?? 0) * held.WeightUnits);
        var fits = PickupRules.Fits(player.PlayerMaxWt, bagWeight, _items.BagSlotsInUse(character.CharacterId), stack is not null, definition.Weight, 1) && (stack is not null || _items.BagSlotsInUse(character.CharacterId) < _bagCapacity);
        if (fits && stack is not null)
        {
            var total = _items.AdjustStack(stack.ItemUid, 1);
            var payload = GroundItemFrames.AddedToBag(
                PickupRules.StackGrew,
                definition.ObjectClass,
                (uint)itemId,
                BagItemIds.OnWire(stack.ItemUid),
                total,
                stack.ItemSlot,
                Array.Empty<ItemProperty>());
            return new CardGiveResult(false, payload, null);
        }
        if (fits)
        {
            var minted = _itemManager.GrantRewardItem(character.CharacterId, itemId, 1, itemClassOverride: definition.ObjectClass);
            var payload = GroundItemFrames.AddedToBag(
                PickupRules.ItemCreated,
                definition.ObjectClass,
                (uint)itemId,
                BagItemIds.OnWire(minted.ItemUid),
                minted.Stack,
                minted.ItemSlot,
                Array.Empty<ItemProperty>());
            return new CardGiveResult(false, payload, null);
        }
        (ushort X, ushort Y) spot;
        lock (_rngGate) spot = tPoseidon.Core.Game.Monsters.DropPlacement.PlaceItem(_geometryOf(player.MapId), player.PlayerX, player.PlayerY, _rng);
        var item = new FieldItem(_newEntityId(), player.MapId, spot.X, spot.Y, itemId, 1, definition.ObjectClass, false,
            player.PlayerEntityId, player.PlayerEntityId, DateTimeOffset.UtcNow)
        {
            InstanceKey = player.InstanceKey,
        };
        _groundItems.Add(item);
        return new CardGiveResult(true, null, item);
    }

    private async Task SendGiveResultAsync(InGameSessionState player, CardGiveResult result)
    {
        if (result.GroundItem is { } item)
        {
            await _sendToScene(player, Opcode.S2C_OP_000C_TBD, GroundItemFrames.Dropped(item)).ConfigureAwait(false);
            return;
        }
        if (result.AddPacket is { } payload)
        {
            await SendAsync(player, Opcode.S2C_ADD_TO_INVENTORY, payload).ConfigureAwait(false);
        }
    }

    private void Log(InGameSessionState player, string message) =>
        Console.WriteLine($"{_logTag} [card identify] 0x{player.PlayerEntityId:X4} {message}");

    private Task SendAsync(InGameSessionState player, Opcode opcode, byte[] payload)
    {
        byte randKey;
        lock (_rngGate) randKey = (byte)_rng.Next(1, 256);
        return player.SendFrameAsync(opcode, payload, randKey, default);
    }
}
