using System.Globalization;

namespace tPoseidon.Core.LibConfig;

public enum CellIssueCode
{
    NotANumber,
    NotAnInteger,
    OutOfRange,
    Negative,
    NotFinite,
    NotEditable,
    NoSuchCell,
    BelowBaseline,
    AboveBaseline,
    NotText,
    TooLong,
    NotAFlag,
    UnseenValue,
    ReadOnlyRow,
    UnknownItem,
    CurveDrop,
    WeightTotal,
}

public sealed record CellIssue(CellIssueCode Code, bool Blocking, string Detail);

public sealed record CellSetResult(bool Stored, string Value, IReadOnlyList<CellIssue> Issues)
{
    public IReadOnlyList<CellIssue> Errors => [.. Issues.Where(issue => issue.Blocking)];

    public IReadOnlyList<CellIssue> Warnings => [.. Issues.Where(issue => !issue.Blocking)];
}

public sealed record CellColumn(string Name, string DataType, bool IsKey)
{
    public bool IsInteger => string.Equals(DataType, "INT", StringComparison.OrdinalIgnoreCase);

    public bool IsFloat => string.Equals(DataType, "float", StringComparison.OrdinalIgnoreCase);

    public bool Editable => !IsKey && (IsInteger || IsFloat);

    public bool IsText => string.Equals(DataType, "String", StringComparison.OrdinalIgnoreCase);

    public bool IsEnum => string.Equals(DataType, "Enum", StringComparison.OrdinalIgnoreCase);

    public bool Writable => !IsKey && (Editable || IsText || IsEnum);
}

public sealed record ColumnObservation(CellRange? Numbers, int MaxLength, IReadOnlySet<string> Values);

public sealed record CellRange(double Min, double Max);

public static class CellValidator
{
    public static CellSetResult Evaluate(CellColumn column, string? text, CellRange? observed)
    {
        ArgumentNullException.ThrowIfNull(column);
        if (!column.Editable)
        {
            return Rejected(CellIssueCode.NotEditable, column.Name);
        }

        var raw = text ?? string.Empty;
        if (!TryNumber(raw, out var number))
        {
            return Rejected(CellIssueCode.NotANumber, raw);
        }

        if (double.IsNaN(number) || double.IsInfinity(number))
        {
            return Rejected(CellIssueCode.NotFinite, raw);
        }

        if (column.IsInteger)
        {
            if (number != Math.Floor(number))
            {
                return Rejected(CellIssueCode.NotAnInteger, raw);
            }

            if (number < int.MinValue || number > int.MaxValue)
            {
                return Rejected(CellIssueCode.OutOfRange, raw);
            }
        }
        else if (Math.Abs(number) > float.MaxValue || float.IsInfinity((float)number))
        {
            return Rejected(CellIssueCode.OutOfRange, raw);
        }

        if (number < 0 && (observed is null || observed.Min >= 0))
        {
            return Rejected(CellIssueCode.Negative, raw);
        }

        var issues = new List<CellIssue>();
        if (observed is not null)
        {
            if (number < observed.Min)
            {
                issues.Add(new CellIssue(CellIssueCode.BelowBaseline, false, Format(column, observed.Min)));
            }
            else if (number > observed.Max)
            {
                issues.Add(new CellIssue(CellIssueCode.AboveBaseline, false, Format(column, observed.Max)));
            }
        }

        return new CellSetResult(false, Format(column, number), issues);
    }

    public static CellSetResult EvaluateField(CellColumn column, string? text, ColumnObservation? observed)
    {
        ArgumentNullException.ThrowIfNull(column);
        if (!column.Writable)
        {
            return Rejected(CellIssueCode.NotEditable, column.Name);
        }

        if (column.Editable)
        {
            return Evaluate(column, text, observed?.Numbers);
        }

        var raw = text ?? string.Empty;
        if (column.IsText)
        {
            if (raw.Contains("]]>", StringComparison.Ordinal) || raw.Any(ch => char.IsControl(ch)))
            {
                return Rejected(CellIssueCode.NotText, raw);
            }

            var issues = new List<CellIssue>();
            if (observed is not null && raw.Length > Math.Max(observed.MaxLength, 1))
            {
                issues.Add(new CellIssue(CellIssueCode.TooLong, false, observed.MaxLength.ToString(CultureInfo.InvariantCulture)));
            }

            return new CellSetResult(false, raw, issues);
        }

        var parts = raw.Split('/', StringSplitOptions.TrimEntries);
        if (raw.Trim().Length == 0 || parts.Any(part => !long.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out var flag) || flag > uint.MaxValue))
        {
            return Rejected(CellIssueCode.NotAFlag, raw);
        }

        var normalized = string.Join('/', parts.Select(part => long.Parse(part, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture)));
        var warnings = new List<CellIssue>();
        if (observed is { Values.Count: > 0 } && !observed.Values.Contains(normalized))
        {
            warnings.Add(new CellIssue(CellIssueCode.UnseenValue, false, normalized));
        }

        return new CellSetResult(false, normalized, warnings);
    }

    public static string Format(CellColumn column, double value)
    {
        ArgumentNullException.ThrowIfNull(column);
        return column.IsInteger ? ((long)Math.Round(value, MidpointRounding.AwayFromZero)).ToString(CultureInfo.InvariantCulture) : ((float)value).ToString("F6", CultureInfo.InvariantCulture);
    }

    public static bool TryNumber(string? text, out double value)
    {
        value = 0;
        var trimmed = (text ?? string.Empty).Trim();
        if (trimmed.Contains(',', StringComparison.Ordinal) && !trimmed.Contains('.', StringComparison.Ordinal))
        {
            trimmed = trimmed.Replace(',', '.');
        }

        return double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
    }

    public static bool SameNumber(string left, string right) =>
        double.TryParse(left, NumberStyles.Float, CultureInfo.InvariantCulture, out var a)
        && double.TryParse(right, NumberStyles.Float, CultureInfo.InvariantCulture, out var b)
        && Math.Abs(a - b) < 1e-9;

    private static CellSetResult Rejected(CellIssueCode code, string detail) => new(false, string.Empty, [new CellIssue(code, true, detail)]);
}

public sealed class TableUsage<TUser>
{
    private readonly Dictionary<string, List<TUser>> _users = new(StringComparer.Ordinal);

    private readonly Dictionary<string, int> _others = new(StringComparer.Ordinal);

    public void Add(string table, TUser user)
    {
        if (string.IsNullOrWhiteSpace(table))
        {
            return;
        }

        if (!_users.TryGetValue(table, out var list))
        {
            list = [];
            _users[table] = list;
        }

        if (!list.Contains(user))
        {
            list.Add(user);
        }
    }

    public void AddOther(string table)
    {
        if (!string.IsNullOrWhiteSpace(table))
        {
            _others[table] = _others.GetValueOrDefault(table) + 1;
        }
    }

    public IReadOnlyList<TUser> Users(string table) => _users.TryGetValue(table, out var list) ? list : [];

    public int OtherUsers(string table) => _others.GetValueOrDefault(table);

    public int Count(string table) => Users(table).Count + OtherUsers(table);

    public bool IsShared(string table) => Count(table) > 1;
}
