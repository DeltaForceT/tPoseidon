using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace tPoseidon.Core.Translator;

public enum TextPlace
{
    Title,
    Box,
    List,
}

public sealed record WindowArt(string Nri, string Animation, string X, string Y, string? Span = null);

public sealed record WindowText(string Table, Regex Name, TextPlace Place, string? X, string? Y, string? Width, string? Height, string? WidthSite = null, IReadOnlyList<string>? Also = null, string Format = "{0}");

public sealed record StudioWindow(string Id, string Ucf, string Width, string Height, bool Frame, IReadOnlyList<WindowArt> Art, IReadOnlyList<WindowText> Texts, bool Plain = false)
{
    public static IReadOnlyList<StudioWindow> Shipped()
    {
        using var stream = typeof(StudioWindow).Assembly.GetManifestResourceStream("StudioWindows.json")!;
        return Read(stream);
    }

    public static IReadOnlyList<StudioWindow> Read(Stream stream)
    {
        using var document = JsonDocument.Parse(stream);
        return
        [
            .. document.RootElement.EnumerateArray().Select(item => new StudioWindow(
                item.GetProperty("id").GetString()!,
                item.GetProperty("ucf").GetString()!,
                item.GetProperty("width").GetString()!,
                item.GetProperty("height").GetString()!,
                item.GetProperty("frame").GetBoolean(),
                [.. item.GetProperty("art").EnumerateArray().Select(art => new WindowArt(art.GetProperty("nri").GetString()!, art.GetProperty("animation").GetString()!, art.GetProperty("x").GetString()!, art.GetProperty("y").GetString()!, art.TryGetProperty("span", out var span) ? span.GetString() : null))],
                [.. item.GetProperty("texts").EnumerateArray().Select(Text)],
                item.TryGetProperty("plain", out var plain) && plain.GetBoolean())),
        ];
    }

    public IEnumerable<string> Sites => Texts.Where(text => text.WidthSite is not null).Select(text => text.WidthSite!).Distinct(StringComparer.Ordinal);

    public IEnumerable<BoxRule> WidthRules() => Texts.Where(text => text.Width is not null && LayoutExpr.IsKey(text.Width) || text.WidthSite is not null).Select(text => new BoxRule(text.Table, text.Name, Ucf, text.Width ?? string.Empty, text.WidthSite));

    private static WindowText Text(JsonElement item)
    {
        string? Optional(string name) => item.TryGetProperty(name, out var value) ? value.GetString() : null;
        var place = item.GetProperty("place").GetString();
        return new WindowText(
            item.GetProperty("table").GetString()!,
            new Regex(item.GetProperty("name").GetString()!, RegexOptions.CultureInvariant),
            string.Equals(place, "title", StringComparison.Ordinal) ? TextPlace.Title : string.Equals(place, "list", StringComparison.Ordinal) ? TextPlace.List : TextPlace.Box,
            Optional("x"),
            Optional("y"),
            Optional("w"),
            Optional("h"),
            Optional("wSite"),
            item.TryGetProperty("also", out var also) ? [.. also.EnumerateArray().Select(name => name.GetString()!)] : null,
            Optional("format") ?? "{0}");
    }
}
