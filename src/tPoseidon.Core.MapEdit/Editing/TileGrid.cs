using tPoseidon.Core.MapArt;

namespace tPoseidon.Core.MapEdit;

public sealed class TileGrid
{
    private readonly Func<int, int, uint> _original;
    private readonly IReadOnlyList<int> _setSizes;

    public TileGrid(IReadOnlyList<TileLayerInfo> layers, IReadOnlyList<int> setSizes, Func<int, int, uint> original)
    {
        Layers = layers ?? throw new ArgumentNullException(nameof(layers));
        _setSizes = setSizes ?? throw new ArgumentNullException(nameof(setSizes));
        _original = original ?? throw new ArgumentNullException(nameof(original));
    }

    public IReadOnlyList<TileLayerInfo> Layers { get; }

    public int SetCount => _setSizes.Count;

    public static TileGrid From(MapRenderer art)
    {
        ArgumentNullException.ThrowIfNull(art);
        return new TileGrid(art.TileLayers, art.Source.TileSets.Select(set => set.TileCount).ToList(), art.OriginalCell);
    }

    public int SetSize(int set) => set >= 0 && set < _setSizes.Count ? _setSizes[set] : 0;

    public TileLayerInfo? Find(int layer) => Layers.FirstOrDefault(item => item.Index == layer);

    public uint Original(int layer, int index) => _original(layer, index);

    public bool IsValid(uint cell)
    {
        var set = (int)((cell >> 16) & 0xFF);
        var index = (int)(cell & 0xFFFF);
        return (cell >> 26) == 0 && set < _setSizes.Count && index < _setSizes[set];
    }

    public static uint Compose(int set, int index, bool flipX, bool flipY) =>
        (uint)((set & 0xFF) << 16) | (uint)(index & 0xFFFF) | (flipX ? 1u << 24 : 0) | (flipY ? 1u << 25 : 0);

    public static (int Set, int Index, bool FlipX, bool FlipY) Split(uint cell) =>
        ((int)((cell >> 16) & 0xFF), (int)(cell & 0xFFFF), ((cell >> 24) & 1) != 0, ((cell >> 24) & 2) != 0);
}
