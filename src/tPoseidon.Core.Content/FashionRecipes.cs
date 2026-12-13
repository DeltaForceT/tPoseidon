using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using tPoseidon.Core.ClientArt;

namespace tPoseidon.Core.Content;

public abstract record FashionRecipe(string Pack, string Output) : MapRecipe(Pack)
{
    public override string Subject => Output;

    public string RelativePath => FashionFiles.PathOf(Pack, Output);
}

public sealed record FashionDyeRecipe(string Pack, string Output, string Base, int First, int Last, ColorChange Change) : FashionRecipe(Pack, Output)
{
    public override string Format => MapRecipeFormats.FashionDye;
}

public sealed record FashionPictureRecipe(string Pack, string Output, string Base, int? Bundle, ColorChange Change) : FashionRecipe(Pack, Output)
{
    public override string Format => MapRecipeFormats.FashionPicture;
}

public sealed record FashionArtRecipe(string Pack, string Output, IReadOnlyList<ClientPicture> Pictures, IReadOnlyList<NriAnimation> Animations) : FashionRecipe(Pack, Output)
{
    public override string Format => MapRecipeFormats.FashionArt;
}

public static partial class FashionFiles
{
    public const string FolderName = "custom";
    public const string DataPrefix = "data\\" + FolderName + "\\";
    public const string PaletteExtension = ".pal";
    public const string PictureExtension = ".nri";

    [GeneratedRegex("^[a-z0-9_-]{1,24}\\.(pal|nri)$", RegexOptions.CultureInvariant)]
    private static partial Regex OutputPattern();

    [GeneratedRegex("^data/[A-Za-z0-9_. /-]{1,100}\\.(pal|nri)$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex BasePattern();

    public static string PathOf(string pack, string output) => $"data/{FolderName}/{pack}/{output}";

    public static string CellOf(string pack, string output) => PathOf(pack, output).Replace('/', '\\');

    public static string BaseOf(string cell)
    {
        ArgumentNullException.ThrowIfNull(cell);
        return cell.Trim().Replace('\\', '/');
    }

    public static bool IsCustom(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return value.Trim().Replace('/', '\\').StartsWith(DataPrefix, StringComparison.OrdinalIgnoreCase);
    }

    public static string KeyOf(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return value.Trim().Replace('\\', '/').ToLowerInvariant();
    }

    public static bool IsOutput(string? name, string extension) => name is not null && OutputPattern().IsMatch(name) && name.EndsWith(extension, StringComparison.Ordinal);

    public static bool IsBase(string? name, string extension) =>
        name is not null && BasePattern().IsMatch(name) && !name.Contains("..", StringComparison.Ordinal) && !name.StartsWith($"data/{FolderName}/", StringComparison.OrdinalIgnoreCase) && name.EndsWith(extension, StringComparison.OrdinalIgnoreCase);
}

public static class FashionRecipes
{
    public const int MaxPictures = FashionSheet.MaxPictures;
    public const int MaxSide = 256;
    private const int MaxAnimations = 64;
    private const int MaxFrames = 128;
    private const int MaxLayers = 8;
    private const int MaxOffset = 1024;
    private const int MaxDelay = 10_000;
    private const int PaletteLength = 768;
    private const ushort Clear = 0x7C1F;

    public static byte[] Build(FashionRecipe recipe, Func<string, byte[]?> clientFile)
    {
        ArgumentNullException.ThrowIfNull(recipe);
        ArgumentNullException.ThrowIfNull(clientFile);
        switch (recipe)
        {
            case FashionDyeRecipe dye:
                var palette = clientFile(dye.Base) ?? throw new MapPatchException(ContentMessages.RecipeBaseMissing, dye.Base);
                if (palette.Length != PaletteLength) throw new MapPatchException(ContentMessages.RecipeFashionBaseBad, dye.Base);
                return dye.Change.ApplyToPalette(palette, dye.First, dye.Last);
            case FashionPictureRecipe picture:
                var file = clientFile(picture.Base) ?? throw new MapPatchException(ContentMessages.RecipeBaseMissing, picture.Base);
                try
                {
                    return Recolor(NriFile.Parse(file), picture.Bundle, picture.Change);
                }
                catch (Exception ex) when (ex is InvalidDataException or ArgumentException)
                {
                    throw new MapPatchException(ContentMessages.RecipeFashionBaseBad, picture.Base);
                }

            case FashionArtRecipe art:
                return NriWriter.Write(art.Pictures, art.Animations);
            default:
                throw new MapPatchException(ContentMessages.RecipeFormatUnknown, recipe.Format);
        }
    }

    public static byte[] Recolor(NriFile file, int? bundle, ColorChange change)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(change);
        var animations = file.Animations;
        if (bundle is { } chosen)
        {
            if (chosen < 0 || chosen >= Math.Max(animations.Count, animations.Count == 0 ? file.ImageCount : 0)) throw new InvalidDataException("The picture file does not have that picture.");
            animations = animations.Count == 0 ? [new NriAnimation("icon", [new NriFrame(50, [new NriLayer(chosen, 0, 0, 0)])])] : [animations[chosen]];
        }

        var used = animations.SelectMany(animation => animation.Frames).SelectMany(frame => frame.Layers).Select(layer => layer.Image).Distinct().Order().ToList();
        var places = used.Select((image, index) => (image, index)).ToDictionary(item => item.image, item => item.index);
        var pictures = change.ApplyTo(used.Select(file.ReadImage).ToList());
        return NriWriter.Write(pictures, animations.Select(animation => animation with { Frames = animation.Frames.Select(frame => frame with { Layers = frame.Layers.Select(layer => layer with { Image = places[layer.Image] }).ToList() }).ToList() }).ToList(), file.Bits == 24 ? 24 : 16);
    }

    public static string Write(FashionRecipe recipe)
    {
        ArgumentNullException.ThrowIfNull(recipe);
        using var stream = new MemoryStream();
        using (var json = new Utf8JsonWriter(stream))
        {
            json.WriteStartObject();
            json.WriteString("format", recipe.Format);
            json.WriteString("recipeVersion", MapRecipeFormats.Version);
            json.WriteString("output", recipe.Output);
            switch (recipe)
            {
                case FashionDyeRecipe dye:
                    json.WriteString("base", dye.Base);
                    json.WriteNumber("first", dye.First);
                    json.WriteNumber("last", dye.Last);
                    WriteChange(json, dye.Change);
                    break;
                case FashionPictureRecipe picture:
                    json.WriteString("base", picture.Base);
                    if (picture.Bundle is { } bundle) json.WriteNumber("bundle", bundle);
                    WriteChange(json, picture.Change);
                    break;
                case FashionArtRecipe art:
                    WriteArt(json, art);
                    break;
                default:
                    throw new ArgumentException(recipe.Format, nameof(recipe));
            }

            json.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    public static string Write(FashionPlacesRecipe recipe)
    {
        ArgumentNullException.ThrowIfNull(recipe);
        using var stream = new MemoryStream();
        using (var json = new Utf8JsonWriter(stream))
        {
            json.WriteStartObject();
            json.WriteString("format", recipe.Format);
            json.WriteString("recipeVersion", MapRecipeFormats.Version);
            json.WriteStartArray("keys");
            foreach (var key in recipe.Keys) json.WriteNumberValue(key);
            json.WriteEndArray();
            json.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static RecipeParseResult ParsePlaces(string pack, JsonElement root)
    {
        if (!root.TryGetProperty("keys", out var list) || list.ValueKind != JsonValueKind.Array || list.GetArrayLength() is < 1 or > FashionPlacesRecipe.MaxKeys) return Fail("keys");
        var keys = new List<uint>();
        foreach (var item in list.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Number || !item.TryGetUInt32(out var key) || key == 0) return Fail("keys");
            keys.Add(key);
        }

        return new RecipeParseResult(new FashionPlacesRecipe(pack, keys), null, []);
    }

    internal static RecipeParseResult Parse(string pack, string format, JsonElement root)
    {
        if (format == MapRecipeFormats.FashionPlaces) return ParsePlaces(pack, root);
        var extension = format == MapRecipeFormats.FashionDye ? FashionFiles.PaletteExtension : FashionFiles.PictureExtension;
        var output = Text(root, "output");
        if (!FashionFiles.IsOutput(output, extension)) return Fail("output");
        if (format == MapRecipeFormats.FashionArt) return ParseArt(pack, output!, root);
        var source = Text(root, "base");
        if (!FashionFiles.IsBase(source, extension)) return Fail("base");
        if (!ReadChange(root, out var change)) return Fail("color");
        if (format == MapRecipeFormats.FashionDye)
        {
            if (!Number(root, "first", 0, 255, out var first) || !Number(root, "last", first, 255, out var last)) return Fail("first");
            return new RecipeParseResult(new FashionDyeRecipe(pack, output!, source!, first, last, change), null, []);
        }

        int? bundle = null;
        if (root.TryGetProperty("bundle", out _))
        {
            if (!Number(root, "bundle", 0, ushort.MaxValue, out var number)) return Fail("bundle");
            bundle = number;
        }

        return new RecipeParseResult(new FashionPictureRecipe(pack, output!, source!, bundle, change), null, []);
    }

    private static RecipeParseResult ParseArt(string pack, string output, JsonElement root)
    {
        if (!root.TryGetProperty("pictures", out var list) || list.ValueKind != JsonValueKind.Array || list.GetArrayLength() is < 1 or > MaxPictures) return Fail("pictures");
        var pictures = new List<ClientPicture>();
        foreach (var item in list.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object || !Number(item, "width", 1, MaxSide, out var width) || !Number(item, "height", 1, MaxSide, out var height) || Text(item, "pixels") is not { } pixels || Unpack(pixels, width, height) is not { } picture) return Fail("pictures");
            pictures.Add(picture);
        }

        if (!root.TryGetProperty("animations", out var motions) || motions.ValueKind != JsonValueKind.Array || motions.GetArrayLength() is < 1 or > MaxAnimations) return Fail("animations");
        var animations = new List<NriAnimation>();
        foreach (var motion in motions.EnumerateArray())
        {
            if (motion.ValueKind != JsonValueKind.Object || Text(motion, "name") is not { Length: <= 31 } name || !motion.TryGetProperty("frames", out var frameList) || frameList.ValueKind != JsonValueKind.Array || frameList.GetArrayLength() > MaxFrames) return Fail("animations");
            var frames = new List<NriFrame>();
            foreach (var frame in frameList.EnumerateArray())
            {
                if (frame.ValueKind != JsonValueKind.Object || !Number(frame, "delay", 0, MaxDelay, out var delay) || !frame.TryGetProperty("layers", out var layerList) || layerList.ValueKind != JsonValueKind.Array || layerList.GetArrayLength() > MaxLayers) return Fail("animations");
                var layers = new List<NriLayer>();
                foreach (var layer in layerList.EnumerateArray())
                {
                    if (layer.ValueKind != JsonValueKind.Object || !Number(layer, "picture", 0, pictures.Count - 1, out var index) || !Number(layer, "x", -MaxOffset, MaxOffset, out var x) || !Number(layer, "y", -MaxOffset, MaxOffset, out var y) || !Number(layer, "flip", 0, 3, out var flip)) return Fail("animations");
                    var opacity = (int)byte.MaxValue;
                    if (layer.TryGetProperty("opacity", out _) && !Number(layer, "opacity", 0, byte.MaxValue, out opacity)) return Fail("animations");
                    layers.Add(new NriLayer(index, x, y, flip, opacity));
                }

                frames.Add(new NriFrame(delay, layers));
            }

            animations.Add(new NriAnimation(name, frames));
        }

        return new RecipeParseResult(new FashionArtRecipe(pack, output, pictures, animations), null, []);
    }

    private static void WriteArt(Utf8JsonWriter json, FashionArtRecipe art)
    {
        json.WriteStartArray("pictures");
        foreach (var picture in art.Pictures)
        {
            json.WriteStartObject();
            json.WriteNumber("width", picture.Width);
            json.WriteNumber("height", picture.Height);
            json.WriteString("pixels", Pack(picture));
            json.WriteEndObject();
        }

        json.WriteEndArray();
        json.WriteStartArray("animations");
        foreach (var animation in art.Animations)
        {
            json.WriteStartObject();
            json.WriteString("name", animation.Name);
            json.WriteStartArray("frames");
            foreach (var frame in animation.Frames)
            {
                json.WriteStartObject();
                json.WriteNumber("delay", frame.DelayMs);
                json.WriteStartArray("layers");
                foreach (var layer in frame.Layers)
                {
                    json.WriteStartObject();
                    json.WriteNumber("picture", layer.Image);
                    json.WriteNumber("x", layer.X);
                    json.WriteNumber("y", layer.Y);
                    json.WriteNumber("flip", layer.Flags & 3);
                    if (layer.Opacity < byte.MaxValue) json.WriteNumber("opacity", layer.Opacity);
                    json.WriteEndObject();
                }

                json.WriteEndArray();
                json.WriteEndObject();
            }

            json.WriteEndArray();
            json.WriteEndObject();
        }

        json.WriteEndArray();
    }

    private static string Pack(ClientPicture picture)
    {
        var data = new byte[picture.Width * picture.Height * 2];
        for (var i = 0; i < picture.Width * picture.Height; i++)
        {
            var value = picture.Rgba[i * 4 + 3] < 128 ? Clear : (ushort)((picture.Rgba[i * 4] >> 3 << 10) | (picture.Rgba[i * 4 + 1] >> 3 << 5) | (picture.Rgba[i * 4 + 2] >> 3));
            if (value == Clear && picture.Rgba[i * 4 + 3] >= 128) value--;
            BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(i * 2), value);
        }

        using var packed = new MemoryStream();
        using (var deflate = new DeflateStream(packed, CompressionLevel.SmallestSize, true)) deflate.Write(data);
        return Convert.ToBase64String(packed.ToArray());
    }

    private static ClientPicture? Unpack(string text, int width, int height)
    {
        var data = new byte[width * height * 2];
        try
        {
            using var deflate = new DeflateStream(new MemoryStream(Convert.FromBase64String(text)), CompressionMode.Decompress);
            deflate.ReadExactly(data);
            if (deflate.ReadByte() != -1) return null;
        }
        catch (Exception ex) when (ex is FormatException or InvalidDataException or EndOfStreamException)
        {
            return null;
        }

        var rgba = new byte[width * height * 4];
        for (var i = 0; i < width * height; i++)
        {
            var value = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(i * 2));
            if (value == Clear) continue;
            rgba[i * 4] = Expand(value >> 10);
            rgba[i * 4 + 1] = Expand(value >> 5);
            rgba[i * 4 + 2] = Expand(value);
            rgba[i * 4 + 3] = 255;
        }

        return new ClientPicture(width, height, rgba);

        static byte Expand(int channel) => (byte)(((channel & 31) << 3) | ((channel & 31) >> 2));
    }

    private static void WriteChange(Utf8JsonWriter json, ColorChange change)
    {
        if (change.Shades.Count > 0)
        {
            json.WriteStartArray("shades");
            foreach (var shade in change.Shades) json.WriteStringValue(shade.ToString());
            json.WriteEndArray();
        }

        json.WriteNumber("hue", change.Hue);
        json.WriteNumber("saturation", change.Saturation);
        json.WriteNumber("brightness", change.Brightness);
    }

    private static bool ReadChange(JsonElement root, out ColorChange change)
    {
        change = ColorChange.None;
        var shades = new List<Rgb>();
        if (root.TryGetProperty("shades", out var list))
        {
            if (list.ValueKind != JsonValueKind.Array || list.GetArrayLength() > ColorChange.MaxShades) return false;
            foreach (var item in list.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.String || !Rgb.TryParse(item.GetString(), out var shade)) return false;
                shades.Add(shade);
            }
        }

        if (!Number(root, "hue", -ColorChange.MaxHue, ColorChange.MaxHue, out var hue) || !Number(root, "saturation", -ColorChange.MaxStep, ColorChange.MaxStep, out var saturation) || !Number(root, "brightness", -ColorChange.MaxStep, ColorChange.MaxStep, out var brightness)) return false;
        change = new ColorChange(shades, hue, saturation, brightness);
        return change.IsValid;
    }

    private static string? Text(JsonElement element, string name) => element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static bool Number(JsonElement element, string name, int from, int to, out int value)
    {
        value = 0;
        return element.TryGetProperty(name, out var number) && number.ValueKind == JsonValueKind.Number && number.TryGetInt32(out value) && value >= from && value <= to;
    }

    private static RecipeParseResult Fail(string field) => new(null, ContentMessages.RecipeBadField, [field]);
}
