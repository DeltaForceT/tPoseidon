using tPoseidon.Core.Game.Scripting.Lang;

namespace tPoseidon.Core.MapEdit.Scripts;

public enum NpcScriptReadFailure
{
    None,
    Syntax,
    NoDeclaration,
    ManyDeclarations,
    OtherDeclaration,
    Statement,
    Expression,
    Condition,
}

public sealed record NpcScriptReadResult(NpcScriptDocument? Document, NpcScriptReadFailure Failure, int Line, int Column, string Detail)
{
    public bool InBlockSet => Document is not null;
}

public static class NpcScriptReader
{
    public static NpcScriptReadResult Read(string source)
    {
        ArgumentNullException.ThrowIfNull(source);
        ScriptFileAst ast;
        try
        {
            ast = Parser.Parse(source);
        }
        catch (ScriptSyntaxException exception)
        {
            return Fail(NpcScriptReadFailure.Syntax, exception.Line, exception.Column, exception.Message);
        }

        if (ast.Declarations.Count == 0) return Fail(NpcScriptReadFailure.NoDeclaration, 1, 1, string.Empty);
        if (ast.Declarations.Count > 1) return Fail(NpcScriptReadFailure.ManyDeclarations, ast.Declarations[1].Line, ast.Declarations[1].Column, string.Empty);
        try
        {
            switch (ast.Declarations[0])
            {
                case OverrideDeclaration over:
                    return new NpcScriptReadResult(new NpcScriptDocument(NpcScriptTarget.Override(over.Sprite, over.Map, over.X, over.Y), Blocks(over.Body)), NpcScriptReadFailure.None, 0, 0, string.Empty);
                case NpcDeclaration npc:
                    return new NpcScriptReadResult(new NpcScriptDocument(new NpcScriptTarget(npc.Name, npc.Sprite, npc.Map, npc.X, npc.Y, npc.Facing), Blocks(npc.Body)), NpcScriptReadFailure.None, 0, 0, string.Empty);
                default:
                    return Fail(NpcScriptReadFailure.OtherDeclaration, ast.Declarations[0].Line, ast.Declarations[0].Column, string.Empty);
            }
        }
        catch (OutsideBlocksException exception)
        {
            return Fail(exception.Failure, exception.Line, exception.Column, exception.Message);
        }
    }

    private static NpcScriptReadResult Fail(NpcScriptReadFailure failure, int line, int column, string detail) => new(null, failure, line, column, detail);

    private sealed class OutsideBlocksException(NpcScriptReadFailure failure, Node at, string detail) : Exception(detail)
    {
        public NpcScriptReadFailure Failure { get; } = failure;

        public int Line { get; } = at.Line;

        public int Column { get; } = at.Column;
    }

    private static List<NpcBlock> Blocks(IReadOnlyList<Statement> statements)
    {
        var blocks = new List<NpcBlock>(statements.Count);
        foreach (var statement in statements) blocks.Add(Block(statement));
        return blocks;
    }

    private static NpcBlock Block(Statement statement)
    {
        switch (statement)
        {
            case MesStatement mes:
                return new SayBlock(Speech(mes.Text));
            case NextStatement:
                return new NextBlock();
            case CloseStatement:
                return new CloseBlock();
            case EndStatement:
                return new EndBlock();
            case FallbackStatement:
                return new FallbackBlock();
            case MenuStatement menu:
                return new MenuBlock(menu.Options.Select(Option).ToList());
            case IfStatement branch:
                return new IfBlock(Condition(branch.Condition), Blocks(branch.Then), branch.Else is null ? [] : Blocks(branch.Else));
            case AssignStatement { Operator: "=", Target: ScopedReference target, Value: NumberLiteral value }:
                return new SetVariableBlock(target.Scope, target.Name, value.Value);
            case ExpressionStatement { Value: CallExpression call }:
                return Call(call);
            default:
                throw new OutsideBlocksException(NpcScriptReadFailure.Statement, statement, statement.GetType().Name);
        }
    }

    private static MenuOptionBlock Option(MenuOption option)
    {
        if (option.Label is not TextLiteral label) throw new OutsideBlocksException(NpcScriptReadFailure.Expression, option.Label, "menu label");
        return new MenuOptionBlock(label.Value, option.Condition is null ? null : Condition(option.Condition), Blocks(option.Body));
    }

    private static NpcBlock Call(CallExpression call)
    {
        var args = call.Arguments;
        switch (call.Name)
        {
            case "givemoney" when args.Count == 1:
                return new GiveMoneyBlock(Number(args[0]));
            case "takemoney" when args.Count == 1:
                return new TakeMoneyBlock(Number(args[0]));
            case "givemyshopcash" when args.Count == 1:
                return new GiveMyShopCashBlock(Number(args[0]));
            case "takemyshopcash" when args.Count == 1:
                return new TakeMyShopCashBlock(Number(args[0]));
            case "giveexp" when args.Count == 1:
                return new GiveExpBlock(Number(args[0]));
            case "givetm" when args.Count == 1:
                return new GiveTmBlock(Number(args[0]));
            case "giveitem" when args.Count is 1 or 2:
                return new GiveItemBlock(Number(args[0]), args.Count == 2 ? Number(args[1]) : 1);
            case "takeitem" when args.Count is 1 or 2:
                return new TakeItemBlock(Number(args[0]), args.Count == 2 ? Number(args[1]) : 1);
            case "setqueststate" when args.Count == 2:
                return new SetQuestStateBlock(Text(args[0]), Number(args[1]));
            case "warp" when args.Count == 3:
                return new WarpBlock(Number(args[0]), Number(args[1]), Number(args[2]));
            case "tell" when args.Count == 1:
                return new TellBlock(Text(args[0]));
            case "npcfunc" when args.Count == 1:
                return new OpenFunctionBlock(checked((int)Number(args[0])), null);
            case "npcfunc" when args.Count == 2:
                return new OpenFunctionBlock(checked((int)Number(args[0])), Text(args[1]));
            case "openshop" when args.Count == 1:
                return new OpenShopBlock(Number(args[0]));
            case var name when args.Count == 0 && name.StartsWith(Quests.QuestDefinition.FunctionPrefix, StringComparison.Ordinal) && Quests.QuestDefinition.IsValidId(name[Quests.QuestDefinition.FunctionPrefix.Length..]):
                return new QuestBlock(name[Quests.QuestDefinition.FunctionPrefix.Length..]);
            default:
                throw new OutsideBlocksException(NpcScriptReadFailure.Statement, call, call.Name);
        }
    }

    private static long Number(Expression expression) =>
        expression is NumberLiteral number ? number.Value : throw new OutsideBlocksException(NpcScriptReadFailure.Expression, expression, "number");

    private static string Text(Expression expression) =>
        expression is TextLiteral text ? text.Value : throw new OutsideBlocksException(NpcScriptReadFailure.Expression, expression, "text");

    private static string Speech(Expression expression)
    {
        var parts = new List<string>();
        Flatten(expression, parts, first: true);
        return string.Concat(parts);
    }

    private static void Flatten(Expression expression, List<string> parts, bool first)
    {
        switch (expression)
        {
            case BinaryExpression { Operator: "+" } join:
                Flatten(join.Left, parts, first);
                Flatten(join.Right, parts, first: false);
                break;
            case TextLiteral literal:
                foreach (var (token, _) in NpcPlaceholders.All)
                {
                    if (literal.Value.Contains(token, StringComparison.Ordinal)) throw new OutsideBlocksException(NpcScriptReadFailure.Expression, literal, "placeholder text");
                }

                parts.Add(literal.Value);
                break;
            case CallExpression { Arguments.Count: 0 } call when NpcPlaceholders.All.Any(entry => entry.Function == call.Name):
                if (first && call.Name != "name") throw new OutsideBlocksException(NpcScriptReadFailure.Expression, call, call.Name);
                parts.Add(NpcPlaceholders.All.First(entry => entry.Function == call.Name).Token);
                break;
            default:
                throw new OutsideBlocksException(NpcScriptReadFailure.Expression, expression, "speech");
        }
    }

    private static NpcCondition Condition(Expression expression)
    {
        switch (expression)
        {
            case UnaryExpression { Operator: "!", Operand: CallExpression { Arguments.Count: 1 } negated } when Flag(negated, 0) is { } flag:
                return flag;
            case CallExpression { Arguments.Count: 1 } call when Flag(call, 1) is { } flag:
                return flag;
            case BinaryExpression compare when NpcCondition.Comparisons.Contains(compare.Operator) && compare.Right is NumberLiteral value:
                return Comparison(compare, value.Value);
            default:
                throw new OutsideBlocksException(NpcScriptReadFailure.Condition, expression, "condition");
        }
    }

    private static NpcCondition? Flag(CallExpression call, long value)
    {
        if (call.Arguments[0] is not NumberLiteral id) return null;
        var kind = call.Name switch
        {
            "questdone" => ConditionKind.QuestDone,
            "questactive" => ConditionKind.QuestActive,
            _ => (ConditionKind?)null,
        };
        return kind is { } known ? new NpcCondition(known, id.Value.ToString(System.Globalization.CultureInfo.InvariantCulture), "==", value) : null;
    }

    private static NpcCondition Comparison(BinaryExpression compare, long value)
    {
        switch (compare.Left)
        {
            case CallExpression { Arguments.Count: 0 } call when call.Name == "level":
                return new NpcCondition(ConditionKind.Level, string.Empty, compare.Operator, value);
            case CallExpression { Arguments.Count: 0 } call when call.Name == "tmlevel":
                return new NpcCondition(ConditionKind.TechniqueLevel, string.Empty, compare.Operator, value);
            case CallExpression { Arguments.Count: 0 } call when call.Name == "job":
                return new NpcCondition(ConditionKind.JobTier, string.Empty, compare.Operator, value);
            case CallExpression { Arguments.Count: 0 } call when call.Name == "money":
                return new NpcCondition(ConditionKind.Money, string.Empty, compare.Operator, value);
            case CallExpression { Name: "countitem", Arguments.Count: 1 } call when call.Arguments[0] is NumberLiteral item:
                return new NpcCondition(ConditionKind.ItemCount, item.Value.ToString(System.Globalization.CultureInfo.InvariantCulture), compare.Operator, value);
            case CallExpression { Name: "queststate", Arguments.Count: 1 } call when call.Arguments[0] is TextLiteral quest:
                return new NpcCondition(ConditionKind.QuestState, quest.Value, compare.Operator, value);
            case ScopedReference variable:
                return new NpcCondition(ConditionKind.Variable, NpcScriptWriter.ScopeWord(variable.Scope) + "." + variable.Name, compare.Operator, value);
            default:
                throw new OutsideBlocksException(NpcScriptReadFailure.Condition, compare, "condition");
        }
    }
}
