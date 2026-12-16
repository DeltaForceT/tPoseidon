using System.Text;

namespace tPoseidon.Core.Translator;

public sealed class CodePageMapper
{
    private static readonly Dictionary<int, string> Fallbacks = BuildFallbacks();
    private static readonly Dictionary<int, string> Folds = LoadFolds();

    private readonly Encoding _encoding;
    private readonly Dictionary<int, string?> _cache = [];

    public CodePageMapper(int codePage)
    {
        CodePage = codePage;
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        _encoding = Encoding.GetEncoding(codePage, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
    }

    public int CodePage { get; }

    public IReadOnlyDictionary<int, int> Mapped => _mapped;

    public IReadOnlyDictionary<int, int> Unmapped => _unmapped;

    private readonly Dictionary<int, int> _mapped = [];
    private readonly Dictionary<int, int> _unmapped = [];

    public string Map(string text)
    {
        var ascii = true;
        foreach (var character in text)
        {
            if (character >= 0x80)
            {
                ascii = false;
                break;
            }
        }

        if (ascii)
        {
            return text;
        }

        var builder = new StringBuilder(text.Length);
        for (var i = 0; i < text.Length; i++)
        {
            var value = char.ConvertToUtf32(text, i);
            if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length)
            {
                i++;
            }

            builder.Append(MapRune(value));
        }

        return builder.ToString();
    }

    public string MapRune(int value)
    {
        if (value < 0x80)
        {
            return ((char)value).ToString();
        }

        if (!_cache.TryGetValue(value, out var resolved))
        {
            resolved = Resolve(value);
            _cache[value] = resolved;
        }

        var original = char.ConvertFromUtf32(value);
        if (resolved is null)
        {
            _unmapped[value] = _unmapped.GetValueOrDefault(value) + 1;
            return original;
        }

        if (!string.Equals(resolved, original, StringComparison.Ordinal))
        {
            _mapped[value] = _mapped.GetValueOrDefault(value) + 1;
        }

        return resolved;
    }

    private string? Resolve(int value)
    {
        var text = char.ConvertFromUtf32(value);
        if (Encodes(text))
        {
            return text;
        }

        if (Fallbacks.TryGetValue(value, out var fallback) && Encodes(fallback))
        {
            return fallback;
        }

        return Folds.TryGetValue(value, out var folded) && Encodes(folded) ? folded : null;
    }

    private bool Encodes(string text)
    {
        try
        {
            return string.Equals(_encoding.GetString(_encoding.GetBytes(text)), text, StringComparison.Ordinal);
        }
        catch (Exception ex) when (ex is EncoderFallbackException or DecoderFallbackException)
        {
            return false;
        }
    }

    private static Dictionary<int, string> LoadFolds()
    {
        var table = new Dictionary<int, string>();
        using var stream = typeof(CodePageMapper).Assembly.GetManifestResourceStream("AsciiFolds.txt")!;
        using var reader = new StreamReader(stream, Encoding.UTF8);
        while (reader.ReadLine() is { Length: > 5 } line)
        {
            table[int.Parse(line.AsSpan(0, 4), System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture)] = line[5..];
        }

        return table;
    }

    private static Dictionary<int, string> BuildFallbacks()
    {
        var table = new Dictionary<int, string>();
        void Add(string characters, string replacement)
        {
            foreach (var character in characters)
            {
                table[character] = replacement;
            }
        }

        Add("\u2190\u25C0\u25C4\u2B05\u21D0", "<-");
        Add("\u2192\u25B6\u25BA\u27A1\u21D2\u279C\u2794", "->");
        Add("\u2191\u25B2\u25B3\u2B06\u21D1", "^");
        Add("\u2193\u25BC\u25BD\u2B07\u21D3", "v");
        Add("\u2194\u21D4", "<->");
        Add("\u266A\u266B\u266C\u2669\u266D\u266F", "~");
        Add("\u301C\uFF5E\u223C\u2053", "~");
        Add("\u2018\u2019\u201A\u201B\u2032\u00B4\u0060", "'");
        Add("\u201C\u201D\u201E\u201F\u2033\u300C\u300D\u300E\u300F\u300A\u300B", "\"");
        Add("\u2013\u2014\u2212\u2015\u2500", "-");
        Add("\u2026\u22EF", "...");
        Add("\u2022\u2023\u25CF\u25CB\u25CE\u25A0\u25A1\u25C6\u25C7\u25A3\u25AA\u25AB\u2605\u2606\u2736\u2741", "*");
        Add("\u2665\u2661\u2764\u2763", "*");
        Add("\u203B", "*");
        Add("\u00A0\u2002\u2003\u2009\u200A\u3000\u200B", " ");
        Add("\u2713\u2714", "v");
        Add("\u2715\u2716\u00D7", "x");
        Add("\u00A1", "!");
        Add("\u00BF", "?");
        Add("\u2103", "C");
        Add("\u2122", "(TM)");
        Add("\u00A9", "(c)");
        Add("\u00AE", "(R)");
        Add("\u2460", "1");
        Add("\u2461", "2");
        Add("\u2462", "3");
        Add("\u2463", "4");
        Add("\u2464", "5");
        Add("\u2465", "6");
        Add("\u2466", "7");
        Add("\u2467", "8");
        Add("\u2468", "9");
        Add("\u2469", "10");
        for (var digit = 0; digit <= 9; digit++)
        {
            table[0x2080 + digit] = digit.ToString(System.Globalization.CultureInfo.InvariantCulture);
            table[0x2070 + digit] = digit.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        table[0x00B9] = "1";
        table[0x00B2] = "2";
        table[0x00B3] = "3";
        table[0x2074] = "4";
        table[0x2075] = "5";
        table[0x2076] = "6";
        table[0x2077] = "7";
        table[0x2078] = "8";
        table[0x2079] = "9";
        return table;
    }
}
