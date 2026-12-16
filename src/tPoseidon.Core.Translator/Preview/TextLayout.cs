using System.Text;
using System.Text.RegularExpressions;
using tPoseidon.Core.Common;

namespace tPoseidon.Core.Translator.Preview;

public sealed record LaidLine(int Y, string Text, int Width);

public sealed record LaidText(IReadOnlyList<LaidLine> Lines, int Width, int Height, int LineHeight, IReadOnlyList<PreviewWarning> Warnings)
{
    public int Count => Lines.Count;
}

public static partial class TextLayout
{
    public const int LinePitch = 15;
    public const int BufferBytes = 1023;

    [GeneratedRegex(@"<[^<>]*>", RegexOptions.CultureInvariant)]
    private static partial Regex TagPattern();

    public static LaidText Wrap(string text, FaceChoice face, int width, string where, int lineHeight = LinePitch)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(face);
        var warnings = new List<PreviewWarning>();
        var lines = new List<(StringBuilder Text, int Width)>();
        var current = new StringBuilder();
        var x = 0;
        var widest = 0;
        var spaceWidth = face.Width(" ");
        var stopped = false;

        void Break()
        {
            lines.Add((current, x));
            current = new StringBuilder();
            x = 0;
        }

        foreach (var paragraph in text.Replace("\r", string.Empty, StringComparison.Ordinal).Split('\n'))
        {
            foreach (var word in paragraph.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                if (stopped)
                {
                    break;
                }

                var wordWidth = face.Width(word);
                if (width - x - 1 < wordWidth && wordWidth <= width && x > 0)
                {
                    Break();
                }

                var split = false;
                foreach (var piece in Pieces(word))
                {
                    var advance = face.Width(piece);
                    if (width - x - 1 < advance)
                    {
                        if (x > 0)
                        {
                            Break();
                            split = true;
                        }
                        else
                        {
                            stopped = true;
                            warnings.Add(new PreviewWarning(PreviewWarningKind.LineTooWide, where, advance.ToString(System.Globalization.CultureInfo.InvariantCulture) + " > " + width.ToString(System.Globalization.CultureInfo.InvariantCulture)));
                            break;
                        }
                    }

                    current.Append(piece);
                    x += advance;
                    widest = Math.Max(widest, x);
                }

                if (split && wordWidth > width)
                {
                    warnings.Add(new PreviewWarning(PreviewWarningKind.WordTooWide, where, word));
                }

                if (!stopped)
                {
                    current.Append(' ');
                    x += spaceWidth;
                }
            }

            Break();
        }

        if (lines.Count > 1 && lines[^1].Text.Length == 0)
        {
            lines.RemoveAt(lines.Count - 1);
        }

        var laid = new List<LaidLine>();
        for (var i = 0; i < lines.Count; i++)
        {
            var shown = lines[i].Text.ToString().TrimEnd(' ');
            laid.Add(new LaidLine(i * lineHeight, shown, shown.Length == 0 ? 0 : face.Width(shown)));
        }

        if (laid.Count == 0)
        {
            laid.Add(new LaidLine(0, string.Empty, 0));
        }

        return new LaidText(laid, widest + 1, laid.Count * lineHeight + 1, lineHeight, warnings);
    }

    public static IEnumerable<PreviewWarning> Literal(string text, string where)
    {
        ArgumentNullException.ThrowIfNull(text);
        foreach (Match tag in TagPattern().Matches(text))
        {
            yield return new PreviewWarning(PreviewWarningKind.LiteralTag, where, tag.Value);
        }
    }

    public static PreviewWarning? Buffer(string text, int codePage, string where)
    {
        ArgumentNullException.ThrowIfNull(text);
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var size = Encoding.GetEncoding(codePage, EncoderFallback.ReplacementFallback, DecoderFallback.ReplacementFallback).GetByteCount(text);
        return size > BufferBytes ? new PreviewWarning(PreviewWarningKind.BufferFull, where, size.ToString(System.Globalization.CultureInfo.InvariantCulture) + " > " + BufferBytes.ToString(System.Globalization.CultureInfo.InvariantCulture)) : null;
    }

    public static IEnumerable<PreviewWarning> Checks(string? original, string text, ClientLanguage? language, string where)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (original is null || language is null)
        {
            yield break;
        }

        foreach (var problem in LineCheck.Check(original, text, language).Where(item => item.Kind is not (LineProblemKind.NotApplied or LineProblemKind.Empty)))
        {
            yield return new PreviewWarning(PreviewWarningKind.Check, where, problem.Text());
        }
    }

    private static IEnumerable<string> Pieces(string word)
    {
        for (var i = 0; i < word.Length; i++)
        {
            var length = char.IsHighSurrogate(word[i]) && i + 1 < word.Length ? 2 : 1;
            yield return word.Substring(i, length);
            i += length - 1;
        }
    }
}
