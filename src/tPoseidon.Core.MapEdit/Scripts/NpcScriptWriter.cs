using System.Globalization;
using System.Text;
using tPoseidon.Core.Game.Scripting.Lang;

namespace tPoseidon.Core.MapEdit.Scripts;

public static class NpcScriptWriter
{
    private const string Indent = "    ";

    private static readonly string[] FacingNames = ["north", "northeast", "east", "southeast", "south", "southwest", "west", "northwest"];

    public static string Write(NpcScriptDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var text = new StringBuilder();
        text.Append(Header(document.Target)).Append(" {\n");
        WriteBlocks(text, document.Body, 1);
        text.Append("}\n");
        return text.ToString();
    }

    public static string WriteBody(IReadOnlyList<NpcBlock> body)
    {
        ArgumentNullException.ThrowIfNull(body);
        var text = new StringBuilder();
        WriteBlocks(text, body, 0);
        return text.ToString();
    }

    public static string Quote(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var text = new StringBuilder(value.Length + 2).Append('"');
        foreach (var c in value)
        {
            switch (c)
            {
                case '"':
                    text.Append("\\\"");
                    break;
                case '\\':
                    text.Append("\\\\");
                    break;
                case '\n':
                    text.Append("\\n");
                    break;
                case '\t':
                    text.Append("\\t");
                    break;
                case '\r':
                    break;
                default:
                    text.Append(c);
                    break;
            }
        }

        return text.Append('"').ToString();
    }

    public static string Condition(NpcCondition condition)
    {
        ArgumentNullException.ThrowIfNull(condition);
        var number = condition.Value.ToString(CultureInfo.InvariantCulture);
        return condition.Kind switch
        {
            ConditionKind.Level => $"level() {condition.Op} {number}",
            ConditionKind.TechniqueLevel => $"tmlevel() {condition.Op} {number}",
            ConditionKind.JobTier => $"job() {condition.Op} {number}",
            ConditionKind.Money => $"money() {condition.Op} {number}",
            ConditionKind.ItemCount => $"countitem({condition.Subject}) {condition.Op} {number}",
            ConditionKind.QuestState => $"queststate({Quote(condition.Subject)}) {condition.Op} {number}",
            ConditionKind.QuestDone => (condition.Value == 0 ? "!" : string.Empty) + $"questdone({condition.Subject})",
            ConditionKind.QuestActive => (condition.Value == 0 ? "!" : string.Empty) + $"questactive({condition.Subject})",
            _ => $"{condition.Subject} {condition.Op} {number}",
        };
    }

    public static string Speech(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var pieces = new List<string>();
        var rest = text;
        while (rest.Length > 0)
        {
            var next = -1;
            string? function = null;
            var length = 0;
            foreach (var (token, name) in NpcPlaceholders.All)
            {
                var found = rest.IndexOf(token, StringComparison.Ordinal);
                if (found < 0 || (next >= 0 && found >= next)) continue;
                next = found;
                function = name;
                length = token.Length;
            }

            if (next < 0)
            {
                pieces.Add(Quote(rest));
                break;
            }

            if (next > 0) pieces.Add(Quote(rest[..next]));
            pieces.Add(function + "()");
            rest = rest[(next + length)..];
        }

        if (pieces.Count == 0) return Quote(string.Empty);
        if (pieces[0].EndsWith("()", StringComparison.Ordinal)) pieces.Insert(0, Quote(string.Empty));
        return string.Join(" + ", pieces);
    }

    private static string Header(NpcScriptTarget target)
    {
        if (target.IsOverride)
        {
            var text = new StringBuilder("override npc ").Append(target.Type.ToString(CultureInfo.InvariantCulture));
            if (target.Map is int map) text.Append(" map ").Append(map.ToString(CultureInfo.InvariantCulture));
            if (target.X is int x && target.Y is int y) text.Append(" at ").Append(x.ToString(CultureInfo.InvariantCulture)).Append(", ").Append(y.ToString(CultureInfo.InvariantCulture));
            return text.ToString();
        }

        var npc = new StringBuilder("npc ").Append(Quote(target.Name))
            .Append(" sprite ").Append(target.Type.ToString(CultureInfo.InvariantCulture))
            .Append(" map ").Append((target.Map ?? 0).ToString(CultureInfo.InvariantCulture))
            .Append(" at ").Append((target.X ?? 0).ToString(CultureInfo.InvariantCulture)).Append(", ").Append((target.Y ?? 0).ToString(CultureInfo.InvariantCulture));
        var index = target.Facing % 45 == 0 ? target.Facing / 45 : -1;
        npc.Append(" face ").Append(index is >= 0 and < 8 ? FacingNames[index] : target.Facing.ToString(CultureInfo.InvariantCulture));
        return npc.ToString();
    }

    private static void WriteBlocks(StringBuilder text, IReadOnlyList<NpcBlock> blocks, int depth)
    {
        foreach (var block in blocks) WriteBlock(text, block, depth);
    }

    private static void Line(StringBuilder text, int depth, string line)
    {
        for (var i = 0; i < depth; i++) text.Append(Indent);
        text.Append(line).Append('\n');
    }

    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);

    private static void WriteBlock(StringBuilder text, NpcBlock block, int depth)
    {
        switch (block)
        {
            case SayBlock say:
                Line(text, depth, $"mes {Speech(say.Text)};");
                break;
            case NextBlock:
                Line(text, depth, "next;");
                break;
            case CloseBlock:
                Line(text, depth, "close;");
                break;
            case EndBlock:
                Line(text, depth, "end;");
                break;
            case FallbackBlock:
                Line(text, depth, "fallback;");
                break;
            case MenuBlock menu:
                Line(text, depth, "menu {");
                foreach (var option in menu.Options)
                {
                    var condition = option.Condition is { } c ? $" if ({Condition(c)})" : string.Empty;
                    Line(text, depth + 1, $"{Quote(option.Label)}{condition} {{");
                    WriteBlocks(text, option.Body, depth + 2);
                    Line(text, depth + 1, "}");
                }

                Line(text, depth, "}");
                break;
            case IfBlock branch:
                WriteIf(text, branch, depth, "if");
                break;
            case GiveMoneyBlock give:
                Line(text, depth, $"givemoney({Number(give.Amount)});");
                break;
            case TakeMoneyBlock take:
                Line(text, depth, $"takemoney({Number(take.Amount)});");
                break;
            case GiveMyShopCashBlock cash:
                Line(text, depth, $"givemyshopcash({Number(cash.Amount)});");
                break;
            case TakeMyShopCashBlock cash:
                Line(text, depth, $"takemyshopcash({Number(cash.Amount)});");
                break;
            case GiveExpBlock exp:
                Line(text, depth, $"giveexp({Number(exp.Amount)});");
                break;
            case GiveTmBlock tm:
                Line(text, depth, $"givetm({Number(tm.Amount)});");
                break;
            case GiveItemBlock item:
                Line(text, depth, $"giveitem({Number(item.ItemId)}, {Number(item.Count)});");
                break;
            case TakeItemBlock item:
                Line(text, depth, $"takeitem({Number(item.ItemId)}, {Number(item.Count)});");
                break;
            case QuestBlock questCall:
                Line(text, depth, $"{Quests.QuestDefinition.FunctionPrefix}{questCall.QuestId}();");
                break;
            case SetQuestStateBlock quest:
                Line(text, depth, $"setqueststate({Quote(quest.Quest)}, {Number(quest.State)});");
                break;
            case SetVariableBlock variable:
                Line(text, depth, $"{ScopeWord(variable.Scope)}.{variable.Name} = {Number(variable.Value)};");
                break;
            case WarpBlock warp:
                Line(text, depth, $"warp({Number(warp.Map)}, {Number(warp.X)}, {Number(warp.Y)});");
                break;
            case TellBlock tell:
                Line(text, depth, $"tell({Quote(tell.Text)});");
                break;
            case OpenFunctionBlock function:
                Line(text, depth, function.Table is null ? $"npcfunc({function.Function});" : $"npcfunc({function.Function}, {Quote(function.Table)});");
                break;
            case OpenShopBlock shop:
                Line(text, depth, $"openshop({Number(shop.NpcType)});");
                break;
            default:
                throw new ArgumentException("Unknown block " + block.GetType().Name, nameof(block));
        }
    }

    private static void WriteIf(StringBuilder text, IfBlock branch, int depth, string word)
    {
        Line(text, depth, $"{word} ({Condition(branch.Condition)}) {{");
        WriteBlocks(text, branch.Then, depth + 1);
        if (branch.Else.Count == 0)
        {
            Line(text, depth, "}");
            return;
        }

        if (branch.Else.Count == 1 && branch.Else[0] is IfBlock chained)
        {
            var inner = new StringBuilder();
            WriteIf(inner, chained, depth, "} else if");
            text.Append(inner);
            return;
        }

        Line(text, depth, "} else {");
        WriteBlocks(text, branch.Else, depth + 1);
        Line(text, depth, "}");
    }

    public static string ScopeWord(VariableScope scope) => scope switch
    {
        VariableScope.Account => "account",
        VariableScope.Server => "server",
        _ => "char",
    };
}
