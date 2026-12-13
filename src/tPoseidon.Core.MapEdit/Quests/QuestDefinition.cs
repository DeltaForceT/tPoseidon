using System.Text.Json;
using System.Text.Json.Serialization;

namespace tPoseidon.Core.MapEdit.Quests;

public sealed record ItemNeed(long ItemId, long Count, string Label);

public sealed record KillNeed(long MonsterId, long Count, string Label);

public sealed record ItemGrant(long ItemId, long Count, string Label);

public enum PrerequisiteKind
{
    ScriptQuestDone,
    OriginalQuestDone,
}

public sealed record QuestPrerequisite(PrerequisiteKind Kind, string Quest);

public sealed record QuestStep(
    string Title,
    string AssignText,
    string ProgressText,
    string CompleteText,
    IReadOnlyList<ItemNeed> Items,
    IReadOnlyList<KillNeed> Kills)
{
    public static QuestStep Blank() => new(string.Empty, string.Empty, string.Empty, string.Empty, [], []);
}

public sealed record QuestRewards(long Money, long Exp, long TechniqueExp, IReadOnlyList<ItemGrant> Items)
{
    public static readonly QuestRewards None = new(0, 0, 0, []);

    public bool IsEmpty => Money == 0 && Exp == 0 && TechniqueExp == 0 && Items.Count == 0;
}

public sealed record QuestDefinition(
    string Id,
    string Title,
    string OfferText,
    string AcceptLabel,
    string DeclineLabel,
    string DoneText,
    string ThanksText,
    string BagFullText,
    string RequirementText,
    long MinLevel,
    IReadOnlyList<QuestPrerequisite> Prerequisites,
    IReadOnlyList<QuestStep> Steps,
    QuestRewards Rewards)
{
    public const int MaximumSteps = 12;
    public const int MaximumIdLength = 24;

    public const string FunctionPrefix = "quest_";

    public string FunctionName => FunctionPrefix + Id;

    public static QuestDefinition Blank(string id) => new(
        id,
        string.Empty,
        string.Empty,
        Loc.T(MapStr.QuestDefaultAccept),
        Loc.T(MapStr.QuestDefaultDecline),
        string.Empty,
        string.Empty,
        string.Empty,
        string.Empty,
        0,
        [],
        [QuestStep.Blank()],
        QuestRewards.None);

    public static bool IsValidId(string id) =>
        id.Length is >= 1 and <= MaximumIdLength
        && char.IsAsciiLetter(id[0])
        && id.All(c => char.IsAsciiLetterOrDigit(c) || c == '_');

    public static string CounterName(string id, int step, long monster) => $"{id}_{step}_{monster}";

    public const long DoneState = 100;

    public IEnumerable<KillNeed> AllKills => Steps.SelectMany(step => step.Kills);

    public IEnumerable<ItemNeed> AllItems => Steps.SelectMany(step => step.Items);
}

public static class QuestJson
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public static string Write(QuestDefinition quest)
    {
        ArgumentNullException.ThrowIfNull(quest);
        return JsonSerializer.Serialize(quest, Options) + "\n";
    }

    public static QuestDefinition? Read(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        try
        {
            return JsonSerializer.Deserialize<QuestDefinition>(json, Options);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
