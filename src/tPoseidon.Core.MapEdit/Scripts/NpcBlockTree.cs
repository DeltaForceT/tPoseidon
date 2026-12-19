namespace tPoseidon.Core.MapEdit.Scripts;

public enum BlockKind
{
    Say,
    Next,
    Menu,
    Condition,
    GiveMoney,
    TakeMoney,
    GiveMyShopCash,
    TakeMyShopCash,
    GiveExp,
    GiveTm,
    GiveItem,
    TakeItem,
    Quest,
    SetQuestState,
    SetVariable,
    Warp,
    Tell,
    OpenFunction,
    OpenShop,
    Close,
    End,
    Fallback,
}

public static class NpcBlockKinds
{
    public static readonly IReadOnlyList<BlockKind> Palette =
    [
        BlockKind.Say,
        BlockKind.Next,
        BlockKind.Menu,
        BlockKind.Condition,
        BlockKind.GiveMoney,
        BlockKind.GiveExp,
        BlockKind.GiveTm,
        BlockKind.GiveItem,
        BlockKind.TakeMoney,
        BlockKind.GiveMyShopCash,
        BlockKind.TakeMyShopCash,
        BlockKind.TakeItem,
        BlockKind.SetQuestState,
        BlockKind.SetVariable,
        BlockKind.OpenShop,
        BlockKind.OpenFunction,
        BlockKind.Warp,
        BlockKind.Tell,
        BlockKind.Close,
        BlockKind.End,
        BlockKind.Fallback,
    ];

    public static NpcBlock Create(BlockKind kind) => kind switch
    {
        BlockKind.Say => new SayBlock(string.Empty),
        BlockKind.Next => new NextBlock(),
        BlockKind.Menu => new MenuBlock([new MenuOptionBlock("Option", null, [])]),
        BlockKind.Condition => new IfBlock(new NpcCondition(ConditionKind.Level, string.Empty, ">=", 1), [], []),
        BlockKind.GiveMoney => new GiveMoneyBlock(1000),
        BlockKind.TakeMoney => new TakeMoneyBlock(1000),
        BlockKind.GiveMyShopCash => new GiveMyShopCashBlock(100),
        BlockKind.TakeMyShopCash => new TakeMyShopCashBlock(100),
        BlockKind.GiveExp => new GiveExpBlock(1000),
        BlockKind.GiveTm => new GiveTmBlock(1000),
        BlockKind.GiveItem => new GiveItemBlock(1, 1),
        BlockKind.TakeItem => new TakeItemBlock(1, 1),
        BlockKind.Quest => new QuestBlock(string.Empty),
        BlockKind.SetQuestState => new SetQuestStateBlock("quest", 1),
        BlockKind.SetVariable => new SetVariableBlock(tPoseidon.Core.Game.Scripting.Lang.VariableScope.Character, "value", 1),
        BlockKind.Warp => new WarpBlock(1, 100, 100),
        BlockKind.Tell => new TellBlock(string.Empty),
        BlockKind.OpenFunction => new OpenFunctionBlock(17, null),
        BlockKind.OpenShop => new OpenShopBlock(1),
        BlockKind.Close => new CloseBlock(),
        BlockKind.End => new EndBlock(),
        _ => new FallbackBlock(),
    };

    public static BlockKind KindOf(NpcBlock block) => block switch
    {
        SayBlock => BlockKind.Say,
        NextBlock => BlockKind.Next,
        MenuBlock => BlockKind.Menu,
        IfBlock => BlockKind.Condition,
        GiveMoneyBlock => BlockKind.GiveMoney,
        TakeMoneyBlock => BlockKind.TakeMoney,
        GiveMyShopCashBlock => BlockKind.GiveMyShopCash,
        TakeMyShopCashBlock => BlockKind.TakeMyShopCash,
        GiveExpBlock => BlockKind.GiveExp,
        GiveTmBlock => BlockKind.GiveTm,
        GiveItemBlock => BlockKind.GiveItem,
        TakeItemBlock => BlockKind.TakeItem,
        QuestBlock => BlockKind.Quest,
        SetQuestStateBlock => BlockKind.SetQuestState,
        SetVariableBlock => BlockKind.SetVariable,
        WarpBlock => BlockKind.Warp,
        TellBlock => BlockKind.Tell,
        OpenFunctionBlock => BlockKind.OpenFunction,
        OpenShopBlock => BlockKind.OpenShop,
        CloseBlock => BlockKind.Close,
        EndBlock => BlockKind.End,
        FallbackBlock => BlockKind.Fallback,
        _ => throw new ArgumentException("Unknown block " + block.GetType().Name, nameof(block)),
    };

    public static int SlotCount(NpcBlock block) => block switch
    {
        MenuBlock menu => menu.Options.Count,
        IfBlock => 2,
        _ => 0,
    };
}

public static class NpcBlockTree
{
    public static readonly IReadOnlyList<int> Root = [];

    public static IReadOnlyList<NpcBlock> ListAt(IReadOnlyList<NpcBlock> body, IReadOnlyList<int> listPath)
    {
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(listPath);
        var list = body;
        for (var i = 0; i + 1 < listPath.Count; i += 2)
        {
            list = Slot(list[listPath[i]], listPath[i + 1]);
        }

        return list;
    }

    public static IReadOnlyList<NpcBlock> Insert(IReadOnlyList<NpcBlock> body, IReadOnlyList<int> listPath, int index, NpcBlock block) =>
        Update(body, listPath, 0, list =>
        {
            var copy = list.ToList();
            copy.Insert(Math.Clamp(index, 0, copy.Count), block);
            return copy;
        });

    public static IReadOnlyList<NpcBlock> Remove(IReadOnlyList<NpcBlock> body, IReadOnlyList<int> listPath, int index) =>
        Update(body, listPath, 0, list =>
        {
            var copy = list.ToList();
            if (index >= 0 && index < copy.Count) copy.RemoveAt(index);
            return copy;
        });

    public static IReadOnlyList<NpcBlock> Replace(IReadOnlyList<NpcBlock> body, IReadOnlyList<int> listPath, int index, NpcBlock block) =>
        Update(body, listPath, 0, list =>
        {
            var copy = list.ToList();
            if (index >= 0 && index < copy.Count) copy[index] = block;
            return copy;
        });

    public static bool CanMove(IReadOnlyList<int> fromList, int fromIndex, IReadOnlyList<int> toList)
    {
        if (toList.Count <= fromList.Count) return true;
        for (var i = 0; i < fromList.Count; i++)
        {
            if (toList[i] != fromList[i]) return true;
        }

        return toList[fromList.Count] != fromIndex;
    }

    public static IReadOnlyList<NpcBlock> Move(IReadOnlyList<NpcBlock> body, IReadOnlyList<int> fromList, int fromIndex, IReadOnlyList<int> toList, int toIndex)
    {
        ArgumentNullException.ThrowIfNull(body);
        if (!CanMove(fromList, fromIndex, toList)) return body;
        var moving = ListAt(body, fromList)[fromIndex];
        var target = toList.ToArray();
        var index = toIndex;
        var sameList = fromList.SequenceEqual(toList);
        if (sameList && fromIndex < index) index--;
        if (!sameList && target.Length > fromList.Count && StartsWith(target, fromList) && target[fromList.Count] > fromIndex) target[fromList.Count]--;
        var without = Remove(body, fromList, fromIndex);
        return Insert(without, target, index, moving);
    }

    public static IReadOnlyList<NpcBlock> MoveBy(IReadOnlyList<NpcBlock> body, IReadOnlyList<int> listPath, int index, int delta)
    {
        var list = ListAt(body, listPath);
        var target = index + delta;
        if (target < 0 || target >= list.Count) return body;
        return Move(body, listPath, index, listPath, delta > 0 ? target + 1 : target);
    }

    private static bool StartsWith(int[] path, IReadOnlyList<int> prefix)
    {
        for (var i = 0; i < prefix.Count; i++)
        {
            if (path[i] != prefix[i]) return false;
        }

        return true;
    }

    private static IReadOnlyList<NpcBlock> Slot(NpcBlock block, int slot) => block switch
    {
        MenuBlock menu => menu.Options[slot].Body,
        IfBlock branch => slot == 0 ? branch.Then : branch.Else,
        _ => throw new ArgumentException("This block has no inner list", nameof(block)),
    };

    private static NpcBlock WithSlot(NpcBlock block, int slot, IReadOnlyList<NpcBlock> inner) => block switch
    {
        MenuBlock menu => new MenuBlock(menu.Options.Select((option, i) => i == slot ? option with { Body = inner } : option).ToList()),
        IfBlock branch => slot == 0 ? branch with { Then = inner } : branch with { Else = inner },
        _ => throw new ArgumentException("This block has no inner list", nameof(block)),
    };

    private static IReadOnlyList<NpcBlock> Update(IReadOnlyList<NpcBlock> list, IReadOnlyList<int> listPath, int depth, Func<IReadOnlyList<NpcBlock>, IReadOnlyList<NpcBlock>> change)
    {
        if (depth >= listPath.Count) return change(list);
        var index = listPath[depth];
        var slot = listPath[depth + 1];
        var block = list[index];
        var updated = WithSlot(block, slot, Update(Slot(block, slot), listPath, depth + 2, change));
        var copy = list.ToList();
        copy[index] = updated;
        return copy;
    }
}
