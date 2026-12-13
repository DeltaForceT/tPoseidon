using System.Globalization;
using System.Text;
using tPoseidon.Core.MapEdit.Scripts;

namespace tPoseidon.Core.MapEdit.Quests;

public static class QuestScriptWriter
{
    private const string Indent = "    ";

    public static string Write(QuestDefinition quest)
    {
        ArgumentNullException.ThrowIfNull(quest);
        var text = new StringBuilder();
        WriteFunction(text, quest);
        foreach (var group in quest.Steps.SelectMany((step, index) => step.Kills.Select(kill => (Step: index + 1, Kill: kill))).GroupBy(entry => entry.Kill.MonsterId).OrderBy(group => group.Key))
        {
            text.Append('\n');
            WriteHook(text, quest, group.Key, group.OrderBy(entry => entry.Step).ToList());
        }

        return text.ToString();
    }

    public static string State(QuestDefinition quest) => $"queststate({NpcScriptWriter.Quote(quest.Id)})";

    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);

    private static void Line(StringBuilder text, int depth, string line)
    {
        for (var i = 0; i < depth; i++) text.Append(Indent);
        text.Append(line).Append('\n');
    }

    private static void Say(StringBuilder text, int depth, string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return;
        Line(text, depth, "mes " + NpcScriptWriter.Speech(value) + ";");
    }

    private static string Counter(QuestDefinition quest, int step, long monster) => "char." + QuestDefinition.CounterName(quest.Id, step, monster);

    private static void WriteHook(StringBuilder text, QuestDefinition quest, long monster, IReadOnlyList<(int Step, KillNeed Kill)> entries)
    {
        Line(text, 0, $"on kill {Number(monster)} {{");
        foreach (var (step, kill) in entries)
        {
            var counter = Counter(quest, step, monster);
            Line(text, 1, $"if ({State(quest)} == {Number(step)} && {counter} < {Number(kill.Count)}) {{");
            Line(text, 2, $"{counter} += 1;");
            Line(text, 1, "}");
        }

        Line(text, 0, "}");
    }

    private static void WriteFunction(StringBuilder text, QuestDefinition quest)
    {
        Line(text, 0, $"function {quest.FunctionName}() {{");
        Line(text, 1, $"let state = {State(quest)};");
        Line(text, 1, $"if (state == {Number(QuestDefinition.DoneState)}) {{");
        Say(text, 2, quest.DoneText);
        Line(text, 2, "close;");
        Line(text, 1, "}");
        Line(text, 1, "if (state == 0) {");
        WriteOffer(text, quest);
        Line(text, 1, "}");
        for (var i = 0; i < quest.Steps.Count; i++)
        {
            var step = i + 1;
            Line(text, 1, $"if (state == {Number(step)}) {{");
            WriteStep(text, quest, step);
            Line(text, 1, "}");
        }

        Line(text, 0, "}");
    }

    private static void WriteOffer(StringBuilder text, QuestDefinition quest)
    {
        if (quest.MinLevel > 0)
        {
            Line(text, 2, $"if (level() < {Number(quest.MinLevel)}) {{");
            Say(text, 3, quest.RequirementText);
            Line(text, 3, "close;");
            Line(text, 2, "}");
        }

        foreach (var prerequisite in quest.Prerequisites)
        {
            var condition = prerequisite.Kind == PrerequisiteKind.ScriptQuestDone
                ? $"queststate({NpcScriptWriter.Quote(prerequisite.Quest)}) != {Number(QuestDefinition.DoneState)}"
                : $"!questdone({prerequisite.Quest})";
            Line(text, 2, $"if ({condition}) {{");
            Say(text, 3, quest.RequirementText);
            Line(text, 3, "close;");
            Line(text, 2, "}");
        }

        Say(text, 2, quest.OfferText);
        Line(text, 2, "menu {");
        Line(text, 3, $"{NpcScriptWriter.Quote(quest.AcceptLabel)} {{");
        Line(text, 4, $"setqueststate({NpcScriptWriter.Quote(quest.Id)}, 1);");
        WriteResets(text, quest, 1, 4);
        Say(text, 4, quest.Steps[0].AssignText);
        Line(text, 4, "close;");
        Line(text, 3, "}");
        Line(text, 3, $"{NpcScriptWriter.Quote(quest.DeclineLabel)} {{");
        Line(text, 4, "end;");
        Line(text, 3, "}");
        Line(text, 2, "}");
    }

    private static void WriteResets(StringBuilder text, QuestDefinition quest, int step, int depth)
    {
        foreach (var kill in quest.Steps[step - 1].Kills) Line(text, depth, $"{Counter(quest, step, kill.MonsterId)} = 0;");
    }

    private static string Met(QuestDefinition quest, int step)
    {
        var parts = new List<string>();
        foreach (var kill in quest.Steps[step - 1].Kills) parts.Add($"{Counter(quest, step, kill.MonsterId)} >= {Number(kill.Count)}");
        foreach (var item in quest.Steps[step - 1].Items) parts.Add($"countitem({Number(item.ItemId)}) >= {Number(item.Count)}");
        return string.Join(" && ", parts);
    }

    private static void WriteStep(StringBuilder text, QuestDefinition quest, int step)
    {
        var current = quest.Steps[step - 1];
        var met = Met(quest, step);
        var depth = 2;
        if (met.Length > 0)
        {
            Line(text, depth, $"if (!({met})) {{");
            Say(text, depth + 1, current.ProgressText);
            foreach (var kill in current.Kills) Line(text, depth + 1, $"mes {NpcScriptWriter.Quote(kill.Label + ": ")} + {Counter(quest, step, kill.MonsterId)} + {NpcScriptWriter.Quote(" / " + Number(kill.Count))};");
            foreach (var item in current.Items) Line(text, depth + 1, $"mes {NpcScriptWriter.Quote(item.Label + ": ")} + countitem({Number(item.ItemId)}) + {NpcScriptWriter.Quote(" / " + Number(item.Count))};");
            Line(text, depth + 1, "close;");
            Line(text, depth, "}");
        }

        var last = step == quest.Steps.Count;
        if (last) WriteRewards(text, quest, depth);
        foreach (var item in current.Items) Line(text, depth, $"takeitem({Number(item.ItemId)}, {Number(item.Count)});");
        if (last)
        {
            if (quest.Rewards.Money > 0) Line(text, depth, $"givemoney({Number(quest.Rewards.Money)});");
            if (quest.Rewards.Exp > 0) Line(text, depth, $"giveexp({Number(quest.Rewards.Exp)});");
            if (quest.Rewards.TechniqueExp > 0) Line(text, depth, $"givetm({Number(quest.Rewards.TechniqueExp)});");
            Line(text, depth, $"setqueststate({NpcScriptWriter.Quote(quest.Id)}, {Number(QuestDefinition.DoneState)});");
            Say(text, depth, current.CompleteText);
            Say(text, depth, quest.ThanksText);
            Line(text, depth, "close;");
            return;
        }

        Line(text, depth, $"setqueststate({NpcScriptWriter.Quote(quest.Id)}, {Number(step + 1)});");
        WriteResets(text, quest, step + 1, depth);
        Say(text, depth, current.CompleteText);
        Line(text, depth, "next;");
        Say(text, depth, quest.Steps[step].AssignText);
        Line(text, depth, "close;");
    }

    private static void WriteRewards(StringBuilder text, QuestDefinition quest, int depth)
    {
        var granted = new List<ItemGrant>();
        foreach (var item in quest.Rewards.Items)
        {
            Line(text, depth, $"if (giveitem({Number(item.ItemId)}, {Number(item.Count)}) == 0) {{");
            for (var i = granted.Count - 1; i >= 0; i--) Line(text, depth + 1, $"takeitem({Number(granted[i].ItemId)}, {Number(granted[i].Count)});");
            Say(text, depth + 1, quest.BagFullText);
            Line(text, depth + 1, "close;");
            Line(text, depth, "}");
            granted.Add(item);
        }
    }
}
