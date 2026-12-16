using System.Collections.Concurrent;
using tPoseidon.Core.ClientArt;
using tPoseidon.Core.MapArt;

namespace tPoseidon.Core.MapEdit;

public interface IMapDataSource
{
    string ConfigFile { get; }

    IReadOnlyList<MapListEntry> Maps { get; }

    IReadOnlyList<CharacterEntry> Npcs { get; }

    IReadOnlyList<CharacterEntry> Monsters { get; }

    MapDocument LoadDocument(int mapId);

    MapRenderer? LoadArt(MapListEntry map);

    ClientPicture? LoadOverview(MapListEntry map);

    SpriteFrame? LoadSprite(string clientRelativeFile);

    GateDonor? FindGateDonor(MapListEntry target) => null;

    IReadOnlyList<int> UsedMapIds => Maps.Select(map => map.Id).ToList();

    bool MapFileTaken(string md3Name) => Maps.Any(map => string.Equals(map.Md3Name, md3Name, StringComparison.OrdinalIgnoreCase));

    MapListEntry? PlanNewMap(NewMapRequest request) => null;

    IReadOnlyList<string> BaseExtensions(MapListEntry map) => [".md3", ".bac", ".lyr", ".til"];

    IReadOnlyList<ShopSellerEntry> ShopSellers(MapListEntry map) => [];

    string? ItemName(int itemId) => null;

    IReadOnlyList<CatalogChoice> SearchItems(string text, int maximum) => [];

    IReadOnlyList<Scripts.OriginalMessage> OriginalMessages(string messageTable) => [];

    IReadOnlyList<int> FreeShadowNpcTypes
    {
        get
        {
            var used = Npcs.Concat(Monsters).Select(entry => entry.Id).ToHashSet();
            return Enumerable.Range(ThirdEye.FirstNpcType, ClientCharacterLimit - ThirdEye.FirstNpcType + 1).Where(id => !used.Contains(id)).ToList();
        }
    }

    const int ClientCharacterLimit = 18037;
}

public sealed record CatalogChoice(long Id, string Name);

public sealed class MapLoadException : Exception
{
    public MapLoadException(string message)
        : base(message)
    {
    }

    public MapLoadException(string message, Exception inner)
        : base(message, inner)
    {
    }
}

public sealed class SpriteCache
{
    public const int Capacity = 6000;

    private readonly ConcurrentDictionary<string, SpriteFrame?> _frames = new(StringComparer.OrdinalIgnoreCase);
    private readonly Func<string, SpriteFrame?> _load;

    public SpriteCache(Func<string, SpriteFrame?> load)
    {
        _load = load ?? throw new ArgumentNullException(nameof(load));
    }

    public int Count => _frames.Count;

    public SpriteFrame? Get(string file)
    {
        ArgumentNullException.ThrowIfNull(file);
        if (file.Length == 0) return null;
        if (_frames.TryGetValue(file, out var known)) return known;
        var frame = _load(file);
        if (_frames.Count >= Capacity) _frames.Clear();
        _frames[file] = frame;
        return frame;
    }

    public void Clear() => _frames.Clear();
}
