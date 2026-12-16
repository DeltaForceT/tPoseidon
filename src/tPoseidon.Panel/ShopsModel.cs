using tPoseidon.Core.Content;
using System.Globalization;
using tPoseidon.Core.ClientArt;
using tPoseidon.Core.LibConfig;
using tPoseidon.Hosting;
using tPoseidon.Hosting.Shops;

namespace tPoseidon.Panel;

public sealed record ShopMapRow(ShopMap Map, bool Edited, int MissingPoints)
{
    public string Display => Map.Id.ToString(CultureInfo.InvariantCulture) + "  " + Map.Name + (Edited ? Loc.T(Str.ShopsModelEdited) : string.Empty) + (MissingPoints > 0 ? Loc.T(Str.ShopsModelNoMapPoint) : string.Empty);
}

public sealed record SellerRow(SellerView View)
{
    public string Display =>
        Loc.F(Str.ShopsModelNpcPoint, (View.Kind == SellerKind.Shop ? Loc.T(Str.ShopsModelShop) : Loc.T(Str.ShopsModelSkillShop)), View.NpcType.ToString(CultureInfo.InvariantCulture), View.PosId.ToString(CultureInfo.InvariantCulture), View.ItemTable, (View.HasMapPoint ? string.Empty : Loc.T(Str.ShopsModelNoMapPoint)), (View.Added ? Loc.T(Str.ShopsModelNew) : View.Edited ? Loc.T(Str.ShopsModelEdited) : string.Empty));
}

public sealed class GoodsRow
{
    public GoodsRow(GoodsView view, GmArt? art = null)
    {
        View = view;
        Art = art;
        PurchaseText = Format(view.PurchaseRate);
        SellingText = Format(view.SellingRate);
        OutOfStock = view.OutOfStock;
    }

    public GoodsView View { get; }

    public GmArt? Art { get; }

    public int ItemId => View.ItemId;

    public string ItemName => View.ItemName;

    public string State => View.Added ? "new" : View.Edited ? "edited" : string.Empty;

    public string PurchaseText { get; set; }

    public string SellingText { get; set; }

    public bool OutOfStock { get; set; }

    public static string Format(float value) => value.ToString("0.###", CultureInfo.InvariantCulture);
}

public sealed record ItemChoice(int Id, string Name, GmArt? Art = null)
{
    public string Display => Id.ToString(CultureInfo.InvariantCulture) + "  " + Name;
}

public sealed record ShopSale(ushort MapId, string MapName, SellerKind Kind, int NpcType, int PosId, string ItemTable);

public sealed record ShopReloadOutcome(IReadOnlyList<string> Applied, IReadOnlyList<string> NotConfirmed, IReadOnlyList<string> Failed);

public interface IShopReloadWatch : IDisposable
{
    Task<ShopReloadOutcome> WaitAsync(TimeSpan timeout);
}

public interface IShopsApply
{
    IReadOnlyList<string> RunningGameServers();

    IShopReloadWatch Watch(IReadOnlyList<string> servers);

    void Log(string line);

    void Warn(string title, string detail);
}

public sealed class ShopsModel
{
    public const string ReloadedMarker = "shop overrides reloaded:";
    public const string FailedMarker = "[shops] failed to load";
    public const int MaxItemResults = 200;

    private static readonly TimeSpan ApplyTimeout = TimeSpan.FromSeconds(10);

    private readonly Func<ShopsSource> _sourceFactory;
    private readonly string _overridesPath;
    private readonly IShopsApply _apply;
    private readonly string? _clientFolder;
    private ClientArtLibrary? _artLibrary;
    private ShopUiLayout? _layout;
    private readonly CatalogFollower _follower = new();
    private ShopsEditor? _editor;
    private ShopArt? _art;
    private bool _loaded;
    private Dictionary<int, List<ShopSale>>? _sold;
    private bool _busy;
    private bool _dirty;
    private string _savedJson = string.Empty;
    private string _problem = string.Empty;
    private string _status = Loc.T(Str.ShopsModelOpenThisPageToLoad);
    private string _mapFilter = string.Empty;
    private ShopMapRow? _selectedMap;
    private SellerRow? _selectedSeller;
    private string _itemSearch = string.Empty;
    private SellerKind _newKind = SellerKind.Shop;
    private ushort? _newPoint;
    private bool _canAddSeller;
    private string _newSellerNote = string.Empty;

    public ShopsModel(Func<ShopsSource> sourceFactory, string overridesPath, IShopsApply apply, string? clientFolder = null)
    {
        _clientFolder = clientFolder;
        _sourceFactory = sourceFactory ?? throw new ArgumentNullException(nameof(sourceFactory));
        _overridesPath = overridesPath ?? throw new ArgumentNullException(nameof(overridesPath));
        _apply = apply ?? throw new ArgumentNullException(nameof(apply));
    }

    public event Action? Changed;

    public int MapsVersion { get; private set; }

    public int SellersVersion { get; private set; }

    public int GoodsVersion { get; private set; }

    public int FormVersion { get; private set; }

    public int ItemsVersion { get; private set; }

    public List<ShopMapRow> Maps { get; } = [];

    public List<SellerRow> Sellers { get; } = [];

    public List<GoodsRow> Goods { get; } = [];

    public IReadOnlyList<ShopPreviewRow> Preview { get; private set; } = [];

    public bool PreviewPriced { get; private set; }

    public float PreviewMapRate { get; private set; }

    public ClientArtLibrary? ArtLibrary => _artLibrary ??= ClientArt.For(_clientFolder);

    public ShopUiLayout Layout => _layout ??= ShopUiLayout.Load(_clientFolder);

    public ShopArt? Art => _art;

    public GmArt? SellerArt => _selectedSeller is { } seller ? _art?.Npc(seller.View.NpcType) : null;

    public List<ItemChoice> ItemResults { get; } = [];

    public List<ushort> FreePoints { get; } = [];

    public List<string> MissingPoints { get; } = [];

    public IReadOnlyList<SellerKind> Kinds { get; } = [SellerKind.Shop, SellerKind.SkillShop];

    public ShopsEditor? Editor => _editor;

    public bool IsLoaded => _loaded;

    public bool Busy => _busy;

    public bool HasChanges => _dirty;

    public bool CanSave => _dirty && !_busy && _editor is not null;

    public bool HasProblem => _problem.Length > 0;

    public string Problem => _problem;

    public string Status => _status;

    public bool SellerIsShop => _selectedSeller?.View.Kind == SellerKind.Shop;

    public string PriceRateText { get; set; } = string.Empty;

    public string SellerTable { get; set; } = string.Empty;

    public string SellerPurchaseText { get; set; } = string.Empty;

    public string SellerSellingText { get; set; } = string.Empty;

    public string SellerScript { get; set; } = string.Empty;

    public string NewNpcTypeText { get; set; } = string.Empty;

    public string NewTable { get; set; } = string.Empty;

    public ItemChoice? SelectedItem { get; set; }

    public ShopMapRow? SelectedMap => _selectedMap;

    public SellerRow? SelectedSeller => _selectedSeller;

    public string MapFilter
    {
        get => _mapFilter;
        set
        {
            var next = value ?? string.Empty;
            if (next == _mapFilter)
            {
                return;
            }

            _mapFilter = next;
            RebuildMaps();
            Raise();
        }
    }

    public string ItemSearch
    {
        get => _itemSearch;
        set
        {
            var next = value ?? string.Empty;
            if (next == _itemSearch)
            {
                return;
            }

            _itemSearch = next;
            RebuildItemResults();
            Raise();
        }
    }

    public SellerKind NewKind
    {
        get => _newKind;
        set
        {
            if (value == _newKind)
            {
                return;
            }

            _newKind = value;
            RefreshNewSeller();
            Raise();
        }
    }

    public ushort? NewPoint
    {
        get => _newPoint;
        set => _newPoint = value;
    }

    public bool CanAddSeller => _canAddSeller;

    public string NewSellerNote => _newSellerNote;

    public string PriceRateNote =>
        _selectedMap is null || _editor is null
            ? string.Empty
            : Loc.F(Str.ShopsModelTheLibconfigRateIsA, GoodsRow.Format(_selectedMap.Map.BaseRate));

    public Func<string>? CatalogStamp { get; init; }

    public void EnsureLoaded()
    {
        var stamp = CatalogStamp?.Invoke() ?? string.Empty;
        if (!_loaded)
        {
            Reload();
            _follower.Accept(stamp);
        }
        else if (!_follower.IsCurrent(stamp))
        {
            RefreshCatalog();
            _follower.Accept(stamp);
        }
    }

    public void RefreshCatalog()
    {
        if (_editor is null || _busy)
        {
            return;
        }

        ShopsSource source;
        try
        {
            source = _sourceFactory();
        }
        catch (Exception ex) when (ex is HostingException or IOException or UnauthorizedAccessException or InvalidDataException)
        {
            _apply.Log(Loc.F(Str.ShopsModelShopsLoadFailed, ex.Message));
            return;
        }

        var map = _selectedMap?.Map.Id;
        _problem = source.Catalog.Problem ?? string.Empty;
        _editor = new ShopsEditor(source, _editor.Overrides);
        _art = new ShopArt(source.Catalog);
        _selectedMap = null;
        _selectedSeller = null;
        RebuildMaps();
        ChooseMap(map is { } id ? Maps.FirstOrDefault(row => row.Map.Id == id) : null);
        RebuildItemResults();
        Raise();
    }

    public void CatchUp()
    {
        if (_editor is null || _busy)
        {
            return;
        }

        ShopOverrides stored;
        try
        {
            stored = ShopOverrides.Load(_overridesPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            _apply.Log(Loc.F(Str.ShopsModelShopsLoadFailed, ex.Message));
            return;
        }

        var json = stored.ToJson();
        if (json == _savedJson)
        {
            return;
        }

        if (_dirty)
        {
            _editor.Overrides.TakeGoodsChanges(ShopOverrides.Parse(_savedJson), stored);
        }
        else
        {
            _editor.Replace(stored);
        }

        _savedJson = json;
        AfterEdit(_status);
    }

    public void Reload()
    {
        ShopsSource source;
        ShopOverrides overrides;
        try
        {
            (source, overrides) = ReadSources();
        }
        catch (Exception ex) when (IsReadFailure(ex))
        {
            LoadFailed(ex);
            return;
        }

        Apply(source, overrides);
    }

    public async Task EnsureLoadedAsync()
    {
        if (_loaded)
        {
            EnsureLoaded();
            return;
        }

        (ShopsSource Source, ShopOverrides Overrides) read;
        try
        {
            read = await Task.Run(ReadSources).ConfigureAwait(true);
        }
        catch (Exception ex) when (IsReadFailure(ex))
        {
            if (!_loaded)
            {
                LoadFailed(ex);
            }

            return;
        }

        if (_loaded)
        {
            return;
        }

        Apply(read.Source, read.Overrides);
        _follower.Accept(CatalogStamp?.Invoke() ?? string.Empty);
    }

    public string NpcName(int npcType) =>
        _editor?.Source.Catalog.CharacterNames.TryGetValue(npcType, out var name) == true && name.Length > 0 ? name : "#" + npcType.ToString(CultureInfo.InvariantCulture);

    public IReadOnlyList<ShopSale> SoldBy(int itemId)
    {
        if (_editor is null)
        {
            return [];
        }

        _sold ??= BuildSold();
        return _sold.TryGetValue(itemId, out var list) ? list : [];
    }

    public bool SelectSeller(ushort mapId, SellerKind kind, int npcType, int posId)
    {
        var map = Maps.FirstOrDefault(row => row.Map.Id == mapId);
        if (map is null)
        {
            if (_mapFilter.Length == 0)
            {
                return false;
            }

            _mapFilter = string.Empty;
            RebuildMaps();
            map = Maps.FirstOrDefault(row => row.Map.Id == mapId);
            if (map is null)
            {
                return false;
            }
        }

        ChooseMap(map);
        var seller = Sellers.FirstOrDefault(row => row.View.Kind == kind && row.View.NpcType == npcType && row.View.PosId == posId);
        if (seller is null)
        {
            return false;
        }

        ChooseSeller(seller);
        return true;
    }

    private (ShopsSource Source, ShopOverrides Overrides) ReadSources() => (_sourceFactory(), ShopOverrides.Load(_overridesPath));

    private static bool IsReadFailure(Exception ex) => PackFlow.IsLoadFailure(ex);

    private void LoadFailed(Exception ex)
    {
        _problem = Loc.F(Str.ShopsModelTheShopDataCouldNot, ex.Message);
        _status = Loc.T(Str.ShopsModelNothingLoaded);
        _apply.Log(Loc.F(Str.ShopsModelShopsLoadFailed, ex.Message));
        Raise();
    }

    private void Apply(ShopsSource source, ShopOverrides overrides)
    {
        _problem = source.Catalog.Problem ?? string.Empty;
        _editor = new ShopsEditor(source, overrides);
        _art = new ShopArt(source.Catalog);
        _savedJson = overrides.ToJson();
        _loaded = true;
        _dirty = false;
        _selectedMap = null;
        _selectedSeller = null;
        RebuildMaps();
        RebuildSellers();
        RebuildGoods();
        RebuildItemResults();
        UpdateMissingPoints();
        RefreshNewSeller();
        FillForms();
        _status = Loc.F(Str.ShopsModelMapsWithSellersLoaded, source.Maps.Count) + (overrides.IsEmpty ? "." : Loc.T(Str.ShopsModelWithYourSavedChanges));
        Raise();
    }

    private Dictionary<int, List<ShopSale>> BuildSold()
    {
        var found = new Dictionary<int, List<ShopSale>>();
        if (_editor is null)
        {
            return found;
        }

        foreach (var map in _editor.Source.Maps)
        {
            foreach (var seller in _editor.Sellers(map).Where(seller => seller.Kind == SellerKind.Shop))
            {
                foreach (var good in _editor.Goods(seller.ItemTable))
                {
                    if (good.OutOfStock)
                    {
                        continue;
                    }

                    if (!found.TryGetValue(good.ItemId, out var list))
                    {
                        list = [];
                        found[good.ItemId] = list;
                    }

                    list.Add(new ShopSale(map.Id, map.Name, seller.Kind, seller.NpcType, seller.PosId, seller.ItemTable));
                }
            }
        }

        return found;
    }

    public void SelectMap(ushort mapId) => ChooseMap(Maps.FirstOrDefault(row => row.Map.Id == mapId));

    public void ChooseMap(ShopMapRow? row)
    {
        _selectedMap = row is null ? null : Maps.FirstOrDefault(candidate => candidate.Map.Id == row.Map.Id);
        _selectedSeller = null;
        RebuildSellers();
        RebuildGoods();
        RefreshNewSeller();
        FillForms();
        Raise();
    }

    public void ChooseSeller(SellerRow? row)
    {
        _selectedSeller = row is null ? null : Sellers.FirstOrDefault(candidate => SameSeller(candidate.View, row.View));
        RebuildGoods();
        FillForms();
        Raise();
    }

    public void ApplyPriceRate()
    {
        if (_editor is null || _selectedMap is not { } row)
        {
            return;
        }

        if (!TryRate(PriceRateText, Loc.T(Str.ShopsModelThePriceRate), out var rate))
        {
            return;
        }

        try
        {
            _editor.SetPriceRate(row.Map, rate);
        }
        catch (HostingException ex)
        {
            Fail(ex.Message);
            return;
        }

        AfterEdit(Loc.F(Str.ShopsModelThePriceRateOfIs, row.Map.Name, GoodsRow.Format(rate)));
    }

    public void ApplySeller()
    {
        if (_editor is null || _selectedSeller is not { } seller)
        {
            return;
        }

        if (!TryRate(SellerPurchaseText, Loc.T(Str.ShopsModelThePurchaseRate), out var purchase) || !TryRate(SellerSellingText, Loc.T(Str.ShopsModelTheSellingRate), out var selling))
        {
            return;
        }

        if (SellerTable.Trim().Length == 0)
        {
            Fail(Loc.T(Str.ShopsModelGiveTheSellerAGoods));
            return;
        }

        _editor.SetSeller(seller.View, SellerTable.Trim(), purchase, selling, SellerScript);
        AfterEdit(Loc.F(Str.ShopsModelSellerNpcUpdatedSaveTo, seller.View.NpcType));
    }

    public void RemoveSeller()
    {
        if (_editor is null || _selectedSeller is not { } seller)
        {
            return;
        }

        _editor.RemoveSeller(seller.View);
        _selectedSeller = null;
        AfterEdit(Loc.F(Str.ShopsModelSellerNpcRemovedFromSave, seller.View.NpcType, _selectedMap?.Map.Name));
    }

    public void RestoreSeller()
    {
        if (_editor is null || _selectedSeller is not { } seller)
        {
            return;
        }

        _editor.RestoreSeller(seller.View);
        AfterEdit(Loc.F(Str.ShopsModelSellerNpcIsBackTo, seller.View.NpcType));
    }

    public void AddSeller()
    {
        if (_editor is null || _selectedMap is not { } row)
        {
            return;
        }

        if (!int.TryParse(NewNpcTypeText.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var npcType) || npcType <= 0)
        {
            Fail(Loc.T(Str.ShopsModelGiveTheNewSellerAn));
            return;
        }

        if (_newPoint is not { } point)
        {
            Fail(Loc.T(Str.ShopsModelPickAFreeMapPoint));
            return;
        }

        try
        {
            _editor.AddSeller(row.Map, _newKind, npcType, point, NewTable.Trim(), 1f, 0f, string.Empty);
        }
        catch (HostingException ex)
        {
            Fail(ex.Message);
            return;
        }

        NewNpcTypeText = string.Empty;
        FormVersion++;
        AfterEdit(Loc.F(Str.ShopsModelNewSellerNpcOnPoint, npcType, point, row.Map.Name));
    }

    public void ApplyGoodsRows()
    {
        if (_editor is null || _selectedSeller is not { } seller || !CommitGoodsRows(seller))
        {
            return;
        }

        AfterEdit(Loc.F(Str.ShopsModelGoodsOfUpdatedSaveTo, seller.View.ItemTable));
    }

    public void MoveGoods(int itemId, int toIndex)
    {
        if (_editor is null || _selectedSeller is not { } seller || !CommitGoodsRows(seller))
        {
            return;
        }

        var name = _editor.NameOf(itemId);
        try
        {
            _editor.MoveGoods(seller.View.ItemTable, itemId, toIndex);
        }
        catch (HostingException ex)
        {
            Fail(ex.Message);
            return;
        }

        AfterEdit(Loc.F(Str.ShopsModelMovedToPlaceOfSave, name, Math.Clamp(toIndex, 0, Math.Max(0, Goods.Count - 1)) + 1, seller.View.ItemTable));
    }

    public void DropGoods(int itemId, int targetItemId, bool swap)
    {
        if (_editor is null || _selectedSeller is not { } seller || itemId == targetItemId)
        {
            return;
        }

        var target = Goods.FindIndex(row => row.ItemId == targetItemId);
        if (target < 0 || Goods.All(row => row.ItemId != itemId))
        {
            return;
        }

        if (!swap)
        {
            MoveGoods(itemId, target);
            return;
        }

        if (!CommitGoodsRows(seller))
        {
            return;
        }

        try
        {
            _editor.SwapGoods(seller.View.ItemTable, itemId, targetItemId);
        }
        catch (HostingException ex)
        {
            Fail(ex.Message);
            return;
        }

        AfterEdit(Loc.F(Str.ShopsModelAndSwappedPlacesInSave, _editor.NameOf(itemId), _editor.NameOf(targetItemId), seller.View.ItemTable));
    }

    public void ResetGoodsOrder()
    {
        if (_editor is null || _selectedSeller is not { } seller)
        {
            return;
        }

        _editor.ResetGoodsOrder(seller.View.ItemTable);
        AfterEdit(Loc.F(Str.ShopsModelTheGoodsOfAreBack, seller.View.ItemTable));
    }

    private bool CommitGoodsRows(SellerRow seller)
    {
        foreach (var row in Goods)
        {
            if (!TryRate(row.PurchaseText, Loc.F(Str.ShopsModelThePurchaseRateOf, row.ItemName), out var purchase) || !TryRate(row.SellingText, Loc.F(Str.ShopsModelTheSellingRateOf, row.ItemName), out var selling))
            {
                return false;
            }

            _editor!.SetGoods(seller.View.ItemTable, row.ItemId, purchase, selling, row.OutOfStock);
        }

        return true;
    }

    public void RemoveGoods(GoodsRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (_editor is null || _selectedSeller is not { } seller)
        {
            return;
        }

        _editor.RemoveGoods(seller.View.ItemTable, row.ItemId);
        AfterEdit(Loc.F(Str.ShopsModelRemovedFromSaveToApply, row.ItemName, seller.View.ItemTable));
    }

    public void RestoreGoods(GoodsRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (_editor is null || _selectedSeller is not { } seller)
        {
            return;
        }

        _editor.RestoreGoods(seller.View.ItemTable, row.ItemId);
        AfterEdit(Loc.F(Str.ShopsModelIsBackToTheLibconfig, row.ItemName));
    }

    public void AddSelectedItem()
    {
        if (_editor is null || _selectedSeller is not { } seller || SelectedItem is not { } item)
        {
            return;
        }

        if (Goods.Any(row => row.ItemId == item.Id))
        {
            Fail(Loc.F(Str.ShopsModelIsAlreadySoldBy, item.Name, seller.View.ItemTable));
            return;
        }

        _editor.SetGoods(seller.View.ItemTable, item.Id, 0f, 0f, false);
        AfterEdit(Loc.F(Str.ShopsModelAddedToItSellsAt, item.Name, seller.View.ItemTable));
    }

    public void Discard()
    {
        if (_editor is null)
        {
            return;
        }

        _editor.Replace(ShopOverrides.Load(_overridesPath));
        AfterEdit(Loc.T(Str.ShopsModelYourUnsavedChangesWereDropped));
        _dirty = false;
        Raise();
    }

    public async Task SaveAsync()
    {
        if (_editor is null || _busy)
        {
            return;
        }

        CatchUp();
        _busy = true;
        Raise();
        IShopReloadWatch? watch = null;
        try
        {
            var targets = _apply.RunningGameServers();
            if (targets.Count > 0)
            {
                watch = _apply.Watch(targets);
            }

            _editor.Save(_overridesPath);
            _savedJson = _editor.Overrides.ToJson();
            _dirty = false;
            CatalogHub.Notify(CatalogSources.Shops);
            _follower.Accept(CatalogStamp?.Invoke() ?? string.Empty);
            _apply.Log(Loc.F(Str.MyShopModelShopsSaved, _overridesPath));
            if (watch is null)
            {
                _status = Loc.T(Str.ShopsModelSavedNoGameServerIs);
                return;
            }

            var outcome = await watch.WaitAsync(ApplyTimeout).ConfigureAwait(true);
            _status = outcome switch
            {
                { Failed.Count: > 0 } => Loc.F(Str.ShopsModelReloadFailedOnCheckThe, string.Join(", ", outcome.Failed)),
                { NotConfirmed.Count: > 0 } => Loc.F(Str.ShopsModelSavedButDidNotConfirm, string.Join(", ", outcome.NotConfirmed)),
                _ => Loc.F(Str.ShopsModelAppliedOnPlayersSeeAdded, string.Join(", ", outcome.Applied)),
            };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _status = Loc.F(Str.ShopsModelTheChangesCouldNotBe, ex.Message);
            _apply.Log(Loc.F(Str.ShopsModelShopsSaveFailed, ex.Message));
            _apply.Warn(Loc.T(Str.ShopsModelShopsNotSaved), ex.Message);
        }
        finally
        {
            watch?.Dispose();
            _busy = false;
            Raise();
        }
    }

    private static bool SameSeller(SellerView a, SellerView b) => a.Kind == b.Kind && a.NpcType == b.NpcType && a.PosId == b.PosId;

    private void Fail(string message)
    {
        _status = message;
        Raise();
    }

    private bool TryRate(string text, string what, out float value)
    {
        if (float.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value) && value >= 0f && !float.IsInfinity(value))
        {
            return true;
        }

        Fail(Loc.F(Str.ShopsModelMustBeANumberOf, what));
        return false;
    }

    private void AfterEdit(string message)
    {
        _dirty = _editor is not null && _editor.Overrides.ToJson() != _savedJson;
        var keepSeller = _selectedSeller?.View;
        RebuildMaps();
        RebuildSellers();
        _selectedSeller = keepSeller is null ? null : Sellers.FirstOrDefault(candidate => SameSeller(candidate.View, keepSeller));
        RebuildGoods();
        UpdateMissingPoints();
        RefreshNewSeller();
        FillForms();
        _status = message;
        Raise();
    }

    private void RebuildMaps()
    {
        if (_editor is null)
        {
            return;
        }

        var keep = _selectedMap?.Map.Id;
        var filter = _mapFilter.Trim();
        Maps.Clear();
        foreach (var map in _editor.Source.Maps)
        {
            if (filter.Length > 0
                && map.Name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0
                && map.Id.ToString(CultureInfo.InvariantCulture) != filter)
            {
                continue;
            }

            var sellers = _editor.Sellers(map);
            Maps.Add(new ShopMapRow(map, _editor.PriceRateEdited(map) || sellers.Any(seller => seller.Added || seller.Edited), sellers.Count(seller => !seller.HasMapPoint)));
        }

        var kept = keep is { } id ? Maps.FirstOrDefault(row => row.Map.Id == id) : null;
        if (kept is null && _selectedMap is not null)
        {
            _selectedMap = null;
            _selectedSeller = null;
            RebuildSellers();
            RebuildGoods();
            RefreshNewSeller();
            FillForms();
        }
        else
        {
            _selectedMap = kept;
        }

        MapsVersion++;
    }

    private void RebuildSellers()
    {
        Sellers.Clear();
        if (_selectedMap is { } row && _editor is not null)
        {
            foreach (var seller in _editor.Sellers(row.Map))
            {
                Sellers.Add(new SellerRow(seller));
            }
        }

        SellersVersion++;
    }

    private void RebuildGoods()
    {
        Goods.Clear();
        Preview = [];
        PreviewPriced = false;
        PreviewMapRate = 0f;
        if (_selectedSeller is { } seller && _editor is not null && seller.View.ItemTable.Length > 0)
        {
            var views = _editor.Goods(seller.View.ItemTable);
            foreach (var view in views)
            {
                Goods.Add(new GoodsRow(view, _art?.Item(view.ItemId)));
            }

            PreviewPriced = seller.View.Kind == SellerKind.Shop;
            PreviewMapRate = _selectedMap is { } map ? _editor.PriceRate(map.Map) : 0f;
            Preview = _art?.Preview(views, PreviewMapRate, seller.View.PurchaseRate, PreviewPriced) ?? [];
        }

        GoodsVersion++;
    }

    private void RebuildItemResults()
    {
        ItemResults.Clear();
        SelectedItem = null;
        var text = _itemSearch.Trim();
        if (_editor is not null && text.Length > 0)
        {
            foreach (var item in _editor.Source.Catalog.FindItems(text, null).Take(MaxItemResults))
            {
                ItemResults.Add(new ItemChoice(item.Id, item.Name, GmPickers.Icon(item.Definition)));
            }
        }

        ItemsVersion++;
    }

    private void RefreshNewSeller()
    {
        FreePoints.Clear();
        _newPoint = null;
        _canAddSeller = false;
        _newSellerNote = string.Empty;
        if (_selectedMap is { } row && _editor is not null)
        {
            var check = _editor.CheckNewSeller(row.Map, _newKind);
            FreePoints.AddRange(check.FreePoints);
            _newPoint = check.FreePoints.Count > 0 ? check.FreePoints[0] : null;
            _canAddSeller = check.Allowed;
            _newSellerNote = check.Allowed
                ? Loc.F(Str.ShopsModelFreePointSOnA, check.FreePoints.Count, row.Map.Name)
                : check.Reason;
        }

        FormVersion++;
    }

    private void UpdateMissingPoints()
    {
        MissingPoints.Clear();
        if (_editor is null)
        {
            return;
        }

        foreach (var (map, npcType, posId, kind) in _editor.SellersWithoutMapPoint())
        {
            MissingPoints.Add(Loc.F(Str.ShopsModelNpcPointNoMapPoint, map, (kind == SellerKind.Shop ? "shop" : Loc.T(Str.ShopsModelSkillShop2)), npcType, posId));
        }
    }

    private void FillForms()
    {
        PriceRateText = _selectedMap is null || _editor is null ? string.Empty : GoodsRow.Format(_editor.PriceRate(_selectedMap.Map));
        var seller = _selectedSeller?.View;
        SellerTable = seller?.ItemTable ?? string.Empty;
        SellerPurchaseText = seller is null ? string.Empty : GoodsRow.Format(seller.PurchaseRate);
        SellerSellingText = seller is null ? string.Empty : GoodsRow.Format(seller.SellingRate);
        SellerScript = seller?.Script ?? string.Empty;
        FormVersion++;
    }

    private void Raise()
    {
        _sold = null;
        Changed?.Invoke();
    }
}
