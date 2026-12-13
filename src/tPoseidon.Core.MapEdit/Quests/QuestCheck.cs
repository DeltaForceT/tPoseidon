using tPoseidon.Core.MapEdit.Scripts;

namespace tPoseidon.Core.MapEdit.Quests;

public sealed record QuestIssue(string Field, string Message);

public sealed record QuestCheckContext(Func<long, bool> ItemExists, Func<long, bool> MonsterExists, IReadOnlyList<QuestDefinition> Others);

public static class QuestCheck
{
    public const int MaximumText = 1500;
    public const long MaximumCount = 100000;

    public static IReadOnlyList<QuestIssue> Validate(QuestDefinition quest, QuestCheckContext context)
    {
        ArgumentNullException.ThrowIfNull(quest);
        ArgumentNullException.ThrowIfNull(context);
        var issues = new List<QuestIssue>();
        void Add(string field, MapStr key, params object[] arguments) => issues.Add(new QuestIssue(field, arguments.Length == 0 ? Loc.T(key) : Loc.F(key, arguments)));

        if (!QuestDefinition.IsValidId(quest.Id)) Add("id", MapStr.QuestIdInvalid, QuestDefinition.MaximumIdLength);
        if (string.IsNullOrWhiteSpace(quest.Title)) Add("title", MapStr.QuestTitleEmpty);
        if (string.IsNullOrWhiteSpace(quest.OfferText)) Add("offer", MapStr.QuestOfferEmpty);
        if (string.IsNullOrWhiteSpace(quest.AcceptLabel)) Add("accept", MapStr.QuestAcceptEmpty);
        if (string.IsNullOrWhiteSpace(quest.DeclineLabel)) Add("decline", MapStr.QuestDeclineEmpty);
        if (string.IsNullOrWhiteSpace(quest.DoneText)) Add("done", MapStr.QuestDoneEmpty);
        if (string.IsNullOrWhiteSpace(quest.ThanksText)) Add("thanks", MapStr.QuestThanksEmpty);
        if ((quest.MinLevel > 0 || quest.Prerequisites.Count > 0) && string.IsNullOrWhiteSpace(quest.RequirementText)) Add("requirement", MapStr.QuestRequirementEmpty);
        if (quest.Rewards.Items.Count > 0 && string.IsNullOrWhiteSpace(quest.BagFullText)) Add("bagfull", MapStr.QuestBagFullEmpty);
        if (quest.MinLevel < 0 || quest.MinLevel > 1000) Add("level", MapStr.QuestLevelRange);
        if (quest.Steps.Count == 0) Add("steps", MapStr.QuestNoSteps);
        if (quest.Steps.Count > QuestDefinition.MaximumSteps) Add("steps", MapStr.QuestTooManySteps, QuestDefinition.MaximumSteps);
        foreach (var field in Texts(quest))
        {
            if (field.Text.Length > MaximumText) Add(field.Field, MapStr.QuestTextTooLong, MaximumText);
        }

        for (var i = 0; i < quest.Steps.Count; i++)
        {
            var step = quest.Steps[i];
            var number = i + 1;
            var prefix = $"step{number}";
            if (string.IsNullOrWhiteSpace(step.AssignText)) Add(prefix + ".assign", MapStr.QuestAssignEmpty, number);
            if ((step.Items.Count > 0 || step.Kills.Count > 0) && string.IsNullOrWhiteSpace(step.ProgressText)) Add(prefix + ".progress", MapStr.QuestProgressEmpty, number);
            foreach (var kill in step.Kills)
            {
                if (!context.MonsterExists(kill.MonsterId)) Add(prefix + ".kill" + kill.MonsterId, MapStr.QuestUnknownMonster, number, kill.MonsterId);
                if (kill.Count < 1 || kill.Count > MaximumCount) Add(prefix + ".kill" + kill.MonsterId, MapStr.QuestCountRange, number, MaximumCount);
                if (step.Kills.Count(other => other.MonsterId == kill.MonsterId) > 1) Add(prefix + ".kill" + kill.MonsterId, MapStr.QuestDuplicateKill, number, kill.MonsterId);
                if (string.IsNullOrWhiteSpace(kill.Label)) Add(prefix + ".kill" + kill.MonsterId, MapStr.QuestLabelEmpty, number);
            }

            foreach (var item in step.Items)
            {
                if (!context.ItemExists(item.ItemId)) Add(prefix + ".item" + item.ItemId, MapStr.QuestUnknownItem, number, item.ItemId);
                if (item.Count < 1 || item.Count > MaximumCount) Add(prefix + ".item" + item.ItemId, MapStr.QuestCountRange, number, MaximumCount);
                if (step.Items.Count(other => other.ItemId == item.ItemId) > 1) Add(prefix + ".item" + item.ItemId, MapStr.QuestDuplicateItem, number, item.ItemId);
                if (string.IsNullOrWhiteSpace(item.Label)) Add(prefix + ".item" + item.ItemId, MapStr.QuestLabelEmpty, number);
            }
        }

        foreach (var grant in quest.Rewards.Items)
        {
            if (!context.ItemExists(grant.ItemId)) Add("reward" + grant.ItemId, MapStr.QuestUnknownRewardItem, grant.ItemId);
            if (grant.Count < 1 || grant.Count > MaximumCount) Add("reward" + grant.ItemId, MapStr.QuestRewardCount, MaximumCount);
        }

        if (quest.Rewards.Money < 0 || quest.Rewards.Exp < 0 || quest.Rewards.TechniqueExp < 0) Add("rewards", MapStr.QuestRewardNegative);
        foreach (var prerequisite in quest.Prerequisites)
        {
            if (prerequisite.Kind == PrerequisiteKind.OriginalQuestDone)
            {
                if (!long.TryParse(prerequisite.Quest, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var original) || original <= 0) Add("prerequisite", MapStr.QuestOriginalIdInvalid, prerequisite.Quest);
                continue;
            }

            if (string.Equals(prerequisite.Quest, quest.Id, StringComparison.Ordinal)) Add("prerequisite", MapStr.QuestPrerequisiteSelf);
            else if (context.Others.All(other => !string.Equals(other.Id, prerequisite.Quest, StringComparison.Ordinal))) Add("prerequisite", MapStr.QuestPrerequisiteUnknown, prerequisite.Quest);
        }

        if (HasCycle(quest, context.Others)) Add("prerequisite", MapStr.QuestPrerequisiteCycle);
        if (issues.Count == 0)
        {
            foreach (var issue in NpcScriptCheck.Validate(QuestScriptWriter.Write(quest))) issues.Add(new QuestIssue("script", Loc.F(MapStr.QuestScriptError, issue.Line, issue.Message)));
        }

        return issues;
    }

    public static bool HasCycle(QuestDefinition quest, IReadOnlyList<QuestDefinition> others)
    {
        var byId = others.Where(other => !string.Equals(other.Id, quest.Id, StringComparison.Ordinal)).ToDictionary(other => other.Id, StringComparer.Ordinal);
        byId[quest.Id] = quest;
        var visiting = new HashSet<string>(StringComparer.Ordinal);
        var done = new HashSet<string>(StringComparer.Ordinal);

        bool Visit(string id)
        {
            if (done.Contains(id)) return false;
            if (!visiting.Add(id)) return true;
            if (byId.TryGetValue(id, out var found))
            {
                foreach (var prerequisite in found.Prerequisites.Where(item => item.Kind == PrerequisiteKind.ScriptQuestDone))
                {
                    if (Visit(prerequisite.Quest)) return true;
                }
            }

            visiting.Remove(id);
            done.Add(id);
            return false;
        }

        return Visit(quest.Id);
    }

    private static IEnumerable<(string Field, string Text)> Texts(QuestDefinition quest)
    {
        yield return ("offer", quest.OfferText);
        yield return ("done", quest.DoneText);
        yield return ("thanks", quest.ThanksText);
        yield return ("bagfull", quest.BagFullText);
        yield return ("requirement", quest.RequirementText);
        for (var i = 0; i < quest.Steps.Count; i++)
        {
            yield return ($"step{i + 1}.assign", quest.Steps[i].AssignText);
            yield return ($"step{i + 1}.progress", quest.Steps[i].ProgressText);
            yield return ($"step{i + 1}.complete", quest.Steps[i].CompleteText);
        }
    }
}
