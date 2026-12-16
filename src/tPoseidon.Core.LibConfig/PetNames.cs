using System.Globalization;

namespace tPoseidon.Core.LibConfig;

public static class PetNames
{
    public const string PropertyTable = "Pet_Property";

    public const string EvolutionTable = "PetLevelUpInfo";

    public const string FeedTable = "Maturing_CompoundPet";

    public const string AidTable = "Maturing_PetCompound_Help";

    public const string RetrainTable = "PetRetrainMaterialInfoEx";

    public const string LockTable = "PetRetrainMaterialLockItem";

    public const string ReinforceTable = "CharacterPetReinforceInfo";

    public const string AutoDrillTable = "AutoDrillPetInfo";

    public const string DigTable = "PetDigParam";

    public const string DigExtraTable = "PetDigExParam";

    public const string DigFoodTable = "PetDigItemParam";

    public const string SpeechTable = "PetParam";

    public const string EffectTable = "PetEffect";

    public const string PropertyFamily = "property";

    public const string EvolutionFamily = "evolution";

    public const string FeedFamily = "feed";

    public const string RetrainFamily = "retrain";

    public const string ReinforceFamily = "reinforce";

    public const string AutoDrillFamily = "autodrill";

    public const string DigFamily = "dig";

    public const string SpeechFamily = "speech";

    public static IReadOnlyList<string> ReinforceStats { get; } = ["AP", "AC", "DX", "MP", "MA", "MD", "WT", "DA", "LK", "HP", "DP", "HV", "GUN"];

    public static IReadOnlyList<RowKind> Kinds { get; } = Build();

    public static IReadOnlyList<string> EditableTables { get; } = [.. Kinds.Select(kind => kind.Table)];

    public static IReadOnlyList<string> Families { get; } = [PropertyFamily, EvolutionFamily, FeedFamily, RetrainFamily, ReinforceFamily, AutoDrillFamily, DigFamily, SpeechFamily];

    public static IReadOnlyDictionary<string, string> KeyFields { get; } = Kinds.ToDictionary(kind => kind.Table, kind => kind.KeyField, StringComparer.Ordinal);

    public static IReadOnlyDictionary<string, string[]> Flags { get; } = new Dictionary<string, string[]>(StringComparer.Ordinal)
    {
        [EvolutionTable] = ["Evolve"],
        [ReinforceTable] = ["ChrRareType"],
        [SpeechTable] = ["Voice"],
    };

    public static IReadOnlyDictionary<string, string[]> Ranges { get; } = new Dictionary<string, string[]>(StringComparer.Ordinal)
    {
        [FeedTable] = ["MinAbility", "MaxAbility"],
        [RetrainTable] = ["randomStatMinPercent", "randomStatMaxPercent"],
    };

    public static RowKind? KindOf(string table) => Kinds.FirstOrDefault(kind => string.Equals(kind.Table, table, StringComparison.Ordinal));

    public static RowLimit? LimitOf(RowKind kind, string field)
    {
        ArgumentNullException.ThrowIfNull(kind);
        if (Flags.TryGetValue(kind.Table, out var flags) && flags.Contains(field, StringComparer.Ordinal))
        {
            return new RowLimit(0, 1);
        }

        if (string.Equals(kind.Table, ReinforceTable, StringComparison.Ordinal) && ReinforceStats.Contains(field, StringComparer.Ordinal))
        {
            return new RowLimit(short.MinValue, short.MaxValue);
        }

        return field switch
        {
            "CatalyItemCnt" or "matItemCnt" or "matToLockItemCnt" or "CoolTime" or "PetInvenSize" or "PetDigRate" or "ExItemDigRate" => new RowLimit(0, short.MaxValue),
            _ => null,
        };
    }

    public static IEnumerable<CellIssue> Rule(TableRowSession session, RowRef row, string field, double value)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (!Ranges.TryGetValue(row.Table, out var pair))
        {
            yield break;
        }

        var other = string.Equals(field, pair[0], StringComparison.Ordinal) ? pair[1] : string.Equals(field, pair[1], StringComparison.Ordinal) ? pair[0] : null;
        if (other is null || !CellValidator.TryNumber(session.Value(row.Table, row.Id, other), out var counterpart))
        {
            yield break;
        }

        var low = string.Equals(field, pair[0], StringComparison.Ordinal) ? value : counterpart;
        var high = string.Equals(field, pair[0], StringComparison.Ordinal) ? counterpart : value;
        if (low > high)
        {
            yield return new CellIssue(CellIssueCode.OutOfRange, true, pair[0] + "<=" + pair[1]);
        }
    }

    public static TableRowSession Open(LibConfigXmlReader baseline, OverridePack? pack = null, LibConfigXmlReader? extended = null)
    {
        var session = new TableRowSession(RowTableLoader.FromLibConfig(Kinds, baseline, extended), baseline.Overrides, pack, LimitOf);
        session.Rules = Rule;
        return session;
    }

    public static string KeyText(int id) => id.ToString(CultureInfo.InvariantCulture);

    private static List<RowKind> Build() =>
    [
        new(PropertyTable, PropertyFamily, "ItemId", null, [], true, true, 1, int.MaxValue),
        new(EvolutionTable, EvolutionFamily, "SrcId", "Comment", ["ResultId", "CatalyItemId"], true, true, 1, int.MaxValue),
        new(FeedTable, FeedFamily, "ItemId", null, [], true, true, 1, int.MaxValue),
        new(AidTable, FeedFamily, "ItemId", "description", [], true, true, 1, int.MaxValue),
        new(RetrainTable, RetrainFamily, "matItemId", "Comment", [], true, true, 1, int.MaxValue),
        new(LockTable, RetrainFamily, "ItemId", null, [], true, true, 1, int.MaxValue),
        new(ReinforceTable, ReinforceFamily, "ResultId", "Comment", ["PetReinforceItemId", "ChrBasicId"], true, true, 1, int.MaxValue),
        new(AutoDrillTable, AutoDrillFamily, "ItemID", null, [], true, true, 1, int.MaxValue),
        new(DigTable, DigFamily, "RefineIndex", "Comment", [], false, true, 1, ushort.MaxValue),
        new(DigExtraTable, DigFamily, "ID", "Comment", [.. Enumerable.Range(0, 10).Select(slot => "Item" + slot.ToString(CultureInfo.InvariantCulture))], true, true, 1, int.MaxValue),
        new(DigFoodTable, DigFamily, "ID", null, [], true, true, 1, int.MaxValue),
        new(SpeechTable, SpeechFamily, "ID", null, [], true, true, 1, int.MaxValue),
        new(EffectTable, SpeechFamily, "ID", null, [], true, true, 1, int.MaxValue),
    ];
}
