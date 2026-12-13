namespace tPoseidon.Core.Content;

public enum IssueSeverity
{
    Error,
    Warning,
}

public sealed record PackIssue(
    IssueSeverity Severity,
    string Key,
    IReadOnlyList<string> Args,
    string Pack,
    string? Table = null,
    string? RowKey = null,
    string? ColumnName = null,
    int Line = 0,
    int Column = 0)
{
    public string Message(IContentMessageSource? source = null) => ContentMessages.Text(Key, Args, source);

    public string Describe(IContentMessageSource? source = null)
    {
        var parts = new List<string> { Pack };
        if (Table is not null) parts.Add(Table);
        if (RowKey is not null) parts.Add(RowKey);
        if (ColumnName is not null) parts.Add(ColumnName);
        parts.Add(Message(source));
        var text = string.Join(": ", parts);
        if (Line > 0)
        {
            var location = ContentMessages.Text(ContentMessages.Location, [Line.ToString(System.Globalization.CultureInfo.InvariantCulture), Column.ToString(System.Globalization.CultureInfo.InvariantCulture)], source);
            text += " (" + location + ")";
        }

        var severity = ContentMessages.Text(Severity == IssueSeverity.Error ? ContentMessages.SeverityError : ContentMessages.SeverityWarning, null, source);
        return severity + ": " + text;
    }
}
