using System.Text.Json;

namespace tPoseidon.Core.Translator;

public enum ImageTextAlign
{
    Center,
    Left,
    Right,
}

public enum ImageTextBackground
{
    Blend,
    Left,
    Right,
    Diagonal,
    Surround,
    Clear,
}

public sealed record ImageTextEntry(string File, int Image, int X, int Y, int Width, int Height, string Korean, string Where, uint Fill, uint? Outline, ImageTextAlign Align, ImageTextBackground Background = ImageTextBackground.Blend, int Threshold = 56, int Inset = 0, int Size = 0, bool Wrap = false, string? Twin = null, int Min = 0, bool Top = false)
{
    public string Location => File + "#" + Image;
}

public static class ImageTextCatalog
{
    public const string ResourceName = "ImageTexts.json";

    public static IReadOnlyList<ImageTextEntry> Known()
    {
        using var stream = typeof(ImageTextCatalog).Assembly.GetManifestResourceStream(ResourceName)!;
        return Read(stream);
    }

    public static IReadOnlyList<ImageTextEntry> Read(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        using var document = JsonDocument.Parse(stream);
        var entries = new List<ImageTextEntry>();
        foreach (var item in document.RootElement.EnumerateArray())
        {
            var file = item.GetProperty("file").GetString()!;
            var korean = item.GetProperty("k").GetString()!;
            var where = item.TryGetProperty("where", out var place) ? place.GetString() ?? string.Empty : string.Empty;
            var box = item.GetProperty("box");
            var align = item.TryGetProperty("align", out var side) ? Enum.Parse<ImageTextAlign>(side.GetString()!, true) : ImageTextAlign.Center;
            var background = item.TryGetProperty("bg", out var model) ? Enum.Parse<ImageTextBackground>(model.GetString()!, true) : ImageTextBackground.Blend;
            var threshold = item.TryGetProperty("thr", out var limit) ? limit.GetInt32() : 56;
            var inset = item.TryGetProperty("inset", out var margin) ? margin.GetInt32() : 0;
            var size = item.TryGetProperty("size", out var largest) ? largest.GetInt32() : 0;
            var wrap = item.TryGetProperty("wrap", out var lines) && lines.GetBoolean();
            var twin = item.TryGetProperty("twin", out var other) ? other.GetString() : null;
            var least = item.TryGetProperty("min", out var smallest) ? smallest.GetInt32() : 0;
            var top = item.TryGetProperty("top", out var upper) && upper.GetBoolean();
            var fill = Color(item.GetProperty("fill").GetString()!);
            uint? outline = item.TryGetProperty("outline", out var edge) && edge.ValueKind == JsonValueKind.String ? Color(edge.GetString()!) : null;
            foreach (var image in item.GetProperty("images").EnumerateArray())
            {
                var style = item.TryGetProperty("styles", out var styles) && styles.TryGetProperty(image.GetInt32().ToString(System.Globalization.CultureInfo.InvariantCulture), out var own) ? own : default;
                var ownFill = style.ValueKind == JsonValueKind.Object && style.TryGetProperty("fill", out var f) ? Color(f.GetString()!) : fill;
                var ownOutline = style.ValueKind == JsonValueKind.Object && style.TryGetProperty("outline", out var o) ? (o.ValueKind == JsonValueKind.String ? Color(o.GetString()!) : (uint?)null) : outline;
                entries.Add(new ImageTextEntry(file, image.GetInt32(), box[0].GetInt32(), box[1].GetInt32(), box[2].GetInt32(), box[3].GetInt32(), korean, where, ownFill, ownOutline, align, background, threshold, inset, size, wrap, twin, least, top));
            }
        }

        return entries;
    }

    private static uint Color(string text) => uint.Parse(text.TrimStart('#'), System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture);
}
