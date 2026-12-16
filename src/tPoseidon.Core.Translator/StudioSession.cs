using System.Text.Encodings.Web;
using System.Text.Json;
using tPoseidon.Core.Common;

namespace tPoseidon.Core.Translator;

public enum StudioFilter
{
    All,
    Own,
    Untranslated,
    Problems,
    NoBuiltIn,
}

public sealed record StudioWidth(int Text, int Box, string Ucf, string Key);

public sealed class StudioRow
{
    public StudioRow(string korean, string? builtIn, string? own, string? fallback, int count, IReadOnlyList<StudioLocation> where, bool fixedBuffer = false)
    {
        FixedBuffer = fixedBuffer;
        Korean = korean;
        BuiltIn = builtIn;
        Own = own;
        Fallback = fallback;
        Count = count;
        Where = where;
        Kind = StudioKinds.Of(where);
    }

    public string Korean { get; }

    public bool FixedBuffer { get; }

    public string? BuiltIn { get; }

    public string? Own { get; internal set; }

    public string? Fallback { get; }

    public int Count { get; }

    public IReadOnlyList<StudioLocation> Where { get; }

    public StudioKind Kind { get; }

    public string? Current => Own ?? BuiltIn ?? Fallback;

    public bool HasOwn => Own is not null;

    public string Place => Where.Count == 0 ? string.Empty : Where[0].Name + (Where[0].Key.Length > 0 ? " [" + Where[0].Key + "]" : string.Empty) + (Count > 1 ? " +" + (Count - 1).ToString(System.Globalization.CultureInfo.InvariantCulture) : string.Empty);
}

public sealed record StudioSaveResult(bool Saved, IReadOnlyList<LineProblem> Problems, IReadOnlyList<StudioWidth> TooLong);

public sealed record StudioImportResult(int Imported, int Same, IReadOnlyList<(string Korean, IReadOnlyList<LineProblem> Problems)> Rejected);

public sealed class StudioSession
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private readonly string _folder;
    private readonly Dictionary<string, StudioRow> _byKorean = new(StringComparer.Ordinal);
    private readonly List<StudioRow> _rows = [];
    private readonly ClientFont? _font;
    private readonly UiBoxes? _boxes;
    private readonly StudioCatalog _catalog;
    private readonly LayoutEdits _layout;

    public StudioSession(ClientLanguage language, string translationsFolder, StudioCatalog catalog, string? clientFolder = null)
    {
        ArgumentNullException.ThrowIfNull(language);
        ArgumentException.ThrowIfNullOrEmpty(translationsFolder);
        ArgumentNullException.ThrowIfNull(catalog);
        if (language.IsKorean)
        {
            throw new TranslatorException(TranslatorMessages.NoLanguage);
        }

        Language = language;
        _folder = translationsFolder;
        _catalog = catalog;
        _layout = LayoutEdits.Load(translationsFolder, language.Id);
        var builtIn = TranslationPack.Load(language.Id);
        var english = language.Id == ClientLanguage.English.Id ? TranslationPack.None : TranslationPack.Load(ClientLanguage.English.Id, translationsFolder);
        var own = ReadOwn(OwnPath);
        foreach (var source in catalog.Sources)
        {
            Add(source.Korean, builtIn, own, english, source.Count, source.Where, source.FixedBuffer);
        }

        foreach (var korean in builtIn.Entries.Keys.Concat(own.Keys).Where(key => !key.StartsWith(TranslationPack.ImagePrefix, StringComparison.Ordinal)).Order(StringComparer.Ordinal))
        {
            if (!_byKorean.ContainsKey(korean))
            {
                Add(korean, builtIn, own, english, 0, []);
            }
        }

        if (!string.IsNullOrEmpty(clientFolder) && Directory.Exists(clientFolder))
        {
            _font = ClientFont.Find(clientFolder, language.Font);
            _boxes = new UiBoxes(clientFolder, null, _layout);
        }
    }

    public ClientLanguage Language { get; }

    public IReadOnlyList<StudioRow> Rows => _rows;

    public int OwnCount => _rows.Count(row => row.HasOwn);

    public ClientFont? Font => _font;

    public UiBoxes? Boxes => _boxes;

    public StudioCatalog Catalog => _catalog;

    public LayoutEdits Layout => _layout;

    public int LayoutCount => _layout.Count;

    public bool CanMeasure => _font is not null && _boxes is not null;

    public string OwnPath => Path.Combine(_folder, Language.Id + ".json");

    public static StudioCatalog LoadCatalog(string clientFolder, Action<double>? progress = null) => StudioCatalog.Load(clientFolder, progress);

    public StudioRow? Find(string korean) => _byKorean.GetValueOrDefault(korean);

    public IReadOnlyList<StudioRow> Search(string? query, StudioFilter filter, StudioKind? kind = null)
    {
        var terms = (query ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var found = new List<StudioRow>();
        foreach (var row in _rows)
        {
            if (kind is { } wanted && row.Kind != wanted || !Passes(row, filter) || !terms.All(term => Matches(row, term)) || filter == StudioFilter.Problems && !HasProblem(row))
            {
                continue;
            }

            found.Add(row);
        }

        return found;
    }

    public WindowScene? Scene(StudioWindow window) => _boxes is null ? null : StudioScene.Resolve(window, _boxes, _catalog);

    public void SetLayout(string ucf, string key, int value)
    {
        _layout.Set(ucf, key, value);
        _layout.Save();
        _boxes?.Invalidate();
    }

    public int SetSite(string site, int value)
    {
        var code = ClientCode.Find(site) ?? throw new TranslatorException(TranslatorMessages.StudioUnknownLine);
        var clamped = code.Clamp(value);
        _layout.Set(ClientCode.File, site, clamped);
        _layout.Save();
        _boxes?.Invalidate();
        return clamped;
    }

    public bool ResetLayout(StudioWindow window)
    {
        ArgumentNullException.ThrowIfNull(window);
        var cleared = window.Ucf.Length > 0 && _layout.Clear(window.Ucf);
        foreach (var site in window.Sites)
        {
            cleared |= _layout.Remove(ClientCode.File, site);
        }

        if (cleared)
        {
            _layout.Save();
            _boxes?.Invalidate();
        }

        return cleared;
    }

    public bool ResetLayout(string ucf)
    {
        var cleared = _layout.Clear(ucf);
        if (cleared)
        {
            _layout.Save();
            _boxes?.Invalidate();
        }

        return cleared;
    }

    public IReadOnlyList<LineProblem> Check(string korean, string text) => LineCheck.Check(korean, text, Language, _byKorean.GetValueOrDefault(korean)?.FixedBuffer == true);

    public IReadOnlyList<StudioWidth> TooLong(StudioRow row, string text)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(text);
        var result = new List<StudioWidth>();
        if (_font is null || _boxes is null)
        {
            return result;
        }

        var measured = -1;
        foreach (var location in row.Where)
        {
            if (_boxes.Find(location) is not { } box)
            {
                continue;
            }

            measured = measured >= 0 ? measured : _font.Measure(text, Language.CodePage);
            if (measured > box.Width && !result.Any(item => item.Ucf == box.Ucf && item.Key == box.Key))
            {
                result.Add(new StudioWidth(measured, box.Width, box.Ucf, box.Key));
            }
        }

        return result;
    }

    public StudioSaveResult Save(string korean, string text)
    {
        ArgumentNullException.ThrowIfNull(korean);
        ArgumentNullException.ThrowIfNull(text);
        if (!_byKorean.TryGetValue(korean, out var row))
        {
            throw new TranslatorException(TranslatorMessages.StudioUnknownLine);
        }

        var problems = Check(korean, text);
        if (problems.Count > 0)
        {
            return new StudioSaveResult(false, problems, []);
        }

        row.Own = string.Equals(text, row.BuiltIn, StringComparison.Ordinal) ? null : text;
        Write();
        return new StudioSaveResult(true, [], TooLong(row, text));
    }

    public bool Revert(string korean)
    {
        if (!_byKorean.TryGetValue(korean, out var row) || row.Own is null)
        {
            return false;
        }

        row.Own = null;
        Write();
        return true;
    }

    public void Export(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        WriteFile(path, OwnEntries());
    }

    public StudioImportResult Import(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        Dictionary<string, string> incoming;
        try
        {
            using var stream = File.OpenRead(path);
            using var document = JsonDocument.Parse(stream);
            if (document.RootElement.ValueKind != JsonValueKind.Object || !document.RootElement.TryGetProperty("entries", out var entries) || entries.ValueKind != JsonValueKind.Object)
            {
                throw new TranslatorException(TranslatorMessages.StudioNotAPack, path);
            }

            if (document.RootElement.TryGetProperty("language", out var language) && language.GetString() is { Length: > 0 } id && !string.Equals(id, Language.Id, StringComparison.OrdinalIgnoreCase))
            {
                throw new TranslatorException(TranslatorMessages.StudioOtherLanguage, id, Language.Id);
            }

            incoming = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var property in entries.EnumerateObject())
            {
                if (property.Value.ValueKind == JsonValueKind.String && property.Value.GetString() is { } value)
                {
                    incoming[property.Name] = value;
                }
            }
        }
        catch (JsonException)
        {
            throw new TranslatorException(TranslatorMessages.StudioNotAPack, path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new TranslatorException(TranslatorMessages.StudioNotAPack, path);
        }

        var imported = 0;
        var same = 0;
        var rejected = new List<(string, IReadOnlyList<LineProblem>)>();
        var changed = false;
        foreach (var (korean, text) in incoming)
        {
            if (!_byKorean.TryGetValue(korean, out var row))
            {
                row = AddNew(korean);
            }

            if (string.Equals(row.Current, text, StringComparison.Ordinal))
            {
                same++;
                continue;
            }

            var problems = Check(korean, text);
            if (problems.Count > 0)
            {
                rejected.Add((korean, problems));
                continue;
            }

            row.Own = string.Equals(text, row.BuiltIn, StringComparison.Ordinal) ? null : text;
            imported++;
            changed = true;
        }

        if (changed)
        {
            Write();
        }

        return new StudioImportResult(imported, same, rejected);
    }

    public bool HasProblem(StudioRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return row.Current is { } text && (Check(row.Korean, text).Count > 0 || TooLong(row, text).Count > 0);
    }

    private static bool Passes(StudioRow row, StudioFilter filter) => filter switch
    {
        StudioFilter.Own => row.HasOwn,
        StudioFilter.Untranslated => row.Current is null,
        StudioFilter.NoBuiltIn => row.BuiltIn is null,
        _ => true,
    };

    private static Dictionary<string, string> ReadOwn(string path)
    {
        var entries = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!File.Exists(path))
        {
            return entries;
        }

        try
        {
            using var stream = File.OpenRead(path);
            foreach (var (korean, text) in TranslationPack.Read(stream, string.Empty).Entries)
            {
                entries[korean] = text;
            }
        }
        catch (JsonException)
        {
            throw new TranslatorException(TranslatorMessages.StudioNotAPack, path);
        }

        return entries;
    }

    private static bool Matches(StudioRow row, string term)
    {
        var comparison = StringComparison.OrdinalIgnoreCase;
        if (row.Korean.Contains(term, comparison) || row.Current?.Contains(term, comparison) == true || row.BuiltIn?.Contains(term, comparison) == true || row.Own?.Contains(term, comparison) == true)
        {
            return true;
        }

        return row.Where.Any(location => location.Name.Contains(term, comparison) || location.Key.Contains(term, comparison) || (location.Name + "." + location.Key).Contains(term, comparison));
    }

    private void Add(string korean, TranslationPack builtIn, Dictionary<string, string> own, TranslationPack english, int count, IReadOnlyList<StudioLocation> where, bool fixedBuffer = false)
    {
        var built = builtIn.Find(korean);
        var row = new StudioRow(korean, built, own.GetValueOrDefault(korean) is { } mine && !string.Equals(mine, built, StringComparison.Ordinal) ? mine : null, built is null ? english.Find(korean) : null, count, where, fixedBuffer);
        _byKorean[korean] = row;
        _rows.Add(row);
    }

    private StudioRow AddNew(string korean)
    {
        var row = new StudioRow(korean, null, null, null, 0, []);
        _byKorean[korean] = row;
        _rows.Add(row);
        return row;
    }

    private SortedDictionary<string, string> OwnEntries()
    {
        var entries = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var row in _rows)
        {
            if (row.Own is { } text)
            {
                entries[row.Korean] = text;
            }
        }

        return entries;
    }

    private void Write()
    {
        var entries = OwnEntries();
        if (entries.Count == 0)
        {
            if (File.Exists(OwnPath))
            {
                File.Delete(OwnPath);
            }

            return;
        }

        WriteFile(OwnPath, entries);
    }

    private void WriteFile(string path, SortedDictionary<string, string> entries)
    {
        var folder = Path.GetDirectoryName(Path.GetFullPath(path))!;
        Directory.CreateDirectory(folder);
        var staged = path + ".tmp";
        try
        {
            using (var stream = new FileStream(staged, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, new Dictionary<string, object> { ["language"] = Language.Id, ["entries"] = entries }, JsonOptions);
            }

            File.Move(staged, path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new TranslatorException(TranslatorMessages.WriteFailed, path, ex.Message);
        }
        finally
        {
            if (File.Exists(staged))
            {
                File.Delete(staged);
            }
        }
    }
}
