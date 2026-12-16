using System.Text;
using System.Text.RegularExpressions;

namespace tPoseidon.Core.Translator;

public static partial class TextRules
{
    public const char Backslash = '\\';

    [GeneratedRegex(@"%[-+ #0-9.]*[A-Za-z]", RegexOptions.CultureInvariant)]
    private static partial Regex SpecifierPattern();

    [GeneratedRegex(@"<\s*(/?)\s*([A-Za-z0-9_]+)[^>]*>", RegexOptions.CultureInvariant)]
    private static partial Regex TagPattern();

    [GeneratedRegex(@"[0-9]+", RegexOptions.CultureInvariant)]
    private static partial Regex NumberPattern();

    public static bool IsHangul(int value) => value is >= 0x3131 and <= 0x318E or >= 0xAC00 and <= 0xD7A3;

    public static bool IsCjk(int value) => value is >= 0x3000 and <= 0x30FF or >= 0x3400 and <= 0x9FFF or >= 0xF900 and <= 0xFAFF or >= 0xFF00 and <= 0xFFEF;

    public static bool HasHangul(ReadOnlySpan<char> text)
    {
        foreach (var character in text)
        {
            if (IsHangul(character))
            {
                return true;
            }
        }

        return false;
    }

    public static bool HasCjk(ReadOnlySpan<char> text)
    {
        foreach (var character in text)
        {
            if (IsCjk(character))
            {
                return true;
            }
        }

        return false;
    }

    public static bool HasHangulBytes(ReadOnlySpan<byte> utf8)
    {
        for (var i = 0; i + 2 < utf8.Length; i++)
        {
            var lead = utf8[i];
            if (lead < 0xE3)
            {
                continue;
            }

            if (lead is >= 0xEA and <= 0xED)
            {
                return true;
            }

            if (lead == 0xE3 && utf8[i + 1] is >= 0x84 and <= 0x86)
            {
                return true;
            }
        }

        return false;
    }

    public static bool IsStorable(string text)
    {
        foreach (var character in text)
        {
            if (character is '\r' or '\n' or '\0' || character < ' ' && character != '\t' || character is '\uFFFE' or '\uFFFF' or '\uFFFD')
            {
                return false;
            }
        }

        return !text.Contains("]]>", StringComparison.Ordinal);
    }

    public static bool SamePlaceholders(string source, string candidate)
    {
        var left = SpecifierPattern().Matches(source);
        var right = SpecifierPattern().Matches(candidate);
        if (left.Count != right.Count)
        {
            return false;
        }

        for (var i = 0; i < left.Count; i++)
        {
            if (!string.Equals(left[i].Value, right[i].Value, StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    public static bool SameMarkup(string source, string candidate)
    {
        var left = TagPattern().Matches(source);
        var right = TagPattern().Matches(candidate);
        if (left.Count != right.Count)
        {
            return false;
        }

        for (var i = 0; i < left.Count; i++)
        {
            if (!string.Equals(left[i].Groups[1].Value + left[i].Groups[2].Value, right[i].Groups[1].Value + right[i].Groups[2].Value, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        return true;
    }

    public static bool SameNumbers(string source, string candidate)
    {
        var left = NumberPattern().Matches(source).Select(match => match.Value.TrimStart('0')).Order(StringComparer.Ordinal).ToList();
        var right = NumberPattern().Matches(candidate).Select(match => match.Value.TrimStart('0')).Order(StringComparer.Ordinal).ToList();
        return left.SequenceEqual(right, StringComparer.Ordinal);
    }

    public static string? Compatible(string source, string candidate, bool cjkAllowed, out string reason)
    {
        reason = string.Empty;
        if (string.IsNullOrWhiteSpace(candidate))
        {
            reason = "empty";
            return null;
        }

        if (HasHangul(candidate) || !cjkAllowed && HasCjk(candidate))
        {
            reason = "foreign-text";
            return null;
        }

        if (candidate.Contains("&#", StringComparison.Ordinal) || candidate.Contains("??", StringComparison.Ordinal))
        {
            reason = "damaged";
            return null;
        }

        var merged = MergeCommands(source, candidate);
        if (merged is null)
        {
            reason = "commands";
            return null;
        }

        if (!SamePlaceholders(source, merged))
        {
            reason = "placeholders";
            return null;
        }

        if (!SameMarkup(source, merged))
        {
            reason = "markup";
            return null;
        }

        if (!SameNumbers(source, merged))
        {
            reason = "numbers";
            return null;
        }

        merged = Tidy(merged);
        if (!IsStorable(merged))
        {
            reason = "unstorable";
            return null;
        }

        return merged;
    }

    public static string Tidy(string text)
    {
        var replaced = text.Replace('`', '\'').Replace('\u00B4', '\'');
        if (!replaced.Contains("  ", StringComparison.Ordinal))
        {
            return replaced;
        }

        var start = 0;
        while (start < replaced.Length && replaced[start] == ' ')
        {
            start++;
        }

        var end = replaced.Length;
        while (end > start && replaced[end - 1] == ' ')
        {
            end--;
        }

        var builder = new StringBuilder(replaced.Length);
        builder.Append(replaced, 0, start);
        var inTag = false;
        for (var i = start; i < end; i++)
        {
            var character = replaced[i];
            inTag = character == '<' || inTag && character != '>';
            if (character == ' ' && !inTag && i > start && replaced[i - 1] == ' ')
            {
                continue;
            }

            builder.Append(character);
        }

        builder.Append(replaced, end, replaced.Length - end);
        return builder.ToString();
    }

    public static string? MergeCommands(string source, string candidate)
    {
        if (source.IndexOf(Backslash, StringComparison.Ordinal) < 0 && candidate.IndexOf(Backslash, StringComparison.Ordinal) < 0)
        {
            return candidate;
        }

        var from = source.Split(Backslash);
        var to = candidate.Split(Backslash);
        if (from.Length != to.Length)
        {
            return null;
        }

        var builder = new StringBuilder(candidate.Length + 16);
        for (var i = 0; i < from.Length; i++)
        {
            if (i > 0)
            {
                builder.Append(Backslash);
            }

            builder.Append(HasHangul(from[i]) ? to[i] : from[i]);
        }

        return builder.ToString();
    }

    public static string? Shipped(string source, string? candidate)
    {
        if (string.IsNullOrWhiteSpace(candidate) || HasHangul(candidate) || !IsStorable(candidate) || !SamePlaceholders(source, candidate))
        {
            return null;
        }

        return candidate;
    }
}
