using System.Reflection;
using System.Text.Json;

namespace tPoseidon.Core.Translator;

public sealed class TranslationPack
{
    public const string ResourcePrefix = "Translations.";
    public const string ImagePrefix = "image:";

    private static readonly TranslationPack Empty = new(string.Empty, new Dictionary<string, string>(StringComparer.Ordinal));

    public TranslationPack(string language, IReadOnlyDictionary<string, string> entries)
    {
        Language = language;
        Entries = entries;
    }

    public string Language { get; }

    public IReadOnlyDictionary<string, string> Entries { get; }

    public int Count => Entries.Count;

    public static TranslationPack None => Empty;

    public string? Find(string korean) => Entries.TryGetValue(korean, out var text) ? text : null;

    public string? FindImage(string korean) => Find(ImagePrefix + korean) ?? Find(korean);

    public static TranslationPack Load(string language, string? folder = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(language);
        var builtIn = LoadBuiltIn(language);
        if (folder is null)
        {
            return builtIn;
        }

        var path = Path.Combine(folder, language + ".json");
        if (!File.Exists(path))
        {
            return builtIn;
        }

        using var file = File.OpenRead(path);
        var own = Read(file, language);
        var entries = new Dictionary<string, string>(builtIn.Entries, StringComparer.Ordinal);
        foreach (var (korean, text) in own.Entries)
        {
            entries[korean] = text;
        }

        return new TranslationPack(language, entries);
    }

    private static TranslationPack LoadBuiltIn(string language)
    {
        var assembly = typeof(TranslationPack).Assembly;
        var resource = assembly.GetManifestResourceNames().FirstOrDefault(name => string.Equals(name, ResourcePrefix + language + ".json", StringComparison.OrdinalIgnoreCase));
        if (resource is null)
        {
            return new TranslationPack(language, new Dictionary<string, string>(StringComparer.Ordinal));
        }

        using var stream = assembly.GetManifestResourceStream(resource)!;
        return Read(stream, language);
    }

    public static TranslationPack Read(Stream stream, string language)
    {
        using var document = JsonDocument.Parse(stream);
        var entries = new Dictionary<string, string>(StringComparer.Ordinal);
        if (document.RootElement.TryGetProperty("entries", out var list) && list.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in list.EnumerateObject())
            {
                if (property.Value.GetString() is { Length: > 0 } text)
                {
                    entries[property.Name] = text;
                }
            }
        }

        return new TranslationPack(language, entries);
    }

    public static IReadOnlyList<string> Shipped()
    {
        return [.. Assembly.GetExecutingAssembly().GetManifestResourceNames().Where(name => name.StartsWith(ResourcePrefix, StringComparison.Ordinal)).Select(name => name[ResourcePrefix.Length..^".json".Length])];
    }
}
