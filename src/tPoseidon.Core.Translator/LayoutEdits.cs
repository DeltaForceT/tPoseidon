using System.Text.Encodings.Web;
using System.Text.Json;

namespace tPoseidon.Core.Translator;

public sealed class LayoutEdits
{
    public const string Format = "tposeidon-layout";
    public const string Suffix = ".layout.json";

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private readonly SortedDictionary<string, SortedDictionary<string, int>> _files = new(StringComparer.OrdinalIgnoreCase);

    private LayoutEdits(string path)
    {
        Path = path;
    }

    public string Path { get; }

    public IReadOnlyCollection<string> Files => _files.Keys;

    public int Count => _files.Values.Sum(file => file.Count);

    public static string PathFor(string translationsFolder, string languageId) => System.IO.Path.Combine(translationsFolder, languageId + Suffix);

    public static LayoutEdits None { get; } = new(string.Empty);

    public static LayoutEdits Load(string? translationsFolder, string languageId)
    {
        ArgumentException.ThrowIfNullOrEmpty(languageId);
        if (string.IsNullOrEmpty(translationsFolder))
        {
            return None;
        }

        var edits = new LayoutEdits(PathFor(translationsFolder, languageId));
        if (!File.Exists(edits.Path))
        {
            return edits;
        }

        try
        {
            using var stream = File.OpenRead(edits.Path);
            edits.ReadFrom(stream);
        }
        catch (JsonException)
        {
            throw new TranslatorException(TranslatorMessages.StudioNotAPack, edits.Path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new TranslatorException(TranslatorMessages.StudioNotAPack, edits.Path);
        }

        return edits;
    }

    public const string ResourcePrefix = "Layouts.";

    public static LayoutEdits BuiltIn(string languageId)
    {
        ArgumentException.ThrowIfNullOrEmpty(languageId);
        var edits = new LayoutEdits(string.Empty);
        var assembly = typeof(LayoutEdits).Assembly;
        var resource = assembly.GetManifestResourceNames().FirstOrDefault(name => string.Equals(name, ResourcePrefix + languageId + Suffix, StringComparison.OrdinalIgnoreCase));
        if (resource is null)
        {
            return edits;
        }

        using var stream = assembly.GetManifestResourceStream(resource)!;
        edits.ReadFrom(stream);
        return edits;
    }

    public static LayoutEdits Effective(string? translationsFolder, string languageId)
    {
        var own = Load(translationsFolder, languageId);
        var merged = new LayoutEdits(own.Path);
        foreach (var source in new[] { BuiltIn(languageId), own })
        {
            foreach (var (file, values) in source._files)
            {
                foreach (var (key, value) in values)
                {
                    merged.Set(file, key, value);
                }
            }
        }

        return merged;
    }

    private void ReadFrom(Stream stream)
    {
        using var document = JsonDocument.Parse(stream);
        if (document.RootElement.TryGetProperty("files", out var files) && files.ValueKind == JsonValueKind.Object)
        {
            foreach (var file in files.EnumerateObject().Where(file => file.Value.ValueKind == JsonValueKind.Object))
            {
                foreach (var entry in file.Value.EnumerateObject().Where(entry => entry.Value.ValueKind == JsonValueKind.Number && entry.Value.TryGetInt32(out _)))
                {
                    Set(file.Name, entry.Name, entry.Value.GetInt32());
                }
            }
        }
    }

    public static string Key(string file) => file.Replace('\\', '/');

    public IReadOnlyDictionary<string, int> For(string file)
    {
        var key = Key(file);
        if (_files.TryGetValue(key, out var exact))
        {
            return exact;
        }

        var name = "/" + System.IO.Path.GetFileName(key);
        var match = _files.FirstOrDefault(pair => pair.Key.EndsWith(name, StringComparison.OrdinalIgnoreCase));
        return match.Value ?? (IReadOnlyDictionary<string, int>)new Dictionary<string, int>();
    }

    public void Set(string file, string key, int value)
    {
        ArgumentException.ThrowIfNullOrEmpty(file);
        ArgumentException.ThrowIfNullOrEmpty(key);
        var name = Key(file);
        if (!_files.TryGetValue(name, out var values))
        {
            values = new SortedDictionary<string, int>(StringComparer.Ordinal);
            _files[name] = values;
        }

        values[key] = value;
    }

    public bool Remove(string file, string key)
    {
        var name = Key(file);
        if (!_files.TryGetValue(name, out var values) || !values.Remove(key))
        {
            return false;
        }

        if (values.Count == 0)
        {
            _files.Remove(name);
        }

        return true;
    }

    public bool Clear(string file) => _files.Remove(Key(file));

    public void Save()
    {
        if (Path.Length == 0)
        {
            return;
        }

        try
        {
            if (_files.Count == 0)
            {
                if (File.Exists(Path))
                {
                    File.Delete(Path);
                }

                return;
            }

            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
            var staged = Path + TranslatorStateFile.StagedSuffix;
            var document = new { format = Format, files = _files.ToDictionary(pair => pair.Key, pair => pair.Value) };
            File.WriteAllText(staged, JsonSerializer.Serialize(document, JsonOptions) + "\n");
            File.Move(staged, Path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new TranslatorException(TranslatorMessages.WriteFailed, Path, ex.Message);
        }
    }
}
