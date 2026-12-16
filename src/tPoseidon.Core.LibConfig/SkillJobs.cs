using System.Text;

namespace tPoseidon.Core.LibConfig;

public static class SkillJobs
{
    public const string AllJobs = "*";

    private static readonly string[] AllAliases =
    [
        "allcharacters", "alloccupation", "alloccupations", "alljob", "alljobs", "all", "everyone", "모든직업", "모든캐릭터", "전체", "전직업", "trickster",
    ];

    public static IReadOnlyList<string> Parse(string? text, IReadOnlyDictionary<string, string> aliases)
    {
        ArgumentNullException.ThrowIfNull(aliases);
        if (string.IsNullOrWhiteSpace(text))
        {
            return [];
        }

        var open = text.IndexOf('[', StringComparison.Ordinal);
        var cleaned = open >= 0 ? text[..open] : text;
        var jobs = new List<string>();
        foreach (var part in cleaned.Split([',', '/', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var key = Normalize(part);
            if (key.Length == 0 || key.All(character => character == '.'))
            {
                continue;
            }

            if (AllAliases.Contains(key, StringComparer.Ordinal))
            {
                return [AllJobs];
            }

            var name = aliases.TryGetValue(key, out var known) ? known : part.Trim();
            if (!jobs.Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                jobs.Add(name);
            }
        }

        return jobs;
    }

    public static string Normalize(string text)
    {
        var builder = new StringBuilder(text.Length);
        foreach (var character in text)
        {
            if (!char.IsWhiteSpace(character) && character != '-' && character != '_')
            {
                builder.Append(char.ToLowerInvariant(character));
            }
        }

        return builder.ToString();
    }

    public static IReadOnlyDictionary<string, string> Aliases(IEnumerable<(string Raw, string Translated)> jobs)
    {
        ArgumentNullException.ThrowIfNull(jobs);
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (raw, translated) in jobs)
        {
            var name = string.IsNullOrWhiteSpace(translated) ? raw.Trim() : translated.Trim();
            if (name.Length == 0)
            {
                continue;
            }

            map.TryAdd(Normalize(name), name);
            if (!string.IsNullOrWhiteSpace(raw))
            {
                map.TryAdd(Normalize(raw), name);
            }
        }

        return map;
    }

    public static bool Matches(IReadOnlyList<string> jobs, string wanted) =>
        jobs.Count > 0 && (jobs.Contains(AllJobs, StringComparer.Ordinal) || jobs.Contains(wanted, StringComparer.OrdinalIgnoreCase));

    public static string Join(IReadOnlyList<string> jobs, string allText) =>
        jobs.Count == 0 ? string.Empty : jobs.Contains(AllJobs, StringComparer.Ordinal) ? allText : string.Join(", ", jobs);
}
