using System.Globalization;
using System.Text;

namespace tPoseidon.Core.Translator;

public static class UcfText
{
    public static string Decode(byte[] bytes) => Encoding.Latin1.GetString(bytes);

    public static byte[] Encode(string text) => Encoding.Latin1.GetBytes(text);

    public static Dictionary<string, int> Read(byte[] bytes) => UiBoxes.Parse(Decode(bytes));

    public static byte[] Patch(byte[] original, IReadOnlyDictionary<string, int> edits)
    {
        ArgumentNullException.ThrowIfNull(original);
        ArgumentNullException.ThrowIfNull(edits);
        if (edits.Count == 0)
        {
            return original;
        }

        var text = Decode(original);
        var done = new HashSet<string>(StringComparer.Ordinal);
        var builder = new StringBuilder(text.Length + 64);
        var start = 0;
        while (start < text.Length)
        {
            var end = text.IndexOf('\n', start);
            var next = end < 0 ? text.Length : end + 1;
            var line = text[start..next];
            var at = line.IndexOf('=', StringComparison.Ordinal);
            if (at > 0 && edits.TryGetValue(line[..at].Trim(), out var value))
            {
                var tail = line.EndsWith("\r\n", StringComparison.Ordinal) ? "\r\n" : line.EndsWith('\n') ? "\n" : string.Empty;
                builder.Append(line, 0, at + 1).Append(' ').Append(value.ToString(CultureInfo.InvariantCulture)).Append(tail);
                done.Add(line[..at].Trim());
            }
            else
            {
                builder.Append(line);
            }

            start = next;
        }

        var newline = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        foreach (var (key, value) in edits.Where(pair => !done.Contains(pair.Key)).OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            if (builder.Length > 0 && builder[^1] != '\n')
            {
                builder.Append(newline);
            }

            builder.Append(key).Append("\t= ").Append(value.ToString(CultureInfo.InvariantCulture)).Append(newline);
        }

        return Encode(builder.ToString());
    }
}
