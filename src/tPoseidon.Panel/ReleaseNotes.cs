using System.Text;
using System.Text.RegularExpressions;

namespace tPoseidon.Panel;

public sealed record ReleaseNote(string Version, string? Post, string? Changes)
{
    public string Title => Post is not null && MarkdownDocument.Parse(Post).Title is { } title ? title : Loc.F(Str.GroupWindowTposeidon, Version);
}

public static partial class ReleaseNotes
{
    public static IReadOnlyList<(string Version, string Body)> ChangelogSections(string changelog)
    {
        ArgumentNullException.ThrowIfNull(changelog);
        var sections = new List<(string, string)>();
        string? version = null;
        var body = new StringBuilder();
        foreach (var raw in changelog.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                Flush();
                version = line[3..].Trim();
                continue;
            }

            if (version is not null)
            {
                body.Append(line).Append('\n');
            }
        }

        Flush();
        return sections;

        void Flush()
        {
            if (version is not null)
            {
                sections.Add((version, body.ToString().Trim('\n')));
            }

            body.Clear();
        }
    }

    public static IReadOnlyList<ReleaseNote> Collect(string? changelog, IReadOnlyDictionary<string, string> posts)
    {
        ArgumentNullException.ThrowIfNull(posts);
        var notes = new List<ReleaseNote>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (version, body) in changelog is null ? [] : ChangelogSections(changelog))
        {
            if (seen.Add(version))
            {
                notes.Add(new ReleaseNote(version, posts.TryGetValue(version, out var post) ? post : null, body));
            }
        }

        foreach (var (version, post) in posts)
        {
            if (seen.Add(version))
            {
                notes.Add(new ReleaseNote(version, post, null));
            }
        }

        notes.Sort((a, b) => CompareVersions(b.Version, a.Version));
        return notes;
    }

    public static int CompareVersions(string a, string b)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        var left = Numbers(a);
        var right = Numbers(b);
        for (var i = 0; i < Math.Max(left.Length, right.Length); i++)
        {
            var x = i < left.Length ? left[i] : 0;
            var y = i < right.Length ? right[i] : 0;
            if (x != y)
            {
                return x.CompareTo(y);
            }
        }

        return string.CompareOrdinal(a, b);

        static int[] Numbers(string version)
        {
            var core = version.Split('-', 2)[0];
            return core.Split('.').Select(part => int.TryParse(part, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : 0).ToArray();
        }
    }

    public static string FromForumPost(string post)
    {
        ArgumentNullException.ThrowIfNull(post);
        var output = new StringBuilder();
        var titled = false;
        foreach (var raw in post.Split('\n'))
        {
            var line = raw.TrimEnd('\r').Trim();
            if (line.Equals("[LIST]", StringComparison.OrdinalIgnoreCase) || line.Equals("[/LIST]", StringComparison.OrdinalIgnoreCase))
            {
                output.Append('\n');
                continue;
            }

            if (HeadingLine().Match(line) is { Success: true } heading)
            {
                output.Append(titled ? "## " : "# ").Append(Inline(heading.Groups["text"].Value).Trim()).Append("\n\n");
                titled = true;
                continue;
            }

            if (line.StartsWith("[*]", StringComparison.Ordinal))
            {
                output.Append("- ").Append(Inline(line[3..]).Trim()).Append('\n');
                continue;
            }

            output.Append(Inline(line)).Append('\n');
        }

        return Regex.Replace(output.ToString(), "\n{3,}", "\n\n").Trim('\n') + "\n";
    }

    private static string Inline(string text)
    {
        text = UrlWithText().Replace(text, "[${text}](${url})");
        text = BareUrlTag().Replace(text, Loc.T(Str.ReleaseNotesUrl));
        text = Bold().Replace(text, "**");
        text = Italic().Replace(text, "*");
        return Decoration().Replace(text, string.Empty);
    }

    [GeneratedRegex(@"^(\[(size|color)=[^\]]*\]|\[b\])+(?<text>[^\[]+)(\[/(size|color|b)\])+$", RegexOptions.IgnoreCase)]
    private static partial Regex HeadingLine();

    [GeneratedRegex(@"\[url=(?<url>[^\]]+)\](?<text>.*?)\[/url\]", RegexOptions.IgnoreCase)]
    private static partial Regex UrlWithText();

    [GeneratedRegex(@"\[url\](?<url>.*?)\[/url\]", RegexOptions.IgnoreCase)]
    private static partial Regex BareUrlTag();

    [GeneratedRegex(@"\[/?b\]", RegexOptions.IgnoreCase)]
    private static partial Regex Bold();

    [GeneratedRegex(@"\[/?i\]", RegexOptions.IgnoreCase)]
    private static partial Regex Italic();

    [GeneratedRegex(@"\[/?(size|color|u|center)(=[^\]]*)?\]", RegexOptions.IgnoreCase)]
    private static partial Regex Decoration();
}

public enum MarkdownBlockKind
{
    Heading,
    Paragraph,
    Bullet,
    Numbered,
    Rule,
}

public sealed record MarkdownBlock(MarkdownBlockKind Kind, int Level, string Text, string Marker = "");

public enum MarkdownSpanKind
{
    Text,
    Bold,
    Italic,
    Code,
    Link,
}

public sealed record MarkdownSpan(MarkdownSpanKind Kind, string Text, string? Url = null, bool Strong = false);

public sealed partial class MarkdownDocument
{
    private MarkdownDocument(IReadOnlyList<MarkdownBlock> blocks)
    {
        Blocks = blocks;
    }

    public IReadOnlyList<MarkdownBlock> Blocks { get; }

    public string? Title => Blocks.FirstOrDefault(b => b.Kind == MarkdownBlockKind.Heading && b.Level == 1)?.Text;

    public static MarkdownDocument Parse(string markdown)
    {
        ArgumentNullException.ThrowIfNull(markdown);
        var blocks = new List<MarkdownBlock>();
        var paragraph = new StringBuilder();
        MarkdownBlock? item = null;
        foreach (var raw in markdown.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            var trimmed = line.Trim();
            if (trimmed.Length == 0)
            {
                Flush();
                continue;
            }

            if (HeadingLine().Match(trimmed) is { Success: true } heading)
            {
                Flush();
                blocks.Add(new MarkdownBlock(MarkdownBlockKind.Heading, heading.Groups["hashes"].Length, heading.Groups["text"].Value.Trim()));
                continue;
            }

            if (trimmed is "---" or "***" or "___")
            {
                Flush();
                blocks.Add(new MarkdownBlock(MarkdownBlockKind.Rule, 0, string.Empty));
                continue;
            }

            if (ListLine().Match(line) is { Success: true } list)
            {
                Flush();
                var indent = list.Groups["indent"].Value.Replace("\t", "    ", StringComparison.Ordinal).Length / 2;
                var marker = list.Groups["marker"].Value;
                var numbered = char.IsDigit(marker[0]);
                item = new MarkdownBlock(numbered ? MarkdownBlockKind.Numbered : MarkdownBlockKind.Bullet, indent, list.Groups["text"].Value.Trim(), numbered ? marker : string.Empty);
                continue;
            }

            if (item is not null)
            {
                item = item with { Text = item.Text + " " + trimmed };
                continue;
            }

            if (paragraph.Length > 0)
            {
                paragraph.Append(' ');
            }

            paragraph.Append(trimmed);
        }

        Flush();
        return new MarkdownDocument(blocks);

        void Flush()
        {
            if (item is not null)
            {
                blocks.Add(item);
                item = null;
            }

            if (paragraph.Length > 0)
            {
                blocks.Add(new MarkdownBlock(MarkdownBlockKind.Paragraph, 0, paragraph.ToString()));
                paragraph.Clear();
            }
        }
    }

    public static IReadOnlyList<MarkdownSpan> Spans(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var spans = new List<MarkdownSpan>();
        Walk(text, false, spans);
        return spans;
    }

    private static void Walk(string text, bool strong, List<MarkdownSpan> spans)
    {
        var plain = new StringBuilder();
        var i = 0;
        while (i < text.Length)
        {
            var rest = text.AsSpan(i);
            if (rest.StartsWith("**") && text.IndexOf("**", i + 2, StringComparison.Ordinal) is var boldEnd and > 0 && boldEnd > i + 2)
            {
                FlushPlain();
                var inner = text[(i + 2)..boldEnd];
                var before = spans.Count;
                Walk(inner, true, spans);
                for (var k = before; k < spans.Count; k++)
                {
                    if (spans[k].Kind == MarkdownSpanKind.Text)
                    {
                        spans[k] = spans[k] with { Kind = MarkdownSpanKind.Bold };
                    }
                }

                i = boldEnd + 2;
                continue;
            }

            if (rest[0] == '`' && text.IndexOf('`', i + 1) is var codeEnd and > 0)
            {
                FlushPlain();
                spans.Add(new MarkdownSpan(MarkdownSpanKind.Code, text[(i + 1)..codeEnd], Strong: strong));
                i = codeEnd + 1;
                continue;
            }

            if (rest[0] == '[' && LinkAt().Match(text, i) is { Success: true } link && link.Index == i)
            {
                FlushPlain();
                spans.Add(new MarkdownSpan(MarkdownSpanKind.Link, link.Groups["text"].Value, link.Groups["url"].Value, strong));
                i += link.Length;
                continue;
            }

            if ((rest[0] == '*' || rest[0] == '_') && (i == 0 || !char.IsLetterOrDigit(text[i - 1])) && text.IndexOf(rest[0], i + 1) is var italicEnd and > 0 && italicEnd > i + 1 && !char.IsWhiteSpace(text[i + 1]))
            {
                FlushPlain();
                spans.Add(new MarkdownSpan(MarkdownSpanKind.Italic, text[(i + 1)..italicEnd], Strong: strong));
                i = italicEnd + 1;
                continue;
            }

            if (rest.StartsWith("http://") || rest.StartsWith("https://"))
            {
                FlushPlain();
                var end = i;
                while (end < text.Length && !char.IsWhiteSpace(text[end]))
                {
                    end++;
                }

                while (end > i && ".,;:)!?".Contains(text[end - 1], StringComparison.Ordinal))
                {
                    end--;
                }

                var url = text[i..end];
                spans.Add(new MarkdownSpan(MarkdownSpanKind.Link, url, url, strong));
                i = end;
                continue;
            }

            plain.Append(rest[0]);
            i++;
        }

        FlushPlain();

        void FlushPlain()
        {
            if (plain.Length > 0)
            {
                spans.Add(new MarkdownSpan(MarkdownSpanKind.Text, plain.ToString(), Strong: strong));
                plain.Clear();
            }
        }
    }

    [GeneratedRegex(@"^(?<hashes>#{1,6})\s+(?<text>.+)$")]
    private static partial Regex HeadingLine();

    [GeneratedRegex(@"^(?<indent>[ \t]*)(?<marker>[-*+]|\d+[.)])\s+(?<text>.*)$")]
    private static partial Regex ListLine();

    [GeneratedRegex(@"\[(?<text>[^\]]+)\]\((?<url>[^)\s]+)\)")]
    private static partial Regex LinkAt();
}

public static class WhatsNewFiles
{
    public const string Folder = "whats-new";
    public const string ChangelogName = "CHANGELOG.md";

    public static IReadOnlyList<ReleaseNote> Load(string root)
    {
        ArgumentNullException.ThrowIfNull(root);
        var posts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var folder = Path.Combine(root, Folder);
        try
        {
            if (Directory.Exists(folder))
            {
                foreach (var file in Directory.EnumerateFiles(folder, "*.md"))
                {
                    if (TryRead(file) is { } post)
                    {
                        posts[Path.GetFileNameWithoutExtension(file)] = post;
                    }
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            posts.Clear();
        }

        return ReleaseNotes.Collect(TryRead(Path.Combine(root, ChangelogName)), posts);
    }

    private static string? TryRead(string path)
    {
        try
        {
            return File.Exists(path) && File.ReadAllText(path) is { Length: > 0 } text ? text : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}

public static class WhatsNewTrigger
{
    public static bool IsDue(PanelPreferences preferences, string currentVersion, bool setUp, int noteCount)
    {
        ArgumentNullException.ThrowIfNull(preferences);
        return preferences.ShowWhatsNew
            && setUp
            && noteCount > 0
            && !string.Equals(preferences.LastSeenVersion, currentVersion, StringComparison.Ordinal);
    }

    public static bool Settle(PanelPreferences preferences, string currentVersion, bool setUp, int noteCount)
    {
        ArgumentNullException.ThrowIfNull(preferences);
        var due = IsDue(preferences, currentVersion, setUp, noteCount);
        var silent = !preferences.ShowWhatsNew || !setUp;
        if ((due || silent) && !string.Equals(preferences.LastSeenVersion, currentVersion, StringComparison.Ordinal))
        {
            preferences.LastSeenVersion = currentVersion;
            preferences.TrySave();
        }

        return due;
    }
}
