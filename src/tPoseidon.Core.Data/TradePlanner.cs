namespace tPoseidon.Core.Data;

public static class TradePlanner
{
    public static TradePlan Plan(TradeOffer first, TradeOffer second, int bagCapacity, byte logType, IItemStore items)
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);
        ArgumentNullException.ThrowIfNull(items);
        if (first.Slots.Select(slot => slot.ItemUid).Distinct().Count() != first.Slots.Count
            || second.Slots.Select(slot => slot.ItemUid).Distinct().Count() != second.Slots.Count)
        {
            return new TradePlan(TradeRules.DuplicateItem, null);
        }
        if (first.Money > first.OwnMoney || second.Money > second.OwnMoney
            || !TradeRules.MoneySettles(first.OwnMoney, first.Money, second.Money) || !TradeRules.MoneySettles(second.OwnMoney, second.Money, first.Money))
        {
            return new TradePlan(TradeRules.MoneyOutOfRange, null);
        }
        var firstSide = new Side(first.CharacterId, items);
        var secondSide = new Side(second.CharacterId, items);
        foreach (var slot in first.Slots)
        {
            if (!Give(firstSide, secondSide, slot)) return new TradePlan(TradeRules.ItemMismatch, null);
        }
        foreach (var slot in second.Slots)
        {
            if (!Give(secondSide, firstSide, slot)) return new TradePlan(TradeRules.ItemMismatch, null);
        }
        if (firstSide.RowCount > bagCapacity || secondSide.RowCount > bagCapacity) return new TradePlan(TradeRules.BagFull, null);
        if (firstSide.Ops.Count > TradeRules.MaxOpsPerList || secondSide.Ops.Count > TradeRules.MaxOpsPerList) return new TradePlan(TradeRules.ItemMismatch, null);
        var firstSettled = (uint)(first.OwnMoney - first.Money + second.Money);
        var secondSettled = (uint)(second.OwnMoney - second.Money + first.Money);
        return new TradePlan(TradeRules.Ok, new TradeApply(
            logType,
            first.CharacterId,
            second.CharacterId,
            new TradeMoney(checked((uint)first.OwnMoney), firstSettled),
            new TradeMoney(checked((uint)second.OwnMoney), secondSettled),
            firstSide.Ops,
            secondSide.Ops));
    }

    private static bool Give(Side giver, Side receiver, TradeSlot slot)
    {
        if (slot.Count == 0) return false;
        if (!giver.Bag.TryGetValue(slot.ItemUid, out var held) || held.Gone) return false;
        if (held.ItemClass is < TradeRules.CommonClass or > TradeRules.LastTradableClass) return false;
        var common = held.ItemClass == TradeRules.CommonClass;
        if (held.ItemIndex != slot.ItemIndex || (common ? slot.Count > held.Stack : slot.Count != 1)) return false;
        if (common && slot.Count < held.Stack)
        {
            held.Stack -= slot.Count;
            giver.Ops.Add(new TradeOp(TradeOpKind.Update, held.ItemClass, held.ItemIndex, held.ItemUid, (ushort)held.Stack, ItemSlot: held.ItemSlot));
            receiver.Receive(held, slot.Count, newRow: receiver.FindStack(held.ItemIndex) is null);
            return true;
        }
        if (common && receiver.FindStack(held.ItemIndex) is not null)
        {
            held.Gone = true;
            giver.RowCount--;
            giver.Ops.Add(Removed(held, slot.Count));
            receiver.Receive(held, slot.Count, newRow: false);
            return true;
        }
        held.Gone = true;
        giver.RowCount--;
        giver.Ops.Add(Removed(held, slot.Count));
        receiver.RowCount++;
        receiver.Ops.Add(new TradeOp(TradeOpKind.Insert, held.ItemClass, held.ItemIndex, held.ItemUid, slot.Count, held.RefineType, held.RefineLevel, held.RefineState, held.ItemSlot));
        receiver.Bag[held.ItemUid] = held with { Gone = false, OpIndex = receiver.Ops.Count - 1, Stack = slot.Count, Position = receiver.NextPosition() };
        return true;
    }

    private static TradeOp Removed(Work held, ushort count) =>
        new(TradeOpKind.Delete, held.ItemClass, held.ItemIndex, held.ItemUid, count, held.RefineType, held.RefineLevel, held.RefineState, held.ItemSlot);

    private sealed record Work
    {
        public required ulong ItemUid { get; init; }
        public required int ItemIndex { get; init; }
        public required byte ItemClass { get; init; }
        public required int Stack { get; set; }
        public required int Position { get; init; }
        public required byte ItemSlot { get; init; }
        public required byte RefineType { get; init; }
        public required byte RefineLevel { get; init; }
        public required byte RefineState { get; init; }
        public bool Gone { get; set; }
        public int OpIndex { get; init; } = -1;
    }

    private sealed class Side
    {
        public Side(ulong characterId, IItemStore items)
        {
            CharacterId = characterId;
            foreach (var item in items.GetForCharacterBySlotKind(characterId, SlotKind.Inventory))
            {
                Bag[item.ItemUid] = new Work
                {
                    ItemUid = item.ItemUid,
                    ItemIndex = item.ItemIndex,
                    ItemClass = item.ItemClass,
                    Stack = item.Stack,
                    Position = item.SlotPosition,
                    ItemSlot = item.ItemSlot,
                    RefineType = (byte)item.RefineType,
                    RefineLevel = item.RefineLevel,
                    RefineState = item.RefineState,
                };
            }
            RowCount = Bag.Count + items.GetForCharacterBySlotKind(characterId, SlotKind.Equipment).Count;
        }

        public ulong CharacterId { get; }

        public Dictionary<ulong, Work> Bag { get; } = new();

        public List<TradeOp> Ops { get; } = [];

        public int RowCount { get; set; }

        public int NextPosition() => Bag.Count == 0 ? 0 : Bag.Values.Max(work => work.Position) + 1;

        public Work? FindStack(int itemIndex) => Bag.Values
            .Where(work => !work.Gone && work.ItemClass == TradeRules.CommonClass && work.ItemIndex == itemIndex)
            .OrderBy(work => work.Position)
            .FirstOrDefault();

        public void Receive(Work from, ushort count, bool newRow)
        {
            if (newRow)
            {
                RowCount++;
                Ops.Add(new TradeOp(TradeOpKind.Insert, TradeRules.CommonClass, from.ItemIndex, 0, count));
                var uid = NewUid();
                Bag[uid] = new Work
                {
                    ItemUid = uid,
                    ItemIndex = from.ItemIndex,
                    ItemClass = TradeRules.CommonClass,
                    Stack = count,
                    Position = NextPosition(),
                    ItemSlot = 0,
                    RefineType = 0,
                    RefineLevel = 0,
                    RefineState = 0,
                    OpIndex = Ops.Count - 1,
                };
                return;
            }
            var target = FindStack(from.ItemIndex)!;
            target.Stack += count;
            var op = target.OpIndex >= 0
                ? Ops[target.OpIndex] with { Count = (ushort)target.Stack }
                : new TradeOp(TradeOpKind.Update, TradeRules.CommonClass, target.ItemIndex, target.ItemUid, (ushort)target.Stack);
            if (target.OpIndex >= 0)
            {
                Ops[target.OpIndex] = op;
            }
            else
            {
                Ops.Add(op);
                Bag[target.ItemUid] = target with { OpIndex = Ops.Count - 1 };
            }
        }

        private ulong _virtualUid = ulong.MaxValue;

        private ulong NewUid() => _virtualUid--;
    }
}
