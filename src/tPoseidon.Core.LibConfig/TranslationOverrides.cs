using System.Collections.Concurrent;
using System.Text.Json;

namespace tPoseidon.Core.LibConfig;

public sealed class TranslationOverrides
{
    public const string FileName = "translations.en.json";

    private static readonly ConcurrentDictionary<string, TranslationOverrides> Cache =
        new(StringComparer.OrdinalIgnoreCase);

    private static readonly TranslationOverrides Empty = new(
        new Dictionary<string, Dictionary<string, Dictionary<string, string>>>(StringComparer.Ordinal),
        useFallback: false);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private static readonly (string Table, string Row, string Field, string Value)[] ShippedCells =
    [
        ("WordStrings", "Word_Answer", "String", "Correct Answer"),
    ];

    private const string FallbackResourceName = "FallbackTranslations.json";

    private static readonly Lazy<Dictionary<string, Dictionary<string, Dictionary<string, string>>>> Fallback =
        new(LoadFallback);

    private readonly IReadOnlyDictionary<string, Dictionary<string, Dictionary<string, string>>> _byTable;
    private readonly bool _useFallback;

    private TranslationOverrides(
        IReadOnlyDictionary<string, Dictionary<string, Dictionary<string, string>>> byTable,
        bool useFallback = true)
    {
        _byTable = byTable;
        _useFallback = useFallback;
    }

    public static TranslationOverrides None => Empty;

    public static int ShippedCellCount => ShippedCells.Length;

    public int OverriddenCellCount
    {
        get
        {
            var n = 0;
            foreach (var rows in _byTable.Values)
            {
                foreach (var fields in rows.Values)
                {
                    n += fields.Count;
                }
            }
            return n;
        }
    }

    public static TranslationOverrides ForLibConfigSource(string libconfigSourcePath)
    {
        ArgumentException.ThrowIfNullOrEmpty(libconfigSourcePath);

        var directory = Path.GetDirectoryName(Path.GetFullPath(libconfigSourcePath));
        if (string.IsNullOrEmpty(directory))
        {
            return Empty;
        }

        var jsonPath = Path.Combine(directory, FileName);
        return Cache.GetOrAdd(jsonPath, Load);
    }

    private static TranslationOverrides Load(string jsonPath)
    {
        var byTable = new Dictionary<string, Dictionary<string, Dictionary<string, string>>>(
            StringComparer.Ordinal);

        foreach (var (table, row, field, value) in ShippedCells)
        {
            Put(byTable, table, row, field, value);
        }

        if (File.Exists(jsonPath))
        {
            using var stream = File.OpenRead(jsonPath);

            var parsed = JsonSerializer.Deserialize<
                Dictionary<string, Dictionary<string, Dictionary<string, string>>>>(stream, JsonOptions);

            if (parsed is not null)
            {
                MergeFile(byTable, parsed);
            }
        }

        return new TranslationOverrides(byTable);
    }

    private static Dictionary<string, Dictionary<string, Dictionary<string, string>>> LoadFallback()
    {
        using var stream = typeof(TranslationOverrides).Assembly.GetManifestResourceStream(FallbackResourceName)
            ?? throw new InvalidOperationException($"Embedded resource {FallbackResourceName} is missing.");

        return JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, Dictionary<string, string>>>>(stream, JsonOptions)
            ?? throw new InvalidOperationException($"Embedded resource {FallbackResourceName} is empty.");
    }

    private static bool HasHangul(string text)
    {
        foreach (var c in text)
        {
            if (c is >= '\uAC00' and <= '\uD7A3' or >= '\u3130' and <= '\u318F')
            {
                return true;
            }
        }

        return false;
    }

    private static void Put(
        Dictionary<string, Dictionary<string, Dictionary<string, string>>> byTable,
        string table,
        string row,
        string field,
        string value)
    {
        if (!byTable.TryGetValue(table, out var rows))
        {
            rows = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
            byTable[table] = rows;
        }

        if (!rows.TryGetValue(row, out var fields))
        {
            fields = new Dictionary<string, string>(StringComparer.Ordinal);
            rows[row] = fields;
        }

        fields[field] = value;
    }

    private static void MergeFile(
        Dictionary<string, Dictionary<string, Dictionary<string, string>>> byTable,
        Dictionary<string, Dictionary<string, Dictionary<string, string>>> parsed)
    {
        foreach (var (table, rows) in parsed)
        {
            if (rows is null)
            {
                continue;
            }

            foreach (var (rowKey, fields) in rows)
            {
                if (fields is null)
                {
                    continue;
                }

                foreach (var (field, value) in fields)
                {
                    if (value is not null)
                    {
                        Put(byTable, table, rowKey, field, value);
                    }
                }
            }
        }
    }

    public string Apply(string tableName, string rowKey, string fieldName, string sourceValue)
    {
        if (_byTable.Count == 0)
        {
            return sourceValue;
        }

        if (TryFind(_byTable, tableName, rowKey, fieldName, out var translated))
        {
            return translated;
        }

        if (_useFallback
            && HasHangul(sourceValue)
            && TryFind(Fallback.Value, tableName, rowKey, fieldName, out var fallback))
        {
            return fallback;
        }

        return sourceValue;
    }

    private static bool TryFind(
        IReadOnlyDictionary<string, Dictionary<string, Dictionary<string, string>>> byTable,
        string tableName,
        string rowKey,
        string fieldName,
        out string value)
    {
        value = string.Empty;
        return byTable.TryGetValue(tableName, out var rows)
            && rows.TryGetValue(rowKey, out var fields)
            && fields.TryGetValue(fieldName, out value!);
    }

    public string Apply(string tableName, int rowId, string fieldName, string sourceValue)
        => Apply(tableName, rowId.ToString(System.Globalization.CultureInfo.InvariantCulture),
            fieldName, sourceValue);
}
