using tPoseidon.Core.LibConfig;

namespace tPoseidon.Core.Game.Quests;

public static class NpcPreCheck
{
    public const int GreetingLevelBands = 5;
    public const int GreetingSkillTable = 8;
    public const int GreetingMultiCheck = 9;
    public const int SkillAllOperation = 0;
    public const int SkillAnyOperation = 1;
    public const int SkillFirstOperation = 2;
    public const int AllClausesClass = 0;
    public const int AnyClauseClass = 1;
    public const int FirstClauseClass = 2;

    public static int Evaluate(PreCheckInfoEntry entry, Func<PreCheckClause, bool> holds)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(holds);
        if (entry.Clauses.Count == 0) return 0;
        var first = entry.Clauses[0];
        switch (entry.Class)
        {
            case AllClausesClass:
                return entry.Clauses.All(holds) ? first.Yes : first.No;
            case AnyClauseClass:
                return entry.Clauses.Any(holds) ? first.Yes : first.No;
            case FirstClauseClass:
                foreach (var clause in entry.Clauses)
                {
                    if (holds(clause)) return clause.Yes;
                }
                return first.No;
            default:
                return 0;
        }
    }

    public static int LevelMessage(NpcLevelMessageEntry? entry, int level, int missingTable)
    {
        if (entry is null) return missingTable;
        foreach (var band in entry.Bands)
        {
            if (band.Min != 0 && band.Max != 0 && band.Min <= level && level <= band.Max) return band.Message;
        }
        return entry.RejectMessage;
    }

    public static int SkillMessage(PreCheckSkillEntry? entry, IReadOnlyDictionary<int, int> skills)
    {
        ArgumentNullException.ThrowIfNull(skills);
        if (entry is null) return 0;
        var slots = entry.Slots;
        if (slots.Count == 0) return 0;
        switch (entry.Operation)
        {
            case SkillAllOperation:
                foreach (var slot in slots)
                {
                    if (slot.SkillId == 0) continue;
                    if (!skills.TryGetValue(slot.SkillId, out var level) || level < slot.Level) return slots[0].No;
                }
                return slots[0].Yes;
            case SkillAnyOperation:
                foreach (var slot in slots)
                {
                    if (slot.SkillId != 0 && skills.TryGetValue(slot.SkillId, out var level) && slot.Level <= level) return slots[0].Yes;
                }
                return slots[0].No;
            case SkillFirstOperation:
                for (var index = 0; index < slots.Count; index++)
                {
                    var slot = slots[index];
                    if (slot.SkillId != 0 && skills.TryGetValue(slot.SkillId, out var level) && slot.Level <= level) return slots[index].Yes;
                }
                return slots[0].No;
            default:
                return 0;
        }
    }
}
