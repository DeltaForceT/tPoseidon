using System.Globalization;

namespace tPoseidon.Core.LibConfig;

public static class MapMusicNames
{
    public const string MapTable = "MapSound";

    public const string MapKey = "Type";

    public const string MapField = "MapSound";

    public const string AreaPrefix = "MapSound_";

    public const string AreaKey = "Name";

    public const string KindField = "Kind";

    public const string FileField = "FileName";

    public const string MusicKind = "1";

    public const string CustomPrefix = "MapSound_Music_";

    public const string TemplateTable = "MapSound_CardBattle";

    public const string TemplateRow = "BGM";

    public const string FolderName = "music";

    public const char OccurrenceMark = '#';

    private const char Separator = ':';

    public static bool IsAreaTable(string table)
    {
        ArgumentNullException.ThrowIfNull(table);
        return table.StartsWith(AreaPrefix, StringComparison.Ordinal);
    }

    public static bool Owns(string table)
    {
        ArgumentNullException.ThrowIfNull(table);
        return string.Equals(table, MapTable, StringComparison.Ordinal) || IsAreaTable(table);
    }

    public static string CustomTable(int map) => CustomPrefix + map.ToString(CultureInfo.InvariantCulture);

    public static string MapRow(int map) => map.ToString(CultureInfo.InvariantCulture);

    public static string RowKey(string name, int occurrence)
    {
        ArgumentNullException.ThrowIfNull(name);
        return occurrence <= 1 ? name : name + OccurrenceMark + occurrence.ToString(CultureInfo.InvariantCulture);
    }

    public static (string Name, int Occurrence) SplitRowKey(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        var mark = key.LastIndexOf(OccurrenceMark);
        if (mark > 0 && int.TryParse(key[(mark + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out var occurrence) && occurrence > 1)
        {
            return (key[..mark], occurrence);
        }

        return (key, 1);
    }

    public static string Reference(string table, string key)
    {
        ArgumentException.ThrowIfNullOrEmpty(table);
        ArgumentNullException.ThrowIfNull(key);
        return table + Separator + key;
    }

    public static (string Table, string Key)? SplitReference(string reference)
    {
        ArgumentNullException.ThrowIfNull(reference);
        var colon = reference.IndexOf(Separator, StringComparison.Ordinal);
        return colon > 0 ? (reference[..colon], reference[(colon + 1)..]) : null;
    }

    public static string FileValue(string file)
    {
        ArgumentException.ThrowIfNullOrEmpty(file);
        return "data\\" + FolderName + "\\" + file;
    }

    public static string FileOf(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var cut = value.LastIndexOfAny(['\\', '/']);
        return cut >= 0 ? value[(cut + 1)..] : value;
    }

    public static bool IsMusicFolder(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var normal = value.Replace('\\', '/');
        return normal.Contains("/" + FolderName + "/", StringComparison.OrdinalIgnoreCase) || normal.StartsWith(FolderName + "/", StringComparison.OrdinalIgnoreCase);
    }
}
