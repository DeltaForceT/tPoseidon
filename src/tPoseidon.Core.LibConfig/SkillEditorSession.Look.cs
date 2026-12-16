using System.Globalization;

namespace tPoseidon.Core.LibConfig;

public sealed partial class SkillEditorSession
{
    public const string SkillTable = "SkillParam2";

    public const string SkillKeyField = "ID";

    public const string NameField = "Name";

    public const string CommentField = "Comment";

    public const string IconField = "FileName";

    public const string BundleField = "BundleNum";

    private Dictionary<int, IReadOnlyDictionary<string, string>>? _look;

    private Dictionary<string, CellColumn>? _lookColumns;

    private Dictionary<string, ColumnObservation>? _lookObserved;

    private List<string>? _iconFiles;

    public static IReadOnlyList<string> LookFields { get; } = [NameField, CommentField, IconField, BundleField];

    public IReadOnlyList<string> IconFiles
    {
        get
        {
            EnsureLook();
            return _iconFiles!;
        }
    }

    public CellColumn? LookColumn(string field)
    {
        EnsureLook();
        return _lookColumns!.GetValueOrDefault(field);
    }

    public string LookValue(int skillId, string field) => Value(SkillTable, skillId, field);

    public string LookOriginal(int skillId, string field)
    {
        EnsureLook();
        if (!_look!.TryGetValue(skillId, out var row) || !row.TryGetValue(field, out var raw))
        {
            return string.Empty;
        }

        return field is NameField or CommentField ? _names.Apply(SkillTable, skillId, field, raw) : raw;
    }

    public bool IsLookChanged(int skillId, string field) => _draft.Has(SkillTable, Key(skillId), field);

    public IReadOnlyList<CellIssue> CheckLook(int skillId, string field, string text) => EvaluateLook(skillId, field, text).Issues;

    public CellSetResult SetLook(int skillId, string field, string text)
    {
        var result = EvaluateLook(skillId, field, text);
        if (result.Errors.Count > 0)
        {
            return result;
        }

        var before = _draft.Clone();
        Write(SkillTable, skillId, field, result.Value);
        Remember(before);
        return result with { Stored = true };
    }

    public bool RevertLook(int skillId, string field) => RevertCell(SkillTable, skillId, field);

    private string LookName(SkillParam2Entry skill) =>
        _draft.TryGet(SkillTable, Key(skill.Id), NameField, out var changed) ? changed : _names.Apply(SkillTable, skill.Id, NameField, skill.Name);

    private CellSetResult EvaluateLook(int skillId, string field, string text)
    {
        EnsureLook();
        if (!_byId.ContainsKey(skillId) || !_lookColumns!.TryGetValue(field, out var column))
        {
            return Rejected(CellIssueCode.NoSuchCell, SkillTable + "/" + Key(skillId) + "/" + field);
        }

        var raw = text ?? string.Empty;
        if (field is NameField or IconField && raw.Trim().Length == 0)
        {
            return Rejected(CellIssueCode.NotText, field);
        }

        var result = CellValidator.EvaluateField(column, field is NameField or IconField ? raw.Trim() : raw, _lookObserved!.GetValueOrDefault(field));
        if (result.Errors.Count == 0 && field == IconField && !_iconFiles!.Contains(result.Value, StringComparer.OrdinalIgnoreCase))
        {
            return result with { Issues = [.. result.Issues, new CellIssue(CellIssueCode.UnseenValue, false, result.Value)] };
        }

        return result;
    }

    private void EnsureLook()
    {
        if (_look is not null)
        {
            return;
        }

        var columns = _baseline.LoadTableFields(SkillTable).Where(field => LookFields.Contains(field.Name, StringComparer.Ordinal)).ToDictionary(field => field.Name, field => new CellColumn(field.Name, field.DataType, field.IsKey), StringComparer.Ordinal);
        var rows = new Dictionary<int, IReadOnlyDictionary<string, string>>();
        var lengths = new Dictionary<string, int>(StringComparer.Ordinal);
        var numbers = new Dictionary<string, (double Min, double Max)>(StringComparer.Ordinal);
        var icons = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in _baseline.LoadRawRows(SkillTable))
        {
            if (!row.TryGetValue(SkillKeyField, out var key) || !int.TryParse(key.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var id))
            {
                continue;
            }

            rows[id] = row;
            foreach (var field in LookFields)
            {
                if (!row.TryGetValue(field, out var text))
                {
                    continue;
                }

                if (columns.TryGetValue(field, out var column) && column.IsText)
                {
                    lengths[field] = Math.Max(lengths.GetValueOrDefault(field), text.Length);
                }
                else if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
                {
                    numbers[field] = numbers.TryGetValue(field, out var seen) ? (Math.Min(seen.Min, number), Math.Max(seen.Max, number)) : (number, number);
                }
            }

            if (row.TryGetValue(IconField, out var file) && file.Trim().Length > 0)
            {
                icons.Add(file.Trim());
            }
        }

        _lookObserved = LookFields.ToDictionary(field => field, field => new ColumnObservation(numbers.TryGetValue(field, out var range) ? new CellRange(range.Min, range.Max) : null, lengths.GetValueOrDefault(field), new HashSet<string>()), StringComparer.Ordinal);
        _lookColumns = columns;
        _iconFiles = [.. icons];
        _look = rows;
    }
}
