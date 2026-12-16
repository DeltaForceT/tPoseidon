using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using tPoseidon.Core.Common;

namespace tPoseidon.Core.Translator;

public sealed record TextFileEntry(string Path, string Encoding, string Kind);

public sealed record TextFilePlan(string Key, byte[]? Bytes, TextFileOutcome Outcome);

public static partial class TextFileTranslator
{
    private const int LongestFragment = 120;

    private static readonly JsonSerializerOptions JsonOptions = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    [GeneratedRegex("\"name\": \"([^\"]*)\"", RegexOptions.CultureInvariant)]
    private static partial Regex NamePattern();

    public static IReadOnlyList<TextFileEntry> Known()
    {
        using var stream = typeof(TextFileTranslator).Assembly.GetManifestResourceStream("TextFiles.json")!;
        using var document = JsonDocument.Parse(stream);
        return [.. document.RootElement.EnumerateArray().Select(item => new TextFileEntry(item.GetProperty("path").GetString()!, item.GetProperty("encoding").GetString()!, item.GetProperty("kind").GetString()!))];
    }

    public static TextFilePlan Translate(TextFileEntry entry, byte[] original, Func<string, string?> lookup)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(original);
        ArgumentNullException.ThrowIfNull(lookup);
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var strict = entry.Encoding.Equals("utf-8", StringComparison.OrdinalIgnoreCase)
            ? new UTF8Encoding(false, true)
            : Encoding.GetEncoding(CodePageOf(entry.Encoding), EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
        string text;
        try
        {
            text = strict.GetString(original);
            if (!strict.GetBytes(text).AsSpan().SequenceEqual(original))
            {
                return Unreadable(entry);
            }
        }
        catch (DecoderFallbackException)
        {
            return Unreadable(entry);
        }

        var mapper = new CodePageMapper(strict.CodePage);
        var changed = 0;
        var left = 0;
        string result;
        if (entry.Kind == "json-name")
        {
            result = NamePattern().Replace(text, match =>
            {
                var name = JsonSerializer.Deserialize<string>("\"" + match.Groups[1].Value + "\"")!;
                if (!TextRules.HasHangul(name))
                {
                    return match.Value;
                }

                if (lookup(name) is not { } english)
                {
                    left++;
                    return match.Value;
                }

                changed++;
                return "\"name\": " + JsonSerializer.Serialize(mapper.Map(english), JsonOptions);
            });
        }
        else
        {
            var lines = text.Split('\n');
            for (var i = 0; i < lines.Length; i++)
            {
                if (!TextRules.HasHangul(lines[i]))
                {
                    continue;
                }

                var translated = TranslateLine(lines[i], lookup, mapper);
                if (TextRules.HasHangul(translated))
                {
                    left++;
                }

                if (!string.Equals(translated, lines[i], StringComparison.Ordinal))
                {
                    changed++;
                    lines[i] = translated;
                }
            }

            result = string.Join('\n', lines);
        }

        if (changed == 0)
        {
            return new TextFilePlan(entry.Path, null, new TextFileOutcome(entry.Path, "unchanged", 0, left));
        }

        try
        {
            return new TextFilePlan(entry.Path, strict.GetBytes(result), new TextFileOutcome(entry.Path, "translated", changed, left));
        }
        catch (EncoderFallbackException)
        {
            return Unreadable(entry);
        }
    }

    public static string TranslateLine(string line, Func<string, string?> lookup, CodePageMapper mapper)
    {
        var builder = new StringBuilder(line.Length);
        var i = 0;
        while (i < line.Length)
        {
            if (!TextRules.IsHangul(line[i]) || i > 0 && TextRules.IsHangul(line[i - 1]))
            {
                builder.Append(line[i]);
                i++;
                continue;
            }

            var found = -1;
            string? replacement = null;
            var limit = Math.Min(line.Length, i + LongestFragment);
            for (var end = limit; end > i; end--)
            {
                if (end < line.Length && TextRules.IsHangul(line[end]))
                {
                    continue;
                }

                if (lookup(line[i..end]) is { } english)
                {
                    found = end;
                    replacement = english;
                    break;
                }
            }

            if (found < 0)
            {
                builder.Append(line[i]);
                i++;
                continue;
            }

            builder.Append(mapper.Map(replacement!));
            i = found;
        }

        return builder.ToString();
    }

    private static int CodePageOf(string name) => name.StartsWith("cp", StringComparison.OrdinalIgnoreCase) && int.TryParse(name.AsSpan(2), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var page) ? page : Encoding.GetEncoding(name).CodePage;

    private static TextFilePlan Unreadable(TextFileEntry entry) => new(entry.Path, null, new TextFileOutcome(entry.Path, "unreadable", 0, 0));
}
