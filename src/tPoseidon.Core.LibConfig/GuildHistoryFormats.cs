namespace tPoseidon.Core.LibConfig;

public sealed record GuildHistoryFormats(IReadOnlyDictionary<int, string> Formats)
{
    public const string TableName = "GuildHistoryItem";

    public const int NameChangedType = 1;

    public const int ChiefChangedType = 2;

    private const string Placeholder = "%s";

    public static GuildHistoryFormats Empty { get; } = new(new Dictionary<int, string>());

    public bool Has(int type) => Formats.ContainsKey(type);

    public string Format(int type, string argument)
    {
        ArgumentNullException.ThrowIfNull(argument);
        if (!Formats.TryGetValue(type, out var format)) return string.Empty;
        var at = format.IndexOf(Placeholder, StringComparison.Ordinal);
        return at < 0 ? format : string.Concat(format.AsSpan(0, at), argument, format.AsSpan(at + Placeholder.Length));
    }
}
