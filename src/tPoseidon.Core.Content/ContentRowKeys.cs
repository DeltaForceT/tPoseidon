namespace tPoseidon.Core.Content;

public static class ContentRowKeys
{
    public const string RegionColumn = "Region";

    private const string MonsterTablePrefix = "Mon_";
    private const string NoRegion = "0";

    public static string? SecondColumn(ContentTableInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        return info.Name.StartsWith(MonsterTablePrefix, StringComparison.Ordinal) && info.KeyFields.Count == 1 && info.Find(RegionColumn) is { IsKey: false } ? RegionColumn : null;
    }

    public static string Join(string key, string? second)
    {
        ArgumentNullException.ThrowIfNull(key);
        var region = second?.Trim();
        return key.Trim() + "/" + (string.IsNullOrEmpty(region) ? NoRegion : region);
    }

    public static string Of(ContentTableInfo info, string key, Func<string, string?> valueOf)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(valueOf);
        return SecondColumn(info) is { } second ? Join(key, valueOf(second)) : key.Trim();
    }
}
