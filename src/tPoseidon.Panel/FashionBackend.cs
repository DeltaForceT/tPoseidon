using System.Data.Common;
using System.Globalization;
using tPoseidon.Core.ClientArt;
using tPoseidon.Core.ClientArt.Outfits;
using tPoseidon.Core.Common;
using tPoseidon.Core.Content;
using tPoseidon.Core.Data;
using tPoseidon.Core.LibConfig;
using tPoseidon.Hosting;
using tPoseidon.Hosting.Content;
using tPoseidon.Hosting.Database;
using tPoseidon.Hosting.Shops;

namespace tPoseidon.Panel;

public sealed record FashionData(FashionStore Store, OutfitRenderer Renderer, ClientArtLibrary? Icons, IReadOnlyDictionary<int, string> Species);

public sealed record FashionCharacter(string Name, int Level, int CharacterType, int Hair)
{
    public string Display => Loc.F(Str.FashionCharacterLine, Name, Level.ToString(CultureInfo.InvariantCulture));
}

public sealed record FashionSeller(int MapId, string MapName, string NpcName, int NpcType, string Table, int? X, int? Y)
{
    public string Display => Loc.F(Str.FashionSellerLine, MapName, NpcName, Table);
}

public sealed record FashionLook(int NpcType, string Name);

public sealed record FashionPlaces(IReadOnlyList<FashionSeller> Sellers, IReadOnlyList<FashionLook> Looks);

public interface IFashionBackend
{
    bool CanPublish { get; }

    bool ClientRunning { get; }

    bool ServersRunning { get; }

    string CatalogStamp => string.Empty;

    Task<FashionData> LoadAsync();

    Task<IReadOnlyList<FashionCharacter>> CharactersAsync();

    Task<FashionPlaces> PlacesAsync();

    FashionSales LoadSales();

    void SaveSales(FashionSales sales);

    Task<int> SellInMyShopAsync(string name, IReadOnlyList<FashionPiece> pieces, int cash, int hours);

    Task SellAtNpcAsync(FashionSeller seller, IReadOnlyList<long> itemIds);

    Task TakeOffSaleAsync(IReadOnlyCollection<long> itemIds);

    Task<bool> RestartAndPlayAsync();

    Task<string> PublishAsync();
}

public sealed class FashionBackend : IFashionBackend, IDisposable
{
    private const int CharacterLimit = 200;
    private const string SpeciesTable = "ChrTypeInfo";

    private readonly PanelHost _host;
    private readonly ContentPacksBackend _packs;
    private readonly ShopsBackend _shops;

    public FashionBackend(PanelHost host)
    {
        _host = host ?? throw new ArgumentNullException(nameof(host));
        _packs = new ContentPacksBackend(host.Paths, () => host.Settings);
        _shops = new ShopsBackend(host.Paths, () => host.Settings);
    }

    public bool CanPublish => _packs.PublishTarget();

    public bool ClientRunning => _host.Settings is { } settings && !string.IsNullOrWhiteSpace(settings.ClientFolder) && RunningClient.IsRunning(Path.Combine(settings.ClientFolder, settings.ClientExecutable));

    public bool ServersRunning => _host.AnyServerRunning();

    public string CatalogStamp => _packs.CatalogStamp();

    public async Task<FashionData> LoadAsync()
    {
        var client = _host.Settings?.ClientFolder;
        if (string.IsNullOrWhiteSpace(client) || !Directory.Exists(client)) throw new HostingException(Loc.T(Str.FashionNoClient));
        var data = await _packs.LoadBaseAsync().ConfigureAwait(false);
        var full = await _packs.LoadFullAsync().ConfigureAwait(false);
        return await Task.Run(() =>
        {
            var folder = new ContentPackFolder(_packs.PackFolder, new PackRemovalGuard(_packs.HolderLookup()), () => data);
            var store = new FashionStore(folder, data, FashionWardrobe.Read(full), name => PatchedClient.Locate(ClientFiles.Combine(client, name)) is { } path ? File.ReadAllBytes(path) : null, _packs.Options);
            var renderer = new OutfitRenderer(client, message => LogHub.Post(LogHub.PanelSource, LogLevel.Warn, message));
            return new FashionData(store, renderer, ClientArt.For(client), SpeciesNames(data));
        }).ConfigureAwait(false);
    }

    public Task<IReadOnlyList<FashionCharacter>> CharactersAsync() => Task.Run<IReadOnlyList<FashionCharacter>>(() =>
    {
        if (_host.Settings is not { } settings || string.IsNullOrWhiteSpace(settings.Database.Connection)) return [];
        var account = _host.PlayAccountName;
        return DatabaseAdmin.FindCharacters(settings.Database, account, CharacterLimit)
            .Where(found => string.Equals(found.AccountName, account, StringComparison.OrdinalIgnoreCase) && found.CharacterType is >= 1 and <= OutfitRules.CharacterTypes)
            .Select(found => new FashionCharacter(found.Name, found.Level, found.CharacterType, found.Hair))
            .ToList();
    });

    public Task<FashionPlaces> PlacesAsync() => Task.Run(() =>
    {
        var source = _shops.LoadSource();
        var editor = new ShopsEditor(source, ShopOverrides.Load(_shops.OverridesPath));
        var names = source.Catalog.CharacterNames;
        var sellers = source.Maps
            .SelectMany(map => editor.Sellers(map).Where(seller => seller.Kind == SellerKind.Shop && seller.HasMapPoint && seller.ItemTable.Length > 0).Select(seller =>
            {
                var point = source.PointAt(map.Id, (ushort)seller.PosId, MapPointTypes.Shop);
                return new FashionSeller(map.Id, map.Name, names.GetValueOrDefault(seller.NpcType) is { Length: > 0 } name ? name : seller.NpcType.ToString(CultureInfo.InvariantCulture), seller.NpcType, seller.ItemTable, point?.X, point?.Y);
            }))
            .OrderBy(seller => seller.MapName, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(seller => seller.NpcName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        var looks = names.Where(entry => entry.Value.Length > 0 && entry.Key is > 0 and <= ushort.MaxValue && source.Catalog.IsNpcPicture(entry.Key))
            .Select(entry => new FashionLook(entry.Key, entry.Value))
            .OrderBy(look => look.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(look => look.NpcType)
            .ToList();
        return new FashionPlaces(sellers, looks);
    });

    public FashionSales LoadSales() => FashionSalesFile.Load(_host.Paths);

    public void SaveSales(FashionSales sales) => FashionSalesFile.Save(_host.Paths, sales);

    public Task<int> SellInMyShopAsync(string name, IReadOnlyList<FashionPiece> pieces, int cash, int hours) => Task.Run(() =>
    {
        var store = _shops.OpenStore() ?? throw new HostingException(Loc.T(Str.ShopsBackendTheServerIsNotSet));
        try
        {
            var target = _shops.PublishTarget();
            var known = store.ListGoods();
            var wanted = pieces.Select(piece => (int)piece.ItemId).Order().ToList();
            var same = known.FirstOrDefault(goods => goods.Items.Select(item => item.ItemIndex).Order().SequenceEqual(wanted));
            var taken = known.Select(goods => goods.GoodsCode);
            if (target is { } found && File.Exists(found.BaseFile)) taken = taken.Concat(ClientGoodsCatalog.Entries(File.ReadAllBytes(found.BaseFile)).Select(entry => entry.GoodsCode));
            var code = same?.GoodsCode ?? taken.DefaultIfEmpty(0).Max() + 1;
            ShopGoodsAdmin.Add(store, new ShopGoodsRequest(code, name, string.Join(",", pieces.Select(piece => string.Create(CultureInfo.InvariantCulture, $"{piece.ItemId}x1@{ShopGoodsAdmin.DefaultItemClass}"))), cash, hours, ClientGoodsCatalog.CharacterCategory, string.Empty));
            var layout = MyShopLayout.Load(_host.Paths);
            layout.Wearers[code] = new ShopWearer(pieces.Aggregate(uint.MaxValue, (shared, piece) => piece.Base.CharacterTypes == 0 ? shared : shared & piece.Base.CharacterTypes), pieces.Max(piece => piece.Level));
            layout.Save(MyShopLayout.PathOf(_host.Paths));
            if (target is { } built && File.Exists(built.BaseFile)) ClientGoodsStep.Write(built.Paths, built.BaseFile, store.ListGoods());
            return code;
        }
        catch (DbException ex)
        {
            throw new HostingException(ex.Message, null, ex);
        }
    });

    public Task SellAtNpcAsync(FashionSeller seller, IReadOnlyList<long> itemIds) => Task.Run(() => EditShops(overrides =>
    {
        foreach (var id in itemIds.Select(id => (int)id).Where(id => !overrides.Goods.Any(entry => entry.Table == seller.Table && entry.ItemId == id && !entry.Remove)))
        {
            overrides.Goods.Add(new ShopGoodsOverride { Table = seller.Table, ItemId = id, PurchaseRate = 0f, SellingRate = 0f, OutOfStock = false });
        }

        return true;
    }));

    public Task TakeOffSaleAsync(IReadOnlyCollection<long> itemIds) => Task.Run(() =>
    {
        EditShops(overrides => overrides.Goods.RemoveAll(entry => itemIds.Contains(entry.ItemId)) + overrides.GoodsOrder.Sum(order => order.ItemIds.RemoveAll(id => itemIds.Contains(id))) > 0);
        var sales = LoadSales();
        SaveSales(sales.Without(itemIds));
        if (_shops.OpenStore() is not { } store) return;
        try
        {
            var gone = store.ListGoods().Where(goods => goods.Items.Any(item => itemIds.Contains(item.ItemIndex))).ToList();
            foreach (var goods in gone) store.RemoveGoods(goods.GoodsCode);
            var layout = MyShopLayout.Load(_host.Paths);
            var marked = layout.Wearers.Count;
            foreach (var goods in gone) layout.Wearers.Remove(goods.GoodsCode);
            if (layout.Wearers.Count != marked) layout.Save(MyShopLayout.PathOf(_host.Paths));
            if (gone.Count > 0 && _shops.PublishTarget() is { } target && File.Exists(target.BaseFile)) ClientGoodsStep.Write(target.Paths, target.BaseFile, store.ListGoods());
        }
        catch (DbException ex)
        {
            throw new HostingException(ex.Message, null, ex);
        }
    });

    public async Task<bool> RestartAndPlayAsync()
    {
        if (ServersRunning) await _host.StopAllAsync().ConfigureAwait(true);
        await _host.StartAllAsync().ConfigureAwait(true);
        return ServersRunning && await _host.LaunchClientAsync().ConfigureAwait(true);
    }

    public Task<string> PublishAsync() => _packs.PublishAsync();

    public void Dispose()
    {
        _packs.Dispose();
        _shops.Dispose();
    }

    public static bool IsFailure(Exception ex) => ShopsBackend.IsDatabaseFailure(ex) || ex is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException;

    private void EditShops(Func<ShopOverrides, bool> edit)
    {
        var overrides = ShopOverrides.Load(_shops.OverridesPath);
        if (edit(overrides)) overrides.Save(_shops.OverridesPath);
    }

    private static Dictionary<int, string> SpeciesNames(ContentBase data)
    {
        var names = new Dictionary<int, string>();
        if (!data.Store.TryFind(SpeciesTable, out var table)) return names;
        data.Store.ForEachRow(table, row =>
        {
            if (row.TryGetValue("ChrType", out var number) && int.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out var id) && row.TryGetValue("Name", out var name) && name.Trim().Length > 0) names.TryAdd(id, name.Trim());
        });
        return names;
    }
}
