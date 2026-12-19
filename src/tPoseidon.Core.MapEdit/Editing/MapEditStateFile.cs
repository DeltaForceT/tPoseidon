using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using tPoseidon.Core.Content;

namespace tPoseidon.Core.MapEdit;

public static class MapEditStateFile
{
    public const string FileName = "edit-state.json";
    public const int FormatVersion = 1;

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public static string PathOf(string contentFolder, string packId)
    {
        ArgumentException.ThrowIfNullOrEmpty(contentFolder);
        ArgumentException.ThrowIfNullOrEmpty(packId);
        return Path.Combine(contentFolder, packId, FileName);
    }

    public static void Write(string contentFolder, string packId, string packFile, EditState baseline, EditState state)
    {
        ArgumentNullException.ThrowIfNull(baseline);
        ArgumentNullException.ThrowIfNull(state);
        var stored = new StoredState(FormatVersion, HashOf(File.ReadAllBytes(packFile)), HashOf(Encoding.UTF8.GetBytes(baseline.Fingerprint())), StateDto.From(state));
        var path = PathOf(contentFolder, packId);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(stored, Options), new UTF8Encoding(false));
        File.Move(temporary, path, true);
    }

    public static EditState? Read(string contentFolder, string packId, EditState baseline)
    {
        ArgumentNullException.ThrowIfNull(baseline);
        var path = PathOf(contentFolder, packId);
        var packFile = Path.Combine(contentFolder, packId + PackReader.FileSuffix);
        if (!File.Exists(path) || !File.Exists(packFile)) return null;
        StoredState? stored;
        try
        {
            stored = JsonSerializer.Deserialize<StoredState>(File.ReadAllText(path), Options);
        }
        catch (JsonException)
        {
            return null;
        }

        if (stored is not { State: { } state } || stored.Version != FormatVersion) return null;
        if (!string.Equals(stored.Pack, HashOf(File.ReadAllBytes(packFile)), StringComparison.Ordinal)) return null;
        if (!string.Equals(stored.Baseline, HashOf(Encoding.UTF8.GetBytes(baseline.Fingerprint())), StringComparison.Ordinal)) return null;
        return state.ToState();
    }

    private static string HashOf(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    private sealed record StoredState(int Version, string Pack, string Baseline, StateDto? State);

    private sealed record TileDto(int Layer, int Index, uint Value);

    private sealed record StateDto(
        List<EditNpc>? Npcs,
        List<EditPoint>? Points,
        List<EditRegion>? Regions,
        List<EditSpawnRow>? Spawns,
        List<EditArtObject>? Art,
        Dictionary<int, byte>? Cells,
        List<TileDto>? Tiles,
        int NextKey)
    {
        public static StateDto From(EditState state) => new(
            [.. state.Npcs],
            [.. state.Points],
            [.. state.Regions],
            [.. state.Spawns],
            [.. state.Art],
            state.Cells.ToDictionary(pair => pair.Key, pair => pair.Value),
            [.. state.TileCells.Select(pair => new TileDto(pair.Key.Layer, pair.Key.Index, pair.Value))],
            state.NextKey);

        public EditState ToState() => new(
            (Npcs ?? []).ToImmutableList(),
            (Points ?? []).ToImmutableList(),
            (Regions ?? []).ToImmutableList(),
            (Spawns ?? []).ToImmutableList(),
            (Cells ?? []).ToImmutableDictionary(),
            NextKey)
        {
            Art = (Art ?? []).ToImmutableList(),
            TileCells = (Tiles ?? []).ToImmutableDictionary(tile => (tile.Layer, tile.Index), tile => tile.Value),
        };
    }
}
