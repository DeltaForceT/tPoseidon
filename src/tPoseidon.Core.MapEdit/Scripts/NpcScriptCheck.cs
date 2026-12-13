using System.Text.RegularExpressions;
using tPoseidon.Core.Game.Scripting.Library;

namespace tPoseidon.Core.MapEdit.Scripts;

public sealed record NpcScriptIssue(int Line, int Column, string Message);

public static partial class NpcScriptCheck
{
    public const string SourceName = "npc.tscript";

    public static IReadOnlyList<NpcScriptIssue> Validate(string source, IReadOnlySet<string>? reservedCommands = null, IReadOnlyList<ScriptSource>? extras = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        var result = ScriptLoader.Load([new ScriptSource(SourceName, source), .. extras ?? []], reservedCommands);
        var issues = new List<NpcScriptIssue>();
        foreach (var error in result.Errors)
        {
            if (extras is { Count: > 0 } && !error.StartsWith(SourceName + ":", StringComparison.Ordinal)) continue;
            var match = Located().Match(error);
            if (match.Success)
            {
                issues.Add(new NpcScriptIssue(int.Parse(match.Groups["line"].Value), match.Groups["column"].Success ? int.Parse(match.Groups["column"].Value) : 1, match.Groups["text"].Value));
            }
            else
            {
                issues.Add(new NpcScriptIssue(1, 1, error));
            }
        }

        return issues;
    }

    [GeneratedRegex(@"^[^:]+:(?<line>\d+)(?::(?<column>\d+))?: (?<text>.*)$", RegexOptions.Singleline)]
    private static partial Regex Located();
}
