using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using tPoseidon.Core.Common;
using tPoseidon.Core.LibConfig;

namespace tPoseidon.Core.Content;

public sealed record MapLookRecipe(string Pack, string BaseName, string LookName, IReadOnlyDictionary<string, string> BaseHashes, IReadOnlyDictionary<string, string> LookHashes) : MapRecipe(Pack)
{
    public override string Format => MapRecipeFormats.MapLook;

    public override string Subject => LookName;
}

public static class MapLooks
{
    public const string PackId = "event-looks";
    public const string Marker = "_event";

    private static readonly DateTime FirstVersion = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    private const int HeaderSize = 96;
    private const int LayerHeaderSize = 20;
    private const int LayerCountAt = 4 + (16 * 4);
    private const int RegionCountAt = 4 + (17 * 4);
    private const int PointCountAt = 4 + (18 * 4);
    private const int RegionBytes = 32;
    private const int PointBytes = 24;

    public static IReadOnlyList<string> Find(string mapFolder, string md3FileName)
    {
        ArgumentNullException.ThrowIfNull(mapFolder);
        ArgumentNullException.ThrowIfNull(md3FileName);
        var stem = StemOf(md3FileName);
        if (stem.Length == 0 || !Directory.Exists(mapFolder) || Read(mapFolder, stem) is not { } original) return [];
        return Directory.EnumerateFiles(mapFolder, stem + Marker + "*.md3")
            .Select(path => Path.GetFileNameWithoutExtension(path))
            .Where(look => MapRecipeParser.IsStem(look) && MapRecipeParser.RequiredExtensions.All(extension => ClientFiles.Locate(Path.Combine(mapFolder, look + extension)) is not null))
            .Where(look => Read(mapFolder, look) is { } other && other.CellsX == original.CellsX && other.CellsY == original.CellsY)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public static string? Recipe(int mapId, string mapFolder, string md3FileName, string look)
    {
        ArgumentNullException.ThrowIfNull(look);
        var stem = StemOf(md3FileName);
        if (!Find(mapFolder, md3FileName).Contains(look, StringComparer.OrdinalIgnoreCase) || Read(mapFolder, stem) is not { } original || Read(mapFolder, look) is not { } dressed) return null;
        using var stream = new MemoryStream();
        using (var json = new Utf8JsonWriter(stream))
        {
            json.WriteStartObject();
            json.WriteString("format", MapRecipeFormats.MapLook);
            json.WriteString("recipeVersion", MapRecipeFormats.Version);
            json.WriteString("baseName", stem);
            json.WriteString("lookName", look);
            json.WriteNumber("mapId", mapId);
            json.WriteNumber("cellsX", original.CellsX);
            json.WriteNumber("cellsY", original.CellsY);
            json.WriteStartArray("runs");
            foreach (var run in Runs(original.CellAttributes, dressed.CellAttributes, original.CellsX))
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
            json.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    public static bool Save(ContentPackFolder folder, string name, IReadOnlyDictionary<int, string> recipes)
    {
        ArgumentNullException.ThrowIfNull(folder);
        ArgumentNullException.ThrowIfNull(recipes);
        var home = Path.Combine(folder.Folder, PackId, "files");
        var wanted = recipes.ToDictionary(entry => "map-" + entry.Key.ToString(CultureInfo.InvariantCulture) + ".json", entry => Encoding.UTF8.GetBytes(entry.Value), StringComparer.OrdinalIgnoreCase);
        var draft = folder.OpenDraft(PackId);
        if (wanted.Count == 0)
        {
            if (draft is null) return false;
            Finish(folder.Remove(PackId));
            Prune(home, wanted.Keys);
            return true;
        }

        var files = wanted.OrderBy(entry => entry.Key, StringComparer.Ordinal).Select(entry => new PackFile("files/" + entry.Key, entry.Value.Length, Convert.ToHexString(SHA256.HashData(entry.Value)).ToLowerInvariant(), 0, 0)).ToList();
        var whole = wanted.All(entry => File.Exists(Path.Combine(home, entry.Key)) && File.ReadAllBytes(Path.Combine(home, entry.Key)).AsSpan().SequenceEqual(entry.Value));
        if (draft is not null && whole && folder.Find(PackId) is { Enabled: true } && draft.Files.Select(file => (file.Path, file.Sha256)).SequenceEqual(files.Select(file => (file.Path, file.Sha256)))) return false;
        Directory.CreateDirectory(home);
        foreach (var (file, bytes) in wanted) File.WriteAllBytes(Path.Combine(home, file), bytes);
        var isNew = draft is null;
        draft ??= new PackDraft(PackId, name) { Version = 0 };
        draft.Version = Math.Max(draft.Version + 1, Math.Clamp((int)((DateTime.UtcNow - FirstVersion).TotalMinutes / 10), 1, PackReader.MaxPackVersion));
        draft.SetFiles(files);
        Finish(isNew ? folder.Create(draft) : folder.Save(draft));
        if (folder.Find(PackId) is { Enabled: false }) Finish(folder.Enable(PackId));
        Prune(home, wanted.Keys);
        return true;
    }

    public static byte[] Dress(byte[] original, byte[] look, string name)
    {
        ArgumentNullException.ThrowIfNull(original);
        ArgumentNullException.ThrowIfNull(look);
        var (plain, dressed) = (Sections(original), Sections(look));
        if (plain.Grid != dressed.Grid) throw new MapPatchException(ContentMessages.RecipeGridDiffers, name, dressed.Grid, plain.Grid);
        var body = plain.PointsEnd - plain.LayersEnd;
        var output = new byte[dressed.LayersEnd + body + look.Length - dressed.PointsEnd];
        look.AsSpan(0, dressed.LayersEnd).CopyTo(output);
        original.AsSpan(plain.LayersEnd, body).CopyTo(output.AsSpan(dressed.LayersEnd));
        look.AsSpan(dressed.PointsEnd).CopyTo(output.AsSpan(dressed.LayersEnd + body));
        original.AsSpan(RegionCountAt, 8).CopyTo(output.AsSpan(RegionCountAt));
        return output;
    }

    private static (int LayersEnd, int PointsEnd, string Grid) Sections(byte[] md3)
    {
        if (md3.Length < HeaderSize || Md3ZoneGeometryReader.Read(md3) is not { } geometry) throw new MapPatchException(ContentMessages.RecipeNotMd3);
        var layersEnd = HeaderSize;
        var layers = BinaryPrimitives.ReadInt32LittleEndian(md3.AsSpan(LayerCountAt));
        for (var layer = 0; layer < layers; layer++)
        {
            layersEnd += LayerHeaderSize + (BinaryPrimitives.ReadInt32LittleEndian(md3.AsSpan(layersEnd + 4)) * BinaryPrimitives.ReadInt32LittleEndian(md3.AsSpan(layersEnd + 8)));
        }

        var pointsEnd = layersEnd + (BinaryPrimitives.ReadInt32LittleEndian(md3.AsSpan(RegionCountAt)) * RegionBytes) + (BinaryPrimitives.ReadInt32LittleEndian(md3.AsSpan(PointCountAt)) * PointBytes);
        return pointsEnd > md3.Length ? throw new MapPatchException(ContentMessages.RecipeNotMd3) : (layersEnd, pointsEnd, geometry.CellsX + "x" + geometry.CellsY);
    }

    private static IEnumerable<AttributeRun> Runs(byte[] before, byte[] after, int width)
    {
        for (var index = 0; index < before.Length;)
        {
            if (before[index] == after[index])
            {
                index++;
                continue;
            }

            var end = index + 1;
            while (end < before.Length && end % width != 0 && before[end] == before[index] && after[end] == after[index]) end++;
            yield return new AttributeRun(index % width, index / width, end - index, before[index], after[index]);
            index = end;
        }
    }

    private static ZoneGeometry? Read(string mapFolder, string stem) => ClientFiles.Locate(Path.Combine(mapFolder, stem + ".md3")) is { } path ? Md3ZoneGeometryReader.Read(path) : null;

    private static string StemOf(string md3FileName) => Path.GetFileNameWithoutExtension(ClientFiles.Normalize(md3FileName.Trim()));

    private static void Finish(PackFolderResult result)
    {
        if (!result.Done) throw new IOException(result.Refusal);
    }

    private static void Prune(string home, IEnumerable<string> keep)
    {
        if (!Directory.Exists(home)) return;
        foreach (var path in Directory.EnumerateFiles(home, "map-*.json").Where(path => !keep.Contains(Path.GetFileName(path), StringComparer.OrdinalIgnoreCase)).ToList()) File.Delete(path);
        if (Directory.EnumerateFileSystemEntries(home).Any()) return;
        Directory.Delete(home);
        if (Path.GetDirectoryName(home) is { } parent && !Directory.EnumerateFileSystemEntries(parent).Any()) Directory.Delete(parent);
    }
}
