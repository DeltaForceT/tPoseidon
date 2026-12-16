using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace tPoseidon.Core.Translator;

public sealed record BoxRule(string Table, Regex Name, string Ucf, string Width, string? Site = null);

public sealed record UiBox(int Width, string Ucf, string Key);

public sealed class UiBoxes
{
    private readonly string _dataFolder;
    private readonly IReadOnlyList<BoxRule> _rules;
    private readonly Dictionary<string, Dictionary<string, int>?> _files = new(StringComparer.OrdinalIgnoreCase);
    private readonly Lazy<Dictionary<string, string>> _index;

    private readonly LayoutEdits _edits;

    public UiBoxes(string clientFolder, IReadOnlyList<BoxRule>? rules = null, LayoutEdits? edits = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(clientFolder);
        _dataFolder = KrSourceCheck.DataPath(clientFolder);
        _rules = rules ?? Shipped();
        _edits = edits ?? LayoutEdits.None;
        _index = new Lazy<Dictionary<string, string>>(IndexFiles);
    }

    public static IReadOnlyList<BoxRule> Shipped()
    {
        using var stream = typeof(UiBoxes).Assembly.GetManifestResourceStream("TextBoxes.json")!;
        using var document = JsonDocument.Parse(stream);
        return
        [
            .. document.RootElement.EnumerateArray().Select(item => new BoxRule(
                item.GetProperty("table").GetString()!,
                new Regex(item.GetProperty("name").GetString()!, RegexOptions.CultureInvariant),
                item.GetProperty("ucf").GetString()!,
                item.GetProperty("width").GetString()!)),
            .. StudioWindow.Shipped().SelectMany(window => window.WidthRules()),
        ];
    }

    public UiBox? Find(StudioLocation location)
    {
        ArgumentNullException.ThrowIfNull(location);
        foreach (var rule in _rules)
        {
            if (!string.Equals(rule.Table, location.Table, StringComparison.Ordinal) || !string.Equals(location.Column, "Value", StringComparison.Ordinal))
            {
                continue;
            }

            var match = rule.Name.Match(location.Key);
            if (!match.Success)
            {
                continue;
            }

            if (rule.Site is not null)
            {
                return SiteWidth(rule.Site) is { } shared ? new UiBox(shared, ClientCode.File, rule.Site) : null;
            }

            var key = match.Result(rule.Width);
            if (Read(rule.Ucf) is { } values && values.TryGetValue(key, out var width) && width > 0)
            {
                return new UiBox(width, rule.Ucf, key);
            }
        }

        return null;
    }

    public int? SiteWidth(string site)
    {
        if (_edits.For(ClientCode.File).TryGetValue(site, out var edited))
        {
            return edited;
        }

        return ClientCode.Find(site)?.Original;
    }

    public void Invalidate() => _files.Clear();

    public static Dictionary<string, int> Parse(string text)
    {
        var values = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            var at = line.IndexOf('=', StringComparison.Ordinal);
            if (at <= 0)
            {
                continue;
            }

            var key = line[..at].Trim();
            if (int.TryParse(line[(at + 1)..].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value))
            {
                values[key] = value;
            }
        }

        return values;
    }

    public Dictionary<string, int>? Read(string ucf)
    {
        if (_files.TryGetValue(ucf, out var known))
        {
            return known;
        }

        Dictionary<string, int>? values = null;
        if (_index.Value.TryGetValue(Path.GetFileName(ucf), out var path))
        {
            try
            {
                Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
                values = Parse(Encoding.GetEncoding(949).GetString(File.ReadAllBytes(path)));
                foreach (var (key, value) in _edits.For(ucf))
                {
                    values[key] = value;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                values = null;
            }
        }

        _files[ucf] = values;
        return values;
    }

    private Dictionary<string, string> IndexFiles()
    {
        var index = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!Directory.Exists(_dataFolder))
        {
            return index;
        }

        foreach (var path in Directory.EnumerateFiles(_dataFolder, "*.ucf", SearchOption.AllDirectories))
        {
            index.TryAdd(Path.GetFileName(path), path);
        }

        return index;
    }
}
