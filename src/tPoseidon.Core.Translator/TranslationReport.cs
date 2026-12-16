using System.Globalization;
using System.Text;
using System.Text.Json;

namespace tPoseidon.Core.Translator;

public enum TextLayer
{
    Shipped,
    English,
    Untranslated,
}

public sealed class UntranslatedString
{
    public required string Korean { get; init; }

    public required string Location { get; init; }

    public int Count { get; set; }
}

public sealed class TranslationReport
{
    public string Language { get; set; } = string.Empty;

    public int CodePage { get; set; }

    public int Tables { get; set; }

    public int TextColumns { get; set; }

    public long KoreanCells { get; set; }

    public long ShippedCells { get; set; }

    public long EnglishCells { get; set; }

    public long UntranslatedCells { get; set; }

    public long SkippedCells { get; set; }

    public Dictionary<string, long> ShippedRejected { get; } = new(StringComparer.Ordinal);

    public Dictionary<int, long> MappedCharacters { get; } = [];

    public Dictionary<int, long> UnmappedCharacters { get; } = [];

    public Dictionary<string, UntranslatedString> Untranslated { get; } = new(StringComparer.Ordinal);

    public List<TextFileOutcome> TextFiles { get; } = [];

    public List<ExeOutcome> ExeFiles { get; } = [];

    public Dictionary<string, ExeRejection> ExeTooLong { get; } = new(StringComparer.Ordinal);

    public Dictionary<string, double> Seconds { get; } = new(StringComparer.Ordinal);

    public long TranslatedCells => ShippedCells + EnglishCells;

    public double Percent(long cells) => KoreanCells == 0 ? 0 : 100.0 * cells / KoreanCells;

    public void Count(TextLayer layer)
    {
        switch (layer)
        {
            case TextLayer.Shipped:
                ShippedCells++;
                break;
            case TextLayer.English:
                EnglishCells++;
                break;
            default:
                UntranslatedCells++;
                break;
        }
    }

    public void NoteUntranslated(string korean, string location)
    {
        if (Untranslated.TryGetValue(korean, out var found))
        {
            found.Count++;
            return;
        }

        Untranslated[korean] = new UntranslatedString { Korean = korean, Location = location, Count = 1 };
    }

    public void MergeCharacters(CodePageMapper mapper)
    {
        ArgumentNullException.ThrowIfNull(mapper);
        foreach (var (value, count) in mapper.Mapped)
        {
            MappedCharacters[value] = MappedCharacters.GetValueOrDefault(value) + count;
        }

        foreach (var (value, count) in mapper.Unmapped)
        {
            UnmappedCharacters[value] = UnmappedCharacters.GetValueOrDefault(value) + count;
        }
    }

    public string ToText()
    {
        var text = new StringBuilder();
        text.AppendLine(CultureInfo.InvariantCulture, $"Language: {Language} (code page {CodePage})");
        text.AppendLine(CultureInfo.InvariantCulture, $"Tables: {Tables}, text columns: {TextColumns}");
        text.AppendLine(CultureInfo.InvariantCulture, $"Korean text cells: {KoreanCells}");
        text.AppendLine(CultureInfo.InvariantCulture, $"  from the shipped wording: {ShippedCells} ({Percent(ShippedCells):F2} %)");
        text.AppendLine(CultureInfo.InvariantCulture, $"  from the English fallback: {EnglishCells} ({Percent(EnglishCells):F2} %)");
        text.AppendLine(CultureInfo.InvariantCulture, $"  left in Korean: {UntranslatedCells} ({Percent(UntranslatedCells):F2} %), {Untranslated.Count} distinct strings");
        text.AppendLine(CultureInfo.InvariantCulture, $"Skipped cells (not CDATA): {SkippedCells}");
        AppendCounts(text, "Shipped candidates rejected", ShippedRejected);
        foreach (var (name, seconds) in Seconds)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"Time {name}: {seconds:F1} s");
        }

        text.AppendLine();
        text.AppendLine("Characters mapped to a near equivalent:");
        foreach (var (value, count) in MappedCharacters.OrderByDescending(item => item.Value))
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"  U+{value:X4} {char.ConvertFromUtf32(value)} x{count}");
        }

        text.AppendLine("Characters not in the code page and without an equivalent:");
        foreach (var (value, count) in UnmappedCharacters.OrderByDescending(item => item.Value))
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"  U+{value:X4} {char.ConvertFromUtf32(value)} x{count}");
        }

        text.AppendLine();
        text.AppendLine("Other text files:");
        foreach (var file in TextFiles)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"  {file.Path}: {file.Status}, lines changed {file.LinesChanged}, lines left {file.LinesLeft}");
        }

        text.AppendLine();
        text.AppendLine("Program texts:");
        foreach (var file in ExeFiles)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"  {file.Path}: {file.Status}, translated {file.Edited}, too long {file.TooLong}, no wording {file.NoWording}");
        }

        foreach (var item in ExeTooLong.Values.OrderBy(entry => entry.Korean, StringComparer.Ordinal))
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"  too long for its space (needs {item.Needed} bytes, has {item.Capacity}): {item.Korean} -> {item.Text}");
        }

        text.AppendLine();
        text.AppendLine("Korean text left untranslated (count, table.column, text):");
        foreach (var item in Untranslated.Values.OrderByDescending(entry => entry.Count).ThenBy(entry => entry.Korean, StringComparer.Ordinal))
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"{item.Count}\t{item.Location}\t{item.Korean}");
        }

        return text.ToString();
    }

    public string ToJson()
    {
        using var stream = new MemoryStream();
        using (var json = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            json.WriteStartObject();
            json.WriteString("language", Language);
            json.WriteNumber("codePage", CodePage);
            json.WriteNumber("tables", Tables);
            json.WriteNumber("textColumns", TextColumns);
            json.WriteNumber("koreanCells", KoreanCells);
            json.WriteNumber("shippedCells", ShippedCells);
            json.WriteNumber("englishCells", EnglishCells);
            json.WriteNumber("untranslatedCells", UntranslatedCells);
            json.WriteNumber("untranslatedDistinct", Untranslated.Count);
            json.WriteNumber("skippedCells", SkippedCells);
            json.WriteNumber("programTextsTranslated", ExeFiles.Count == 0 ? 0 : ExeFiles.Max(file => file.Edited));
            json.WriteNumber("programTextsTooLong", ExeTooLong.Count);
            json.WriteStartObject("seconds");
            foreach (var (name, seconds) in Seconds)
            {
                json.WriteNumber(name, Math.Round(seconds, 2));
            }

            json.WriteEndObject();
            json.WriteStartArray("unmappedCharacters");
            foreach (var (value, count) in UnmappedCharacters)
            {
                json.WriteStartObject();
                json.WriteString("character", char.ConvertFromUtf32(value));
                json.WriteNumber("count", count);
                json.WriteEndObject();
            }

            json.WriteEndArray();
            json.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static void AppendCounts(StringBuilder text, string title, Dictionary<string, long> counts)
    {
        if (counts.Count == 0)
        {
            return;
        }

        text.AppendLine(title + ":");
        foreach (var (reason, count) in counts.OrderByDescending(item => item.Value))
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"  {reason}: {count}");
        }
    }
}

public sealed record TextFileOutcome(string Path, string Status, int LinesChanged, int LinesLeft);

public sealed record ExeOutcome(string Path, string Status, int Edited, int TooLong, int NoWording);
