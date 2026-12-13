using System.Text.Json;
using System.Text.RegularExpressions;

namespace tPoseidon.Core.Content;

public static class MapRecipeFormats
{
    public const string AttributeDiff = "tposeidon-md3-attribute-diff";
    public const string LayerDiff = "tposeidon-lyr-object-diff";
    public const string NewMap = "tposeidon-new-map";
    public const string BankTransplant = "tposeidon-bac-transplant";
    public const string PointDiff = "tposeidon-md3-point-diff";
    public const string TileDiff = "tposeidon-lyr-tile-diff";
    public const string MapLook = "tposeidon-map-look";
    public const string FashionDye = "tposeidon-fashion-dye";
    public const string FashionPicture = "tposeidon-fashion-picture";
    public const string FashionArt = "tposeidon-fashion-art";
    public const string FashionPlaces = "tposeidon-fashion-places";
    public const string Version = "1";

    public static bool IsRecipe(string? format) =>
        format is AttributeDiff or LayerDiff or NewMap or BankTransplant or PointDiff or TileDiff or MapLook || IsFashion(format);

    public static bool IsFashion(string? format) => format is FashionDye or FashionPicture or FashionArt or FashionPlaces;
}

public sealed record AttributeRun(int X, int Y, int Count, byte From, byte To);

public sealed record TileRun(int X, int Y, int Count, uint From, uint To);

public sealed record GateObject(int X, int Y, string Name);

public sealed record RecipePoint(int Id, int Type, int Param, int X, int Y);

public abstract record MapRecipe(string Pack)
{
    public abstract string Format { get; }

    public abstract string Subject { get; }
}

public sealed record AttributeDiffRecipe(string Pack, string Base, string? BaseSha256, int CellsX, int CellsY, IReadOnlyList<AttributeRun> Runs) : MapRecipe(Pack)
{
    public override string Format => MapRecipeFormats.AttributeDiff;

    public override string Subject => Base;
}

public sealed record LayerDiffRecipe(string Pack, string Base, string? BaseSha256, int Layer, string? LayerName, IReadOnlyList<GateObject> Objects) : MapRecipe(Pack)
{
    public override string Format => MapRecipeFormats.LayerDiff;

    public override string Subject => Base;
}

public sealed record TileDiffRecipe(string Pack, string Base, string? BaseSha256, int Layer, string? LayerName, int TilesX, int TilesY, IReadOnlyList<TileRun> Runs) : MapRecipe(Pack)
{
    public override string Format => MapRecipeFormats.TileDiff;

    public override string Subject => Base;
}

public sealed record PointDiffRecipe(string Pack, string Base, string? BaseSha256, IReadOnlyList<RecipePoint> Remove, IReadOnlyList<RecipePoint> Add) : MapRecipe(Pack)
{
    public override string Format => MapRecipeFormats.PointDiff;

    public override string Subject => Base;
}

public sealed record BankTransplantDiffRecipe(string Pack, string Base, string? BaseSha256, string Donor, string? DonorSha256, string Animation) : MapRecipe(Pack)
{
    public override string Format => MapRecipeFormats.BankTransplant;

    public override string Subject => Base;
}

public sealed record NewMapRecipe(string Pack, string BaseName, string NewName, IReadOnlyList<string> Extensions, IReadOnlyDictionary<string, string> Hashes) : MapRecipe(Pack)
{
    public override string Format => MapRecipeFormats.NewMap;

    public override string Subject => NewName;
}

public sealed record RecipeParseResult(MapRecipe? Recipe, string? Key, IReadOnlyList<string> Args);

public static partial class MapRecipeParser
{
    public static readonly IReadOnlyList<string> AllExtensions = [".md3", ".bac", ".lyr", ".til", ".eff"];
    public static readonly IReadOnlyList<string> RequiredExtensions = [".md3", ".bac", ".lyr", ".til"];

    private const int MaxRuns = 200_000;
    private const int MaxObjects = 10_000;

    [GeneratedRegex("^[A-Za-z0-9_-]{1,59}$", RegexOptions.CultureInvariant)]
    private static partial Regex StemPattern();

    [GeneratedRegex("^[0-9a-fA-F]{64}$", RegexOptions.CultureInvariant)]
    private static partial Regex HashPattern();

    public static bool IsStem(string text) => StemPattern().IsMatch(text);

    public static bool IsMapFileName(string text)
    {
        var dot = text.LastIndexOf('.');
        return dot > 0 && IsStem(text[..dot]) && AllExtensions.Contains(text[dot..], StringComparer.OrdinalIgnoreCase);
    }

    public static string FormatOf(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty("format", out var format) && format.ValueKind == JsonValueKind.String ? format.GetString() ?? string.Empty : string.Empty;
        }
        catch (JsonException)
        {
            return string.Empty;
        }
    }

    public static RecipeParseResult Parse(string pack, string json)
    {
        ArgumentNullException.ThrowIfNull(pack);
        ArgumentNullException.ThrowIfNull(json);
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return Fail(ContentMessages.RecipeNotObject);
            var format = Text(root, "format");
            if (!MapRecipeFormats.IsRecipe(format)) return Fail(ContentMessages.RecipeFormatUnknown, format ?? string.Empty);
            var version = root.TryGetProperty("recipeVersion", out var versionElement) ? versionElement.ToString() : null;
            if (!string.Equals(version, MapRecipeFormats.Version, StringComparison.Ordinal)) return Fail(ContentMessages.RecipeVersionUnsupported, version ?? string.Empty);
            return format switch
            {
                MapRecipeFormats.AttributeDiff => ParseAttributes(pack, root),
                MapRecipeFormats.LayerDiff => ParseLayer(pack, root),
                MapRecipeFormats.BankTransplant => ParseBank(pack, root),
                MapRecipeFormats.PointDiff => ParsePoints(pack, root),
                MapRecipeFormats.TileDiff => ParseTiles(pack, root),
                MapRecipeFormats.MapLook => ParseLook(pack, root),
                MapRecipeFormats.FashionDye or MapRecipeFormats.FashionPicture or MapRecipeFormats.FashionArt or MapRecipeFormats.FashionPlaces => FashionRecipes.Parse(pack, format, root),
                _ => ParseNewMap(pack, root),
            };
        }
        catch (JsonException)
        {
            return Fail(ContentMessages.RecipeNotJson);
        }
        catch (InvalidOperationException)
        {
            return Fail(ContentMessages.RecipeBadField, "recipe");
        }
        catch (FormatException)
        {
            return Fail(ContentMessages.RecipeBadField, "recipe");
        }
    }

    public static string Canonical(string json)
    {
        using var document = JsonDocument.Parse(json);
        return JsonSerializer.Serialize(document.RootElement);
    }

    private static RecipeParseResult ParseAttributes(string pack, JsonElement root)
    {
        var name = Text(root, "base");
        if (name is null || !IsMapFileName(name) || !name.EndsWith(".md3", StringComparison.OrdinalIgnoreCase)) return Fail(ContentMessages.RecipeBadField, "base");
        if (!TryHash(root, out var hash)) return Fail(ContentMessages.RecipeBadField, "baseSha256");
        if (!Number(root, "cellsX", out var cellsX) || cellsX < 1 || !Number(root, "cellsY", out var cellsY) || cellsY < 1) return Fail(ContentMessages.RecipeBadField, "cellsX");
        if (!root.TryGetProperty("runs", out var runsElement) || runsElement.ValueKind != JsonValueKind.Array || runsElement.GetArrayLength() > MaxRuns) return Fail(ContentMessages.RecipeBadField, "runs");
        var runs = new List<AttributeRun>();
        foreach (var run in runsElement.EnumerateArray())
        {
            if (run.ValueKind != JsonValueKind.Object || !Number(run, "x", out var x) || !Number(run, "y", out var y) || !Number(run, "count", out var count) || !Number(run, "from", out var from) || !Number(run, "to", out var to)
                || x < 0 || y < 0 || count < 1 || from is < 0 or > 255 || to is < 0 or > 255 || x + count > cellsX || y >= cellsY)
            {
                return Fail(ContentMessages.RecipeBadField, "runs");
            }

            runs.Add(new AttributeRun(x, y, count, (byte)from, (byte)to));
        }

        return new RecipeParseResult(new AttributeDiffRecipe(pack, name, hash, cellsX, cellsY, runs), null, []);
    }

    private static RecipeParseResult ParseLayer(string pack, JsonElement root)
    {
        var name = Text(root, "base");
        if (name is null || !IsMapFileName(name) || !name.EndsWith(".lyr", StringComparison.OrdinalIgnoreCase)) return Fail(ContentMessages.RecipeBadField, "base");
        if (!TryHash(root, out var hash)) return Fail(ContentMessages.RecipeBadField, "baseSha256");
        if (!Number(root, "layer", out var layer) || layer < 0) return Fail(ContentMessages.RecipeBadField, "layer");
        if (!root.TryGetProperty("objects", out var objectsElement) || objectsElement.ValueKind != JsonValueKind.Array || objectsElement.GetArrayLength() > MaxObjects) return Fail(ContentMessages.RecipeBadField, "objects");
        var objects = new List<GateObject>();
        foreach (var item in objectsElement.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object || !Number(item, "x", out var x) || !Number(item, "y", out var y) || Text(item, "name") is not { Length: > 0 } sprite)
            {
                return Fail(ContentMessages.RecipeBadField, "objects");
            }

            objects.Add(new GateObject(x, y, sprite));
        }

        return new RecipeParseResult(new LayerDiffRecipe(pack, name, hash, layer, Text(root, "layerName"), objects), null, []);
    }

    private static RecipeParseResult ParseTiles(string pack, JsonElement root)
    {
        var name = Text(root, "base");
        if (name is null || !IsMapFileName(name) || !name.EndsWith(".lyr", StringComparison.OrdinalIgnoreCase)) return Fail(ContentMessages.RecipeBadField, "base");
        if (!TryHash(root, out var hash)) return Fail(ContentMessages.RecipeBadField, "baseSha256");
        if (!Number(root, "layer", out var layer) || layer < 0) return Fail(ContentMessages.RecipeBadField, "layer");
        if (!Number(root, "tilesX", out var tilesX) || tilesX < 1 || !Number(root, "tilesY", out var tilesY) || tilesY < 1) return Fail(ContentMessages.RecipeBadField, "tilesX");
        if (!root.TryGetProperty("runs", out var runsElement) || runsElement.ValueKind != JsonValueKind.Array || runsElement.GetArrayLength() > MaxRuns) return Fail(ContentMessages.RecipeBadField, "runs");
        var runs = new List<TileRun>();
        foreach (var run in runsElement.EnumerateArray())
        {
            if (run.ValueKind != JsonValueKind.Object || !Number(run, "x", out var x) || !Number(run, "y", out var y) || !Number(run, "count", out var count) || !Cell(run, "from", out var from) || !Cell(run, "to", out var to)
                || x < 0 || y < 0 || count < 1 || x + count > tilesX || y >= tilesY)
            {
                return Fail(ContentMessages.RecipeBadField, "runs");
            }

            runs.Add(new TileRun(x, y, count, from, to));
        }

        return new RecipeParseResult(new TileDiffRecipe(pack, name, hash, layer, Text(root, "layerName"), tilesX, tilesY, runs), null, []);
    }

    private static bool Cell(JsonElement element, string name, out uint value)
    {
        value = 0;
        return element.TryGetProperty(name, out var number) && number.ValueKind == JsonValueKind.Number && number.TryGetUInt32(out value);
    }

    private static RecipeParseResult ParsePoints(string pack, JsonElement root)
    {
        var name = Text(root, "base");
        if (name is null || !IsMapFileName(name) || !name.EndsWith(".md3", StringComparison.OrdinalIgnoreCase)) return Fail(ContentMessages.RecipeBadField, "base");
        if (!TryHash(root, out var hash)) return Fail(ContentMessages.RecipeBadField, "baseSha256");
        if (!ReadPoints(root, "remove", out var remove)) return Fail(ContentMessages.RecipeBadField, "remove");
        if (!ReadPoints(root, "add", out var add)) return Fail(ContentMessages.RecipeBadField, "add");
        return new RecipeParseResult(new PointDiffRecipe(pack, name, hash, remove, add), null, []);
    }

    private static bool ReadPoints(JsonElement root, string name, out List<RecipePoint> points)
    {
        points = [];
        if (!root.TryGetProperty(name, out var array) || array.ValueKind != JsonValueKind.Array || array.GetArrayLength() > MaxObjects) return false;
        foreach (var item in array.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object || !Number(item, "id", out var id) || !Number(item, "type", out var type) || !Number(item, "param", out var param) || !Number(item, "x", out var x) || !Number(item, "y", out var y)) return false;
            points.Add(new RecipePoint(id, type, param, x, y));
        }

        return true;
    }

    private static RecipeParseResult ParseBank(string pack, JsonElement root)
    {
        var name = Text(root, "base");
        if (name is null || !IsMapFileName(name) || !name.EndsWith(".bac", StringComparison.OrdinalIgnoreCase)) return Fail(ContentMessages.RecipeBadField, "base");
        if (!TryHash(root, out var hash)) return Fail(ContentMessages.RecipeBadField, "baseSha256");
        var donor = Text(root, "donor");
        if (donor is null || !IsMapFileName(donor) || !donor.EndsWith(".bac", StringComparison.OrdinalIgnoreCase) || string.Equals(donor, name, StringComparison.OrdinalIgnoreCase)) return Fail(ContentMessages.RecipeBadField, "donor");
        string? donorHash = null;
        if (root.TryGetProperty("donorSha256", out var donorElement) && donorElement.ValueKind != JsonValueKind.Null)
        {
            if (donorElement.ValueKind != JsonValueKind.String || donorElement.GetString() is not { } donorText || !HashPattern().IsMatch(donorText)) return Fail(ContentMessages.RecipeBadField, "donorSha256");
            donorHash = donorText.ToUpperInvariant();
        }

        if (Text(root, "animation") is not { Length: > 0 and <= 31 } animation) return Fail(ContentMessages.RecipeBadField, "animation");
        return new RecipeParseResult(new BankTransplantDiffRecipe(pack, name, hash, donor, donorHash, animation), null, []);
    }

    private static RecipeParseResult ParseNewMap(string pack, JsonElement root)
    {
        var baseName = Text(root, "baseName");
        var newName = Text(root, "newName");
        if (baseName is null || !IsStem(baseName)) return Fail(ContentMessages.RecipeBadField, "baseName");
        if (newName is null || !IsStem(newName) || string.Equals(newName, baseName, StringComparison.OrdinalIgnoreCase)) return Fail(ContentMessages.RecipeBadField, "newName");
        if (!root.TryGetProperty("extensions", out var extensionsElement) || extensionsElement.ValueKind != JsonValueKind.Array) return Fail(ContentMessages.RecipeBadField, "extensions");
        var extensions = new List<string>();
        foreach (var item in extensionsElement.EnumerateArray())
        {
            var extension = item.ValueKind == JsonValueKind.String ? item.GetString() : null;
            var known = AllExtensions.FirstOrDefault(candidate => string.Equals(candidate, extension, StringComparison.OrdinalIgnoreCase));
            if (known is null || extensions.Contains(known, StringComparer.Ordinal)) return Fail(ContentMessages.RecipeBadField, "extensions");
            extensions.Add(known);
        }

        if (RequiredExtensions.Any(required => !extensions.Contains(required, StringComparer.Ordinal))) return Fail(ContentMessages.RecipeBadField, "extensions");
        var hashes = new Dictionary<string, string>(StringComparer.Ordinal);
        if (root.TryGetProperty("hashes", out var hashesElement))
        {
            if (hashesElement.ValueKind != JsonValueKind.Object) return Fail(ContentMessages.RecipeBadField, "hashes");
            foreach (var entry in hashesElement.EnumerateObject())
            {
                var key = entry.Name.StartsWith('.') ? entry.Name : "." + entry.Name;
                var known = extensions.FirstOrDefault(extension => string.Equals(extension, key, StringComparison.OrdinalIgnoreCase));
                var value = entry.Value.ValueKind == JsonValueKind.String ? entry.Value.GetString() : null;
                if (known is null || value is null || !HashPattern().IsMatch(value)) return Fail(ContentMessages.RecipeBadField, "hashes");
                hashes[known] = value.ToUpperInvariant();
            }
        }

        return new RecipeParseResult(new NewMapRecipe(pack, baseName, newName, extensions, hashes), null, []);
    }

    private static RecipeParseResult ParseLook(string pack, JsonElement root)
    {
        var baseName = Text(root, "baseName");
        var lookName = Text(root, "lookName");
        if (baseName is null || !IsStem(baseName)) return Fail(ContentMessages.RecipeBadField, "baseName");
        if (lookName is null || !IsStem(lookName) || string.Equals(lookName, baseName, StringComparison.OrdinalIgnoreCase)) return Fail(ContentMessages.RecipeBadField, "lookName");
        if (!ReadHashes(root, "baseHashes", out var baseHashes)) return Fail(ContentMessages.RecipeBadField, "baseHashes");
        if (!ReadHashes(root, "lookHashes", out var lookHashes)) return Fail(ContentMessages.RecipeBadField, "lookHashes");
        return new RecipeParseResult(new MapLookRecipe(pack, baseName, lookName, baseHashes, lookHashes), null, []);
    }

    private static bool ReadHashes(JsonElement root, string name, out Dictionary<string, string> hashes)
    {
        hashes = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!root.TryGetProperty(name, out var element)) return true;
        if (element.ValueKind != JsonValueKind.Object) return false;
        foreach (var entry in element.EnumerateObject())
        {
            if (!AllExtensions.Contains(entry.Name, StringComparer.Ordinal) || entry.Value.ValueKind != JsonValueKind.String || entry.Value.GetString() is not { } value || !HashPattern().IsMatch(value)) return false;
            hashes[entry.Name] = value.ToUpperInvariant();
        }

        return true;
    }

    private static bool TryHash(JsonElement root, out string? hash)
    {
        hash = null;
        if (!root.TryGetProperty("baseSha256", out var element) || element.ValueKind == JsonValueKind.Null) return true;
        if (element.ValueKind != JsonValueKind.String || element.GetString() is not { } text || !HashPattern().IsMatch(text)) return false;
        hash = text.ToUpperInvariant();
        return true;
    }

    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static bool Number(JsonElement element, string name, out int value)
    {
        value = 0;
        return element.TryGetProperty(name, out var number) && number.ValueKind == JsonValueKind.Number && number.TryGetInt32(out value);
    }

    private static RecipeParseResult Fail(string key, params string[] args) => new(null, key, args);
}
