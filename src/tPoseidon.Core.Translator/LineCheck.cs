using System.Text;
using System.Text.RegularExpressions;
using tPoseidon.Core.Common;

namespace tPoseidon.Core.Translator;

public enum LineProblemKind
{
    Empty,
    Hangul,
    Tags,
    FormatCodes,
    Escapes,
    LineBreaks,
    CodePage,
    FixedBuffer,
    NotApplied,
}

public sealed record LineProblem(LineProblemKind Kind, string Detail)
{
    public string Text() => TranslatorMessages.Text(Key(Kind), Detail);

    public static string Key(LineProblemKind kind) => kind switch
    {
        LineProblemKind.Empty => TranslatorMessages.CheckEmpty,
        LineProblemKind.Hangul => TranslatorMessages.CheckHangul,
        LineProblemKind.Tags => TranslatorMessages.CheckTags,
        LineProblemKind.FormatCodes => TranslatorMessages.CheckFormatCodes,
        LineProblemKind.Escapes => TranslatorMessages.CheckEscapes,
        LineProblemKind.LineBreaks => TranslatorMessages.CheckLineBreaks,
        LineProblemKind.CodePage => TranslatorMessages.CheckCodePage,
        LineProblemKind.FixedBuffer => TranslatorMessages.CheckFixedBuffer,
        _ => TranslatorMessages.CheckNotApplied,
    };
}

public static partial class LineCheck
{
    [GeneratedRegex(@"<[^<>]*>", RegexOptions.CultureInvariant)]
    private static partial Regex TagPattern();

    [GeneratedRegex(@"%[-+ #0]*[0-9]*(?:\.[0-9]+)?[hlI]*[diouxXeEfgGcsSp%]", RegexOptions.CultureInvariant)]
    private static partial Regex FormatPattern();

    [GeneratedRegex(@"\\[nrt\\]", RegexOptions.CultureInvariant)]
    private static partial Regex EscapePattern();

    public const int MinimumBufferBytes = 6;

    public static int BufferLimit(string korean)
    {
        ArgumentNullException.ThrowIfNull(korean);
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        return Math.Max(Encoding.GetEncoding(ClientLanguage.Korean.CodePage).GetByteCount(korean), MinimumBufferBytes);
    }

    public static IReadOnlyList<LineProblem> Check(string korean, string text, ClientLanguage language, bool fixedBuffer = false)
    {
        ArgumentNullException.ThrowIfNull(korean);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(language);
        var problems = new List<LineProblem>();
        if (string.IsNullOrWhiteSpace(text))
        {
            problems.Add(new LineProblem(LineProblemKind.Empty, string.Empty));
            return problems;
        }

        if (HasHangul(text))
        {
            problems.Add(new LineProblem(LineProblemKind.Hangul, string.Empty));
        }

        if (!Sorted(Matches(TagPattern(), korean)).SequenceEqual(Sorted(Matches(TagPattern(), text)), StringComparer.Ordinal))
        {
            problems.Add(new LineProblem(LineProblemKind.Tags, string.Join(' ', Matches(TagPattern(), korean))));
        }

        if (!Matches(FormatPattern(), korean).SequenceEqual(Matches(FormatPattern(), text), StringComparer.Ordinal))
        {
            problems.Add(new LineProblem(LineProblemKind.FormatCodes, string.Join(' ', Matches(FormatPattern(), korean))));
        }

        if (!Sorted(Matches(EscapePattern(), korean)).SequenceEqual(Sorted(Matches(EscapePattern(), text)), StringComparer.Ordinal))
        {
            problems.Add(new LineProblem(LineProblemKind.Escapes, string.Join(' ', Matches(EscapePattern(), korean))));
        }

        if (Breaks(korean) != Breaks(text))
        {
            problems.Add(new LineProblem(LineProblemKind.LineBreaks, Breaks(korean).ToString(System.Globalization.CultureInfo.InvariantCulture)));
        }

        if (!language.IsKorean && Unencodable(text, language.CodePage) is { Length: > 0 } bad)
        {
            problems.Add(new LineProblem(LineProblemKind.CodePage, bad));
        }

        if (fixedBuffer && !language.IsKorean && Unencodable(text, language.CodePage).Length == 0)
        {
            var limit = BufferLimit(korean);
            var size = Encoding.GetEncoding(language.CodePage).GetByteCount(text);
            if (size > limit)
            {
                problems.Add(new LineProblem(LineProblemKind.FixedBuffer, size.ToString(System.Globalization.CultureInfo.InvariantCulture) + " > " + limit.ToString(System.Globalization.CultureInfo.InvariantCulture)));
            }
        }

        if (problems.Count == 0 && TextRules.Shipped(korean, text) is null)
        {
            problems.Add(new LineProblem(LineProblemKind.NotApplied, string.Empty));
        }

        return problems;
    }

    public static bool HasHangul(string text)
    {
        foreach (var character in text)
        {
            if (character is >= '\uAC00' and <= '\uD7A3' or >= '\u1100' and <= '\u11FF' or >= '\u3130' and <= '\u318F')
            {
                return true;
            }
        }

        return false;
    }

    public static string Unencodable(string text, int codePage)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var encoding = Encoding.GetEncoding(codePage, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
        var builder = new StringBuilder();
        for (var i = 0; i < text.Length; i++)
        {
            var length = char.IsHighSurrogate(text[i]) && i + 1 < text.Length ? 2 : 1;
            var piece = text.Substring(i, length);
            i += length - 1;
            try
            {
                encoding.GetBytes(piece);
            }
            catch (EncoderFallbackException)
            {
                if (builder.Length < 12 && builder.ToString().IndexOf(piece, StringComparison.Ordinal) < 0)
                {
                    builder.Append(piece);
                }
            }
        }

        return builder.ToString();
    }

    private static List<string> Matches(Regex pattern, string text) => [.. pattern.Matches(text).Select(match => match.Value)];

    private static List<string> Sorted(List<string> values)
    {
        values.Sort(StringComparer.Ordinal);
        return values;
    }

    private static int Breaks(string text) => text.Count(character => character == '\n');
}
