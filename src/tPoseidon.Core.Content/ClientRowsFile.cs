using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using tPoseidon.Core.Common.Launcher;

namespace tPoseidon.Core.Content;

public sealed record ClientRowTable(string Pack, string Name, string? Like, IReadOnlyList<IReadOnlyDictionary<string, string>> Rows)
{
    public IReadOnlyList<IReadOnlyDictionary<string, string>> Overrides { get; init; } = [];

    public IReadOnlyList<string> Removals { get; init; } = [];
}

public sealed record ClientRowLike(string Pack, string Target, string Source);

public sealed record ClientMapRecipe(string Pack, string Json);

public sealed record ClientRowsFile(int Schema, IReadOnlyList<ContentPackEntry> Packs, IReadOnlyList<ClientRowTable> Tables, IReadOnlyList<ClientRowLike> RowLikes)
{
    public IReadOnlyList<ClientMapRecipe> MapRecipes { get; init; } = [];

    public const string FileName = ContentRelease.FileName;
    public const string FormatName = ContentRelease.Format;
    public const int FormatVersion = 1;

    private const string Placeholder = "0000000000000000000000000000000000000000000000000000000000000000";
    private const string HashMember = "\"hash\":\"";

    public int RowCount => Tables.Sum(table => table.Rows.Count + table.Overrides.Count + table.Removals.Count);

    public string? RecordedHash { get; init; }

    public string Hash => RecordedHash ?? ContentRelease.ReadHeader(ToBytes()).Hash;

    public static ClientRowsFile Parse(ReadOnlySpan<byte> bytes)
    {
        var header = ContentRelease.ReadHeader(bytes);
        try
        {
            using var document = JsonDocument.Parse(bytes.ToArray());
            var root = document.RootElement;
            var tables = new List<ClientRowTable>();
            foreach (var table in root.GetProperty("tables").EnumerateArray())
            {
                var rows = new List<IReadOnlyDictionary<string, string>>();
                foreach (var row in table.GetProperty("rows").EnumerateArray())
                {
                    rows.Add(row.EnumerateObject().ToDictionary(cell => cell.Name, cell => cell.Value.GetString() ?? string.Empty, StringComparer.Ordinal));
                }

                var overrides = table.TryGetProperty("override", out var overrideArray)
                    ? overrideArray.EnumerateArray().Select(row => (IReadOnlyDictionary<string, string>)row.EnumerateObject().ToDictionary(cell => cell.Name, cell => cell.Value.GetString() ?? string.Empty, StringComparer.Ordinal)).ToList()
                    : [];
                var removals = table.TryGetProperty("remove", out var removeArray) ? removeArray.EnumerateArray().Select(key => key.GetString() ?? string.Empty).ToList() : [];
                tables.Add(new ClientRowTable(table.GetProperty("pack").GetString() ?? string.Empty, table.GetProperty("name").GetString() ?? string.Empty, table.TryGetProperty("like", out var like) ? like.GetString() : null, rows) { Overrides = overrides, Removals = removals });
            }

            var likes = root.GetProperty("rowLike").EnumerateArray()
                .Select(item => new ClientRowLike(item.GetProperty("pack").GetString() ?? string.Empty, item.GetProperty("target").GetString() ?? string.Empty, item.GetProperty("source").GetString() ?? string.Empty))
                .ToList();
            var recipes = new List<ClientMapRecipe>();
            if (root.TryGetProperty("mapRecipes", out var recipeArray))
            {
                foreach (var item in recipeArray.EnumerateArray())
                {
                    recipes.Add(new ClientMapRecipe(item.GetProperty("pack").GetString() ?? string.Empty, item.GetProperty("recipe").GetRawText()));
                }
            }

            return new ClientRowsFile(header.Schema, header.Packs, tables, likes) { MapRecipes = recipes, RecordedHash = header.Hash };
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            throw new InvalidDataException(ex.Message, ex);
        }
    }

    public byte[] ToBytes()
    {
        var draft = Write(Placeholder);
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(draft))).ToLowerInvariant();
        return Encoding.UTF8.GetBytes(ReplaceHash(draft, hash));
    }

    public static string HashOf(ReadOnlySpan<byte> bytes) => ContentRelease.ReadHeader(bytes).Hash;

    public static bool Verify(ReadOnlySpan<byte> bytes)
    {
        string recorded;
        try
        {
            recorded = ContentRelease.ReadHeader(bytes).Hash;
        }
        catch (InvalidDataException)
        {
            return false;
        }

        var text = Encoding.UTF8.GetString(bytes);
        var draft = ReplaceHash(text, Placeholder);
        var actual = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(draft))).ToLowerInvariant();
        return string.Equals(actual, recorded, StringComparison.Ordinal);
    }

    private static string ReplaceHash(string text, string hash)
    {
        var start = text.IndexOf(HashMember, StringComparison.Ordinal) + HashMember.Length;
        return string.Concat(text.AsSpan(0, start), hash, text.AsSpan(start + Placeholder.Length));
    }

    private string Write(string hash)
    {
        using var stream = new MemoryStream();
        using (var json = new Utf8JsonWriter(stream))
        {
            json.WriteStartObject();
            json.WriteString("format", FormatName);
            json.WriteNumber("formatVersion", FormatVersion);
            json.WriteNumber("schema", Schema);
            json.WriteString("hash", hash);
            json.WriteStartArray("packs");
            foreach (var pack in Packs)
            {
                json.WriteStartObject();
                json.WriteString("id", pack.Id);
                json.WriteNumber("version", pack.Version);
                json.WriteEndObject();
            }

            json.WriteEndArray();
            json.WriteStartArray("tables");
            foreach (var table in Tables)
            {
                json.WriteStartObject();
                json.WriteString("pack", table.Pack);
                json.WriteString("name", table.Name);
                if (table.Like is not null) json.WriteString("like", table.Like);
                json.WriteStartArray("rows");
                foreach (var row in table.Rows)
                {
                    json.WriteStartObject();
                    foreach (var (column, value) in row.OrderBy(pair => pair.Key, StringComparer.Ordinal)) json.WriteString(column, value);
                    json.WriteEndObject();
                }

                json.WriteEndArray();
                if (table.Overrides.Count > 0)
                {
                    json.WriteStartArray("override");
                    foreach (var row in table.Overrides)
                    {
                        json.WriteStartObject();
                        foreach (var (column, value) in row.OrderBy(pair => pair.Key, StringComparer.Ordinal)) json.WriteString(column, value);
                        json.WriteEndObject();
                    }

                    json.WriteEndArray();
                }

                if (table.Removals.Count > 0)
                {
                    json.WriteStartArray("remove");
                    foreach (var key in table.Removals) json.WriteStringValue(key);
                    json.WriteEndArray();
                }

                json.WriteEndObject();
            }

            json.WriteEndArray();
            json.WriteStartArray("rowLike");
            foreach (var like in RowLikes)
            {
                json.WriteStartObject();
                json.WriteString("pack", like.Pack);
                json.WriteString("target", like.Target);
                json.WriteString("source", like.Source);
                json.WriteEndObject();
            }

            json.WriteEndArray();
            json.WriteStartArray("mapRecipes");
            foreach (var recipe in MapRecipes)
            {
                json.WriteStartObject();
                json.WriteString("pack", recipe.Pack);
                json.WritePropertyName("recipe");
                json.WriteRawValue(recipe.Json);
                json.WriteEndObject();
            }

            json.WriteEndArray();
            json.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }
}

public sealed record ClientRowsOptions(string? PackFolder, Func<string, byte[]?>? MapFile, Action<string, string, IReadOnlyList<string>>? Report);

public static class ClientRowsBuilder
{
    public static ClientRowsFile? Build(IEnumerable<ContentPack> acceptedPacks, ClientRowsOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(acceptedPacks);
        var packs = new List<ContentPackEntry>();
        var tables = new List<ClientRowTable>();
        var likes = new List<ClientRowLike>();
        var recipes = new List<ClientMapRecipe>();
        var everyPack = acceptedPacks as IReadOnlyList<ContentPack> ?? [.. acceptedPacks];
        var aliases = options?.PackFolder is { } packFolder
            ? NewMapFiles.Read(everyPack, packFolder)
                .SelectMany(definition => definition.Recipe.Extensions.Select(extension => (Name: definition.Recipe.NewName + extension, Base: definition.Recipe.BaseName + extension)))
                .ToDictionary(item => item.Name, item => item.Base, StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var pack in everyPack)
        {
            var before = tables.Count;
            var recipesBefore = recipes.Count;
            foreach (var table in pack.Tables.Where(table => (table.Rows.Count > 0 || table.Overrides.Count > 0 || table.Removals.Count > 0) && ClientTables.Classify(table.Name) == ClientUse.Read))
            {
                var rows = table.Rows
                    .Select(row => (IReadOnlyDictionary<string, string>)row.Cells.ToDictionary(cell => cell.Column, cell => cell.Value, StringComparer.Ordinal))
                    .ToList();
                tables.Add(new ClientRowTable(pack.Id, table.Name, table.Like, rows)
                {
                    Overrides = table.Overrides.Select(row => (IReadOnlyDictionary<string, string>)row.Cells.ToDictionary(cell => cell.Column, cell => cell.Value, StringComparer.Ordinal)).ToList(),
                    Removals = table.Removals.Select(removal => removal.Key).ToList(),
                });
            }

            recipes.AddRange(Recipes(pack, options, aliases));
            if (tables.Count == before && recipes.Count == recipesBefore) continue;
            packs.Add(new ContentPackEntry(pack.Id, pack.Version));
            var published = tables.Skip(before).Select(table => table.Name).ToHashSet(StringComparer.Ordinal);
            foreach (var like in pack.RowLikes)
            {
                var colon = like.Target.IndexOf(':', StringComparison.Ordinal);
                if (colon > 0 && published.Contains(like.Target[..colon])) likes.Add(new ClientRowLike(pack.Id, like.Target, like.Source));
            }
        }

        return packs.Count == 0 ? null : new ClientRowsFile(ContentRelease.CurrentSchema, packs, tables, likes) { MapRecipes = recipes };
    }

    public static string Describe(ClientRowsFile file) =>
        string.Join(", ", file.Packs.Select(pack => pack.Id + "@" + pack.Version.ToString(CultureInfo.InvariantCulture)));

    private static IEnumerable<ClientMapRecipe> Recipes(ContentPack pack, ClientRowsOptions? options, Dictionary<string, string> aliases)
    {
        if (options?.PackFolder is not { } folder) yield break;
        foreach (var file in pack.Files.Where(file => file.Path.EndsWith(".json", StringComparison.OrdinalIgnoreCase)))
        {
            var full = Path.Combine(folder, pack.Id, file.Path.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(full)) continue;
            var text = File.ReadAllText(full, Encoding.UTF8);
            if (!MapRecipeFormats.IsRecipe(MapRecipeParser.FormatOf(text))) continue;
            var parsed = MapRecipeParser.Parse(pack.Id, text);
            if (parsed.Recipe is null)
            {
                options.Report?.Invoke(pack.Id, parsed.Key!, parsed.Args);
                continue;
            }

            var filled = Fill(parsed.Recipe, options, pack.Id, aliases);
            if (filled is null) continue;
            yield return new ClientMapRecipe(pack.Id, filled);
        }
    }

    private static string? Fill(MapRecipe recipe, ClientRowsOptions options, string pack, Dictionary<string, string> aliases)
    {
        var maps = options.MapFile;
        string? Hash(string name)
        {
            var bytes = maps?.Invoke(aliases.TryGetValue(name, out var origin) ? origin : name);
            if (bytes is null) options.Report?.Invoke(pack, ContentMessages.RecipeBaseMissing, [name]);
            return bytes is null ? null : MapRecipeApplier.HashOf(bytes);
        }

        switch (recipe)
        {
            case FashionRecipe fashion:
                return FashionRecipes.Write(fashion);
            case FashionPlacesRecipe places:
                return FashionRecipes.Write(places);
            case AttributeDiffRecipe attributes:
                if (Hash(attributes.Base) is not { } attributeHash) return null;
                return Write(MapRecipeFormats.AttributeDiff, json =>
                {
                    json.WriteString("base", attributes.Base);
                    json.WriteString("baseSha256", attributeHash);
                    json.WriteNumber("cellsX", attributes.CellsX);
                    json.WriteNumber("cellsY", attributes.CellsY);
                    json.WriteStartArray("runs");
                    foreach (var run in attributes.Runs)
                    {
                        json.WriteStartObject();
                        json.WriteNumber("x", run.X);
                        json.WriteNumber("y", run.Y);
                        json.WriteNumber("count", run.Count);
                        json.WriteNumber("from", run.From);
                        json.WriteNumber("to", run.To);
                        json.WriteEndObject();
                    }

                    json.WriteEndArray();
                });
            case LayerDiffRecipe layer:
                if (Hash(layer.Base) is not { } layerHash) return null;
                return Write(MapRecipeFormats.LayerDiff, json =>
                {
                    json.WriteString("base", layer.Base);
                    json.WriteString("baseSha256", layerHash);
                    json.WriteNumber("layer", layer.Layer);
                    if (layer.LayerName is not null) json.WriteString("layerName", layer.LayerName);
                    json.WriteStartArray("objects");
                    foreach (var item in layer.Objects)
                    {
                        json.WriteStartObject();
                        json.WriteNumber("x", item.X);
                        json.WriteNumber("y", item.Y);
                        json.WriteString("name", item.Name);
                        json.WriteEndObject();
                    }

                    json.WriteEndArray();
                });
            case TileDiffRecipe tiles:
                if (Hash(tiles.Base) is not { } tileHash) return null;
                return Write(MapRecipeFormats.TileDiff, json =>
                {
                    json.WriteString("base", tiles.Base);
                    json.WriteString("baseSha256", tileHash);
                    json.WriteNumber("layer", tiles.Layer);
                    if (tiles.LayerName is not null) json.WriteString("layerName", tiles.LayerName);
                    json.WriteNumber("tilesX", tiles.TilesX);
                    json.WriteNumber("tilesY", tiles.TilesY);
                    json.WriteStartArray("runs");
                    foreach (var run in tiles.Runs)
                    {
                        json.WriteStartObject();
                        json.WriteNumber("x", run.X);
                        json.WriteNumber("y", run.Y);
                        json.WriteNumber("count", run.Count);
                        json.WriteNumber("from", run.From);
                        json.WriteNumber("to", run.To);
                        json.WriteEndObject();
                    }

                    json.WriteEndArray();
                });
            case PointDiffRecipe pointDiff:
                if (Hash(pointDiff.Base) is not { } pointHash) return null;
                return Write(MapRecipeFormats.PointDiff, json =>
                {
                    json.WriteString("base", pointDiff.Base);
                    json.WriteString("baseSha256", pointHash);
                    foreach (var (name, list) in new[] { ("remove", pointDiff.Remove), ("add", pointDiff.Add) })
                    {
                        json.WriteStartArray(name);
                        foreach (var point in list)
                        {
                            json.WriteStartObject();
                            json.WriteNumber("id", point.Id);
                            json.WriteNumber("type", point.Type);
                            json.WriteNumber("param", point.Param);
                            json.WriteNumber("x", point.X);
                            json.WriteNumber("y", point.Y);
                            json.WriteEndObject();
                        }

                        json.WriteEndArray();
                    }
                });
            case BankTransplantDiffRecipe bank:
                if (Hash(bank.Base) is not { } bankHash || Hash(bank.Donor) is not { } donorHash) return null;
                return Write(MapRecipeFormats.BankTransplant, json =>
                {
                    json.WriteString("base", bank.Base);
                    json.WriteString("baseSha256", bankHash);
                    json.WriteString("donor", bank.Donor);
                    json.WriteString("donorSha256", donorHash);
                    json.WriteString("animation", bank.Animation);
                });
            case MapLookRecipe look:
                var (plain, dressed) = (new SortedDictionary<string, string>(StringComparer.Ordinal), new SortedDictionary<string, string>(StringComparer.Ordinal));
                foreach (var extension in MapRecipeParser.AllExtensions)
                {
                    var needed = MapRecipeParser.RequiredExtensions.Contains(extension, StringComparer.Ordinal);
                    foreach (var (list, stem) in new[] { (plain, look.BaseName), (dressed, look.LookName) })
                    {
                        if (!needed && maps?.Invoke(aliases.TryGetValue(stem + extension, out var known) ? known : stem + extension) is null) continue;
                        if (Hash(stem + extension) is not { } hash) return null;
                        list[extension] = hash;
                    }
                }

                return Write(MapRecipeFormats.MapLook, json =>
                {
                    json.WriteString("baseName", look.BaseName);
                    json.WriteString("lookName", look.LookName);
                    foreach (var (name, list) in new[] { ("baseHashes", plain), ("lookHashes", dressed) })
                    {
                        json.WriteStartObject(name);
                        foreach (var (extension, hash) in list) json.WriteString(extension, hash);
                        json.WriteEndObject();
                    }
                });
            case NewMapRecipe map:
                var hashes = new SortedDictionary<string, string>(StringComparer.Ordinal);
                foreach (var extension in map.Extensions)
                {
                    if (Hash(map.BaseName + extension) is not { } hash) return null;
                    hashes[extension] = hash;
                }

                return Write(MapRecipeFormats.NewMap, json =>
                {
                    json.WriteString("baseName", map.BaseName);
                    json.WriteString("newName", map.NewName);
                    json.WriteStartArray("extensions");
                    foreach (var extension in map.Extensions) json.WriteStringValue(extension);
                    json.WriteEndArray();
                    json.WriteStartObject("hashes");
                    foreach (var (extension, hash) in hashes) json.WriteString(extension, hash);
                    json.WriteEndObject();
                });
            default:
                return null;
        }
    }

    private static string Write(string format, Action<Utf8JsonWriter> body)
    {
        using var stream = new MemoryStream();
        using (var json = new Utf8JsonWriter(stream))
        {
            json.WriteStartObject();
            json.WriteString("format", format);
            json.WriteString("recipeVersion", MapRecipeFormats.Version);
            body(json);
            json.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }
}
