using System.Globalization;

namespace tPoseidon.Core.MapEdit.Scripts;

public sealed record OriginalMessage(int No, string Text);

public sealed record OriginalImport(IReadOnlyList<NpcBlock> Body, int HandedBack, int Pages);

public static class OriginalDialogue
{
    public const char Separator = '\\';
    public const string ExitCommand = "Exit";
    public const int MaximumDepth = 8;

    public static OriginalImport Import(IReadOnlyList<OriginalMessage> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (rows.Count == 0) return new OriginalImport([], 0, 0);
        var byNumber = rows.GroupBy(row => row.No).ToDictionary(group => group.Key, group => group.First().Text);
        var opener = byNumber.ContainsKey(1) ? 1 : byNumber.Keys.Min();
        var state = new State(byNumber);
        var body = Page(state, opener, [], 0);
        return new OriginalImport(body, state.HandedBack, state.Visited.Count);
    }

    public static (string Text, IReadOnlyList<(string Label, string Command)> Links) Split(string message)
    {
        ArgumentNullException.ThrowIfNull(message);
        var parts = message.Split(Separator);
        var links = new List<(string, string)>();
        for (var i = 1; i + 1 < parts.Length; i += 2)
        {
            if (parts[i] is "*" or "@" or "") continue;
            links.Add((parts[i], parts[i + 1]));
        }
        return (parts[0], links);
    }

    private sealed class State(Dictionary<int, string> pages)
    {
        public Dictionary<int, string> Pages { get; } = pages;

        public HashSet<int> Visited { get; } = [];

        public int HandedBack { get; set; }
    }

    private static List<NpcBlock> Page(State state, int number, HashSet<int> stack, int depth)
    {
        var blocks = new List<NpcBlock>();
        if (!state.Pages.TryGetValue(number, out var message) || depth > MaximumDepth || stack.Contains(number))
        {
            state.HandedBack++;
            blocks.Add(new FallbackBlock());
            return blocks;
        }

        state.Visited.Add(number);
        var (text, links) = Split(message);
        foreach (var line in text.Split(["<br/>", "<br>", "\n"], StringSplitOptions.None))
        {
            blocks.Add(new SayBlock(line.Trim()));
        }

        if (links.Count == 0)
        {
            blocks.Add(new CloseBlock());
            return blocks;
        }

        stack.Add(number);
        var options = new List<MenuOptionBlock>();
        foreach (var (label, command) in links)
        {
            options.Add(new MenuOptionBlock(label, null, Command(state, command, stack, depth)));
        }

        stack.Remove(number);
        blocks.Add(new MenuBlock(options));
        return blocks;
    }

    private static List<NpcBlock> Command(State state, string command, HashSet<int> stack, int depth)
    {
        if (command.Length == 0 || string.Equals(command, ExitCommand, StringComparison.OrdinalIgnoreCase)) return [new EndBlock()];
        if (int.TryParse(command, NumberStyles.None, CultureInfo.InvariantCulture, out var target)) return Page(state, target, stack, depth + 1);
        state.HandedBack++;
        return [new FallbackBlock()];
    }
}
