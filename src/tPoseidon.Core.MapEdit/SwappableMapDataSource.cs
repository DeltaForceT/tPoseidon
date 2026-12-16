using tPoseidon.Core.ClientArt;
using tPoseidon.Core.MapArt;

namespace tPoseidon.Core.MapEdit;

public sealed class SwappableMapDataSource(IMapDataSource inner) : IMapDataSource
{
    private IMapDataSource _inner = inner ?? throw new ArgumentNullException(nameof(inner));

    public IMapDataSource Current => Volatile.Read(ref _inner);

    public void Swap(IMapDataSource fresh)
    {
        ArgumentNullException.ThrowIfNull(fresh);
        Volatile.Write(ref _inner, fresh);
    }

    public string ConfigFile => Current.ConfigFile;

    public IReadOnlyList<MapListEntry> Maps => Current.Maps;

    public IReadOnlyList<CharacterEntry> Npcs => Current.Npcs;

    public IReadOnlyList<CharacterEntry> Monsters => Current.Monsters;

    public IReadOnlyList<int> UsedMapIds => Current.UsedMapIds;

    public IReadOnlyList<int> FreeShadowNpcTypes => Current.FreeShadowNpcTypes;

    public MapDocument LoadDocument(int mapId) => Current.LoadDocument(mapId);

    public MapRenderer? LoadArt(MapListEntry map) => Current.LoadArt(map);

    public ClientPicture? LoadOverview(MapListEntry map) => Current.LoadOverview(map);

    public SpriteFrame? LoadSprite(string clientRelativeFile) => Current.LoadSprite(clientRelativeFile);

    public GateDonor? FindGateDonor(MapListEntry target) => Current.FindGateDonor(target);

    public bool MapFileTaken(string md3Name) => Current.MapFileTaken(md3Name);

    public MapListEntry? PlanNewMap(NewMapRequest request) => Current.PlanNewMap(request);

    public IReadOnlyList<string> BaseExtensions(MapListEntry map) => Current.BaseExtensions(map);

    public IReadOnlyList<ShopSellerEntry> ShopSellers(MapListEntry map) => Current.ShopSellers(map);

    public string? ItemName(int itemId) => Current.ItemName(itemId);

    public IReadOnlyList<CatalogChoice> SearchItems(string text, int maximum) => Current.SearchItems(text, maximum);

    public IReadOnlyList<Scripts.OriginalMessage> OriginalMessages(string messageTable) => Current.OriginalMessages(messageTable);
}
