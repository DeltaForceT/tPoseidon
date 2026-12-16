using System.Text.Json;
using System.Text.RegularExpressions;

namespace tPoseidon.Core.Translator;

public static partial class CommandWords
{
    public const string KeyColumn = "Name";
    public const string TextColumn = "String";
    public const int MaxBytes = 31;

    private static readonly Lazy<Dictionary<string, string>> Table = new(Load);

    public static IReadOnlyDictionary<string, string> All => Table.Value;

    public static IReadOnlyCollection<string> BuiltIn { get; } = ["?", "h", "help", "sit", "notice", "adjustui", "answer", "rkfanfl", "capture"];

    public static bool IsTable(string table) => Tables.Contains(table);

    public static string? Find(string table, string key) => All.TryGetValue(table + "." + key, out var word) ? word : null;

    public static bool IsValid(string word) => Typeable().IsMatch(word);

    private static HashSet<string> Tables { get; } = new(All.Keys.Select(name => name[..name.IndexOf('.', StringComparison.Ordinal)]), StringComparer.Ordinal);

    private static Dictionary<string, string> Load()
    {
        using var stream = typeof(CommandWords).Assembly.GetManifestResourceStream("CommandWords.json")!;
        using var document = JsonDocument.Parse(stream);
        return document.RootElement.EnumerateObject().ToDictionary(property => property.Name, property => property.Value.GetString()!, StringComparer.Ordinal);
    }

    [GeneratedRegex("^[a-z][a-z0-9]{0,30}$", RegexOptions.CultureInvariant)]
    private static partial Regex Typeable();
}
