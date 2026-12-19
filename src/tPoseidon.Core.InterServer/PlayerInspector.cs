using tPoseidon.Core.Data;
using tPoseidon.Core.Game.Monsters;
using tPoseidon.Core.Net.Dialogs;

namespace tPoseidon.Core.InterServer;

public sealed class PlayerInspector
{
    public const int RareGiveLimit = 50;

    public static readonly long BankLimit = tPoseidon.Core.Common.ServerRates.CapsSection.BankLimit(0);

    private readonly IItemStore _items;
    private readonly IBankStore _bank;
    private readonly ICharStore _characters;
    private readonly ICharacterMoneyStore _money;
    private readonly long _galderLimit;

    public PlayerInspector(IItemStore items, IBankStore bank, ICharStore characters, ICharacterMoneyStore money, long galderLimit)
    {
        _items = items ?? throw new ArgumentNullException(nameof(items));
        _bank = bank ?? throw new ArgumentNullException(nameof(bank));
        _characters = characters ?? throw new ArgumentNullException(nameof(characters));
        _money = money ?? throw new ArgumentNullException(nameof(money));
        _galderLimit = galderLimit;
    }

    public InspectResult Run(ulong characterId, InspectRequest request)
    {
        if (_characters.GetCharacterById(characterId) is not { } character) return InspectResult.Refused(InspectError.NoCharacter);
        return request.Op switch
        {
            InspectOp.RemoveItem => Remove(character, request),
            InspectOp.GiveItem => Give(character, request),
            InspectOp.Sort => Sort(character, request.Place),
            InspectOp.Galders => Galders(character, request),
            _ => InspectResult.Refused(InspectError.BadArguments),
        };
    }

    private InspectResult Remove(Character character, InspectRequest request)
    {
        if (request.Count == 0) return InspectResult.Refused(InspectError.BadCount);
        var held = Stored(character, request.Place).FirstOrDefault(entry => entry.Item.ItemUid == request.ItemUid);
        if (held.Item is null) return InspectResult.Refused(InspectError.NoItem);
        if (request.Count > held.Item.Stack) return InspectResult.Refused(InspectError.BadCount);
        if (request.Count == held.Item.Stack)
        {
            return _items.Delete(held.Item.ItemUid) ? InspectResult.Done(0, request.Count) : InspectResult.Refused(InspectError.StoreFailed);
        }

        return InspectResult.Done(_items.AdjustStack(held.Item.ItemUid, -request.Count), request.Count);
    }

    private InspectResult Give(Character character, InspectRequest request)
    {
        if (request.Count == 0 || request.ItemIndex <= 0) return InspectResult.Refused(InspectError.BadCount);
        var rare = request.ItemClass == Item.RareClass;
        if (rare && request.Count > RareGiveLimit) return InspectResult.Refused(InspectError.BadCount);
        var stored = Stored(character, request.Place);
        if (request.Stackable && !rare && stored.FirstOrDefault(entry => entry.Item.ItemIndex == request.ItemIndex).Item is { } merge)
        {
            var limit = request.Place == InspectPlace.Bank ? BankService.StackLimit : ushort.MaxValue;
            if (merge.Stack + request.Count > limit) return InspectResult.Refused(InspectError.BadCount);
            return InspectResult.Done(_items.AdjustStack(merge.ItemUid, request.Count), request.Count);
        }

        var created = rare ? request.Count : 1;
        var stack = rare ? (ushort)1 : request.Count;
        if (request.Place == InspectPlace.Bank && request.Count > BankService.StackLimit) return InspectResult.Refused(InspectError.BadCount);
        for (var made = 0; made < created; made++)
        {
            var result = Create(character, request, stack, stored);
            if (!result.Ok) return result;
            stored = Stored(character, request.Place);
        }

        return InspectResult.Done(stack, request.Count);
    }

    private InspectResult Create(Character character, InspectRequest request, ushort stack, IReadOnlyList<(Item Item, byte Kind)> stored)
    {
        switch (request.Place)
        {
            case InspectPlace.Bag:
                if (_items.BagSlotsInUse(character.CharacterId) >= PickupRules.BagCapacity) return InspectResult.Refused(InspectError.NoRoom);
                _items.GrantToCharacter(character.CharacterId, request.ItemIndex, request.ItemClass, SlotKind.Inventory, 0, stack);
                return InspectResult.Done(stack);
            case InspectPlace.Warehouse:
                foreach (var tab in WarehouseService.Tabs(character.WarehouseSlots))
                {
                    var inTab = stored.Where(entry => entry.Kind == tab.Id).Select(entry => entry.Item).ToList();
                    if (inTab.Count >= tab.Slots) continue;
                    _items.GrantToCharacter(character.CharacterId, request.ItemIndex, request.ItemClass, tab.Id, FreePosition(inTab, WarehouseService.TabSlots), stack);
                    return InspectResult.Done(stack);
                }

                return InspectResult.Refused(InspectError.NoRoom);
            default:
                if (stored.Count >= BankService.Capacity) return InspectResult.Refused(InspectError.NoRoom);
                var made = _items.GrantToCharacter(character.CharacterId, request.ItemIndex, request.ItemClass, SlotKind.Inventory, 0, stack);
                try
                {
                    _bank.Deposit(character.OwnerAccountId, made.ItemUid, FreePosition(stored.Select(entry => entry.Item).ToList(), byte.MaxValue));
                }
                catch
                {
                    _items.Delete(made.ItemUid);
                    return InspectResult.Refused(InspectError.StoreFailed);
                }

                return InspectResult.Done(stack);
        }
    }

    private InspectResult Sort(Character character, InspectPlace place)
    {
        if (place == InspectPlace.Bag) return InspectResult.Refused(InspectError.NotHere);
        var stored = Stored(character, place);
        var moved = 0;
        foreach (var group in stored.GroupBy(entry => entry.Kind))
        {
            var ordered = group.Select(entry => entry.Item).OrderBy(item => item.ItemClass).ThenBy(item => item.ItemIndex).ThenBy(item => item.ItemUid).ToList();
            for (var index = 0; index < ordered.Count; index++)
            {
                var done = place == InspectPlace.Bank
                    ? _bank.Move(character.OwnerAccountId, ordered[index].ItemUid, (byte)index)
                    : _items.MoveToSlot(ordered[index].ItemUid, group.Key, (byte)index);
                if (!done) return InspectResult.Refused(InspectError.StoreFailed);
                moved++;
            }
        }

        return InspectResult.Done(moved);
    }

    private InspectResult Galders(Character character, InspectRequest request)
    {
        switch (request.Place)
        {
            case InspectPlace.Bag:
                return _money.AdjustMoney(character.CharacterId, request.Amount, _galderLimit) is { } total
                    ? InspectResult.Done(total)
                    : InspectResult.Refused(InspectError.NoCharacter);
            case InspectPlace.Bank:
                if (request.Amount > 0 && _bank.GetMoney(character.OwnerAccountId) + request.Amount > Math.Max(_bank.GetMoney(character.OwnerAccountId), BankLimit)) return InspectResult.Refused(InspectError.BadCount);
                return InspectResult.Done(_bank.AdjustMoney(character.OwnerAccountId, request.Amount));
            default:
                return InspectResult.Refused(InspectError.NotHere);
        }
    }

    private List<(Item Item, byte Kind)> Stored(Character character, InspectPlace place) => place switch
    {
        InspectPlace.Bag => _items.GetForCharacterBySlotKind(character.CharacterId, SlotKind.Inventory).Select(item => (Item: item, Kind: SlotKind.Inventory)).ToList(),
        InspectPlace.Warehouse => InspectPlaces.WarehouseKinds.SelectMany(kind => _items.GetForCharacterBySlotKind(character.CharacterId, kind).Select(item => (Item: item, Kind: kind))).ToList(),
        _ => _bank.GetItems(character.OwnerAccountId).Select(item => (Item: item, Kind: (byte)0)).ToList(),
    };

    private static byte FreePosition(IReadOnlyList<Item> stored, int slots)
    {
        var taken = new HashSet<byte>(stored.Select(item => item.SlotPosition));
        for (var position = 0; position < slots; position++)
        {
            if (!taken.Contains((byte)position)) return (byte)position;
        }

        return (byte)Math.Min(slots, byte.MaxValue);
    }
}
