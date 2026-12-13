using tPoseidon.Core.Data;
using tPoseidon.Core.Game.Items;
using tPoseidon.Core.Game.Monsters;
using tPoseidon.Core.LibConfig;

namespace tPoseidon.Core.Net.World;

public sealed partial class ItemUseService
{
    private int _presentBoxPending;

    public bool PresentBoxPending => Volatile.Read(ref _presentBoxPending) != 0;

    public async Task OpenBonusPresentAsync(ReadOnlyMemory<byte> payload, CancellationToken ct)
    {
        if (!PresentBoxFrames.TryReadOpen(payload.Span, out var wireUid)) return;
        if (_player.Character() is not { } character) return;
        var (code, reason) = await TryOpenBonusPresentAsync(character, wireUid, ct).ConfigureAwait(false);
        if (code == 0) return;
        Console.WriteLine($"{_logTag} {_remote()}   present box 0x{BagItemIds.Stored(wireUid):X} refused with {code}: {reason}");
        await SendAsync(PresentBoxFrames.Refused, PresentBoxFrames.Refusal(code), ct).ConfigureAwait(false);
    }

    private async Task<(ushort Code, string Reason)> TryOpenBonusPresentAsync(Character character, ulong wireUid, CancellationToken ct)
    {
        if (((_player.Condition?.Invoke() ?? 0) & ItemUseRules.NoItemUseCondition) != 0)
        {
            return (PresentBoxFrames.Failed, "a condition forbids using items");
        }
        if (_player.StateWordSet?.Invoke() == true || Interlocked.CompareExchange(ref _presentBoxPending, 1, 0) != 0)
        {
            return (PresentBoxFrames.Failed, "the player state word is set");
        }
        try
        {
            return await OpenBonusPresentHeldAsync(character, wireUid, ct).ConfigureAwait(false);
        }
        finally
        {
            Volatile.Write(ref _presentBoxPending, 0);
        }
    }

    private async Task<(ushort Code, string Reason)> OpenBonusPresentHeldAsync(Character character, ulong wireUid, CancellationToken ct)
    {
        if (Held(character, wireUid) is not { } held
            || held.Definition.Type != ItemParamEntry.UseItemType
            || held.Definition.Effect != PresentRolls.RandomBoxEffect)
        {
            return (PresentBoxFrames.WrongItem, "not a random box in the bag");
        }
        var box = held.Item;
        if (_player.BonusPresent?.Invoke(box.ItemIndex) is not { } bonus)
        {
            return (PresentBoxFrames.Failed, $"item {box.ItemIndex} has no {BonusPresentEntry.TableName} row");
        }

        var entries = new List<PresentGrant>();
        var created = 0;
        var weight = 0L;
        Func<int, bool> stackable = itemId => _catalog.GetById(itemId) is { IsStackable: true };
        Func<int, int> weightOf = itemId => _catalog.GetById(itemId)?.Weight ?? 0;
        Func<int, int> below = limit =>
        {
            lock (_rng) return _rng.Next(limit);
        };
        if (!_presents.TryGetValue(box.ItemIndex, out var present)
            || !PresentRolls.Generate(present, entries, stackable, weightOf, below, ref created, ref weight))
        {
            return (PresentBoxFrames.Failed, $"present {box.ItemIndex} rolled nothing");
        }
        var bonusBox = entries.Count > 0 && entries[0].ItemId == bonus.SelectItemId ? bonus.PickBonusPresentId : bonus.UnpickBonusPresentId;
        if (!_presents.TryGetValue(bonusBox, out var bonusPresent)
            || !PresentRolls.Generate(bonusPresent, entries, stackable, weightOf, below, ref created, ref weight))
        {
            return (PresentBoxFrames.Failed, $"bonus present {bonusBox} rolled nothing");
        }

        var bag = _items.GetForCharacterBySlotKind(character.CharacterId, SlotKind.Inventory);
        var bagWeight = bag.Sum(heldItem => (long)(_catalog.GetById(heldItem.ItemIndex)?.Weight ?? 0) * heldItem.WeightUnits);
        if (bagWeight + weight >= _player.MaxWeight())
        {
            return (PresentBoxFrames.TooHeavy, $"bag weight {bagWeight} + {weight} of {_player.MaxWeight()}");
        }
        var free = PickupRules.BagCapacity - _items.BagSlotsInUse(character.CharacterId);
        if (created > free)
        {
            return (PresentBoxFrames.NoFreeSlot, $"{created} free bag slots needed, {free} free");
        }

        var grants = PresentRolls.Merge(entries, stackable);
        if (grants.Any(grant => _catalog.GetById(grant.ItemId) is null) || _player.PresentBox is not { } master)
        {
            return (PresentBoxFrames.Failed, "a rolled item is not in the item table or no master link");
        }
        var order = new PresentBoxOrder(
            _player.ZoneId?.Invoke() ?? 0,
            _player.EntityId(),
            box.ItemUid,
            (uint)box.ItemIndex,
            box.ItemClass,
            grants.Select(grant => GrantOf(character.CharacterId, bag, grant)).ToList());
        var result = await master(order, ct).ConfigureAwait(false);
        if (result is null) return (PresentBoxFrames.Failed, "the master declined");

        var timedGrants = new List<Item>();
        foreach (var operation in result.Operations)
        {
            if (operation.Kind != QuestResultFrames.Created || operation.ItemClass != Item.RareClass) continue;
            if (_items.FindByUid(BagItemIds.Stored(operation.ItemUid)) is { } minted && TimedItemRules.IsTimed(minted)) timedGrants.Add(minted);
        }
        if (timedGrants.Count > 0 && _player.TimedItemsGranted is { } announce) await announce(TimedItemPeriods.Registered(timedGrants), ct).ConfigureAwait(false);
        _player.PresentBoxOpened?.Invoke();
        await SendAsync(PresentBoxFrames.Opened, PresentBoxFrames.Result(result.Operations), ct).ConfigureAwait(false);
        Console.WriteLine($"{_logTag} {_remote()}   random box {box.ItemIndex} opened: {string.Join(", ", grants.Select(grant => $"{grant.ItemId} x{grant.Count}"))}");
        return (0, string.Empty);
    }

    private PresentBoxGrant GrantOf(ulong characterId, IReadOnlyList<Item> bag, PresentGrant grant)
    {
        var given = _catalog.GetById(grant.ItemId)!;
        var count = (ushort)Math.Clamp(grant.Count, PresentRolls.SmallestCount, ushort.MaxValue);
        var join = given.IsStackable ? bag.FirstOrDefault(held => held.ItemIndex == grant.ItemId) : null;
        if (join is not null) return new PresentBoxGrant((uint)grant.ItemId, given.ObjectClass, count, 0, join.ItemUid);
        var period = TimedItemPeriods.MinutesOf(given, _itemManager.TimerMinutes);
        return new PresentBoxGrant((uint)grant.ItemId, given.ObjectClass, _itemManager.NewStack(grant.ItemId, count), period, 0);
    }
}
