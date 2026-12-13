using System.Globalization;
using System.Text;
using tPoseidon.Core.Common;
using tPoseidon.Core.LibConfig;

namespace tPoseidon.Core.Content;

public sealed record NewMapDefinition(string Pack, int MapId, string MapName, int BaseMapId, NewMapRecipe Recipe);

public static class NewMapFiles
{
    public const int FirstMapId = 1;
    public const int LastMapId = ClientTables.MapKeyLimit;
    public const int FileNameLimit = 63;

    public static IReadOnlyList<NewMapDefinition> Read(IEnumerable<ContentPack> packs, string contentFolder)
    {
        ArgumentNullException.ThrowIfNull(packs);
        ArgumentNullException.ThrowIfNull(contentFolder);
        var found = new List<NewMapDefinition>();
        foreach (var pack in packs)
        {
            var recipes = new List<NewMapRecipe>();
            foreach (var file in pack.Files.Where(file => file.Path.EndsWith(".json", StringComparison.OrdinalIgnoreCase)))
            {
                var full = Path.Combine(contentFolder, pack.Id, file.Path.Replace('/', Path.DirectorySeparatorChar));
                if (!File.Exists(full)) continue;
                var text = File.ReadAllText(full, Encoding.UTF8);
                if (MapRecipeParser.FormatOf(text) != MapRecipeFormats.NewMap) continue;
                if (MapRecipeParser.Parse(pack.Id, text).Recipe is NewMapRecipe recipe) recipes.Add(recipe);
            }

            if (recipes.Count == 0) continue;
            var table = pack.Tables.FirstOrDefault(item => string.Equals(item.Name, "MapInfoEx", StringComparison.Ordinal));
            if (table is null) continue;
            foreach (var row in table.Rows)
            {
                if (!int.TryParse(row.ValueOf("ID")?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var id)) continue;
                var fileName = row.ValueOf("FileName")?.Replace('\\', '/').Trim() ?? string.Empty;
                var stem = Path.GetFileNameWithoutExtension(fileName[(fileName.LastIndexOf('/') + 1)..]);
                var recipe = recipes.FirstOrDefault(item => string.Equals(item.NewName, stem, StringComparison.OrdinalIgnoreCase));
                if (recipe is null) continue;
                var like = pack.RowLikes.FirstOrDefault(item => string.Equals(item.Target, "MapInfoEx:" + id.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal));
                var baseId = like is not null && like.Source.StartsWith("MapInfoEx:", StringComparison.Ordinal) && int.TryParse(like.Source["MapInfoEx:".Length..], NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) ? parsed : 0;
                found.Add(new NewMapDefinition(pack.Id, id, row.ValueOf("Name")?.Trim() ?? string.Empty, baseId, recipe));
            }
        }

        return found;
    }

    public static IReadOnlySet<string> CreatedNames(IEnumerable<ContentPack> packs, string? contentFolder)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (contentFolder is null) return names;
        foreach (var definition in Read(packs, contentFolder))
        {
            foreach (var extension in definition.Recipe.Extensions) names.Add(definition.Recipe.NewName + extension);
        }

        return names;
    }

    public static void RegisterAliases(IEnumerable<ContentPack> packs, string contentFolder)
    {
        foreach (var definition in Read(packs, contentFolder))
        {
            foreach (var extension in definition.Recipe.Extensions) ClientFiles.Alias(definition.Recipe.NewName + extension, definition.Recipe.BaseName + extension);
        }
    }

    public static void SeedGeometry(IDictionary<ushort, ZoneGeometry> geometry, IEnumerable<ContentPack> packs, string contentFolder)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        foreach (var definition in Read(packs, contentFolder))
        {
            if (definition.MapId is < 1 or > ushort.MaxValue || geometry.ContainsKey((ushort)definition.MapId)) continue;
            if (definition.BaseMapId is < 1 or > ushort.MaxValue || !geometry.TryGetValue((ushort)definition.BaseMapId, out var baseGeometry)) continue;
            geometry[(ushort)definition.MapId] = baseGeometry;
        }
    }
}
