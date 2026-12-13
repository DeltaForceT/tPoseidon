namespace tPoseidon.Hosting.GameMaster;

internal static class HelpText
{
    private static readonly string Indent = new(' ', 23);

    public static IEnumerable<string> Lines(string text) => text.Split('\n').Select(line => Indent + line);

    public static IReadOnlyList<string> Join(params IEnumerable<string>[] parts) => parts.SelectMany(part => part).ToList();
}
