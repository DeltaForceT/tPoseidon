using tPoseidon.Core.Game.Scripting.Lang;

namespace tPoseidon.Core.MapEdit.Scripts;

public abstract record NpcBlock;

public sealed record SayBlock(string Text) : NpcBlock;

public sealed record NextBlock : NpcBlock;

public sealed record CloseBlock : NpcBlock;

public sealed record EndBlock : NpcBlock;

public sealed record FallbackBlock : NpcBlock;

public sealed record MenuOptionBlock(string Label, NpcCondition? Condition, IReadOnlyList<NpcBlock> Body);

public sealed record MenuBlock(IReadOnlyList<MenuOptionBlock> Options) : NpcBlock;

public sealed record IfBlock(NpcCondition Condition, IReadOnlyList<NpcBlock> Then, IReadOnlyList<NpcBlock> Else) : NpcBlock;

public sealed record GiveMoneyBlock(long Amount) : NpcBlock;

public sealed record TakeMoneyBlock(long Amount) : NpcBlock;

public sealed record GiveMyShopCashBlock(long Amount) : NpcBlock;

public sealed record TakeMyShopCashBlock(long Amount) : NpcBlock;

public sealed record GiveExpBlock(long Amount) : NpcBlock;

public sealed record GiveTmBlock(long Amount) : NpcBlock;

public sealed record GiveItemBlock(long ItemId, long Count) : NpcBlock;

public sealed record TakeItemBlock(long ItemId, long Count) : NpcBlock;

public sealed record QuestBlock(string QuestId) : NpcBlock;

public sealed record SetQuestStateBlock(string Quest, long State) : NpcBlock;

public sealed record SetVariableBlock(VariableScope Scope, string Name, long Value) : NpcBlock;

public sealed record WarpBlock(long Map, long X, long Y) : NpcBlock;

public sealed record TellBlock(string Text) : NpcBlock;

public sealed record OpenFunctionBlock(int Function, string? Table) : NpcBlock;

public sealed record OpenShopBlock(long NpcType) : NpcBlock;

public enum ConditionKind
{
    Level,
    TechniqueLevel,
    JobTier,
    Money,
    ItemCount,
    QuestState,
    QuestDone,
    QuestActive,
    Variable,
}

public sealed record NpcCondition(ConditionKind Kind, string Subject, string Op, long Value)
{
    public static readonly IReadOnlyList<string> Comparisons = ["==", "!=", "<", "<=", ">", ">="];

    public bool IsFlag => Kind is ConditionKind.QuestDone or ConditionKind.QuestActive;
}

public sealed record NpcScriptTarget(string Name, int Type, int? Map, int? X, int? Y, int Facing)
{
    public bool IsOverride => Name.Length == 0;

    public static NpcScriptTarget Override(int type, int? map, int? x, int? y) => new(string.Empty, type, map, x, y, 180);
}

public sealed record NpcScriptDocument(NpcScriptTarget Target, IReadOnlyList<NpcBlock> Body);

public static class NpcPlaceholders
{
    public const string Name = "{name}";
    public const string Level = "{level}";
    public const string Money = "{money}";

    public static readonly IReadOnlyList<(string Token, string Function)> All =
    [
        (Name, "name"),
        (Level, "level"),
        (Money, "money"),
    ];
}
