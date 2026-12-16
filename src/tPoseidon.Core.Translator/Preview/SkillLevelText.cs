using System.Globalization;
using System.Text.RegularExpressions;

namespace tPoseidon.Core.Translator.Preview;

public static partial class SkillLevelText
{
    public const char LineBreak = '|';
    public const string LevelTag = "skill.Lv";
    public const string NameTag = "skill.Name";
    public const string InvocationPrefix = "ii.";
    private const string FloatFormat = "0.00";

    [GeneratedRegex(@"<(?:/?contents|([A-Za-z_][A-Za-z0-9_.]*)\s*/)>", RegexOptions.CultureInvariant)]
    private static partial Regex TagPattern();

    public static IReadOnlyList<string> Lines(string template, int level, Func<string, string?> invocation, Func<string, string?>? action = null, string? name = null)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(invocation);
        var filled = System.Net.WebUtility.HtmlDecode(TagPattern().Replace(template, match => Fill(match.Groups[1].Value, level, invocation, action, name)));
        return [.. filled.Split(LineBreak).Select(line => line.Trim()).Where(line => line.Length > 0)];
    }

    private static string Fill(string tag, int level, Func<string, string?> invocation, Func<string, string?>? action, string? name)
    {
        if (tag.Length == 0)
        {
            return string.Empty;
        }

        if (tag == NameTag)
        {
            return name ?? string.Empty;
        }

        if (tag == LevelTag)
        {
            return level.ToString(CultureInfo.InvariantCulture);
        }

        var found = tag.StartsWith(InvocationPrefix, StringComparison.Ordinal) ? invocation(tag[InvocationPrefix.Length..]) : action?.Invoke(tag);
        if (found is not { } raw)
        {
            return string.Empty;
        }

        var value = raw.Trim();
        return value.Contains('.', StringComparison.Ordinal) && double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number.ToString(FloatFormat, CultureInfo.InvariantCulture) : value;
    }
}
