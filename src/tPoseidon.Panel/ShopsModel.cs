using System.Globalization;
using tPoseidon.Core.ClientArt;
using tPoseidon.Core.LibConfig;
using tPoseidon.Hosting;
using tPoseidon.Hosting.Shops;

namespace tPoseidon.Panel;

public sealed record ShopMapRow(ShopMap Map, bool Edited, int MissingPoints)
{
    public string Display => Map.Id.ToString(CultureInfo.InvariantCulture) + "  " + Map.Name + (Edited ? "  (edited)" : string.Empty) + (MissingPoints > 0 ? "  (no map point)" : string.Empty);
}

public sealed record SellerRow(SellerView View)
{
    public string Display =>
        (View.Kind == SellerKind.Shop ? "Shop" : "Skill shop") + "  NPC " + View.NpcType.ToString(CultureInfo.InvariantCulture)
        + "  point " + View.PosId.ToString(CultureInfo.InvariantCulture) + "  " + View.ItemTable
        + (View.HasMapPoint ? string.Empty : "  (no map point)") + (View.Added ? "  (new)" : View.Edited ? "  (edited)" : string.Empty);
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
    private ShopsEditor? _editor;
    private ShopArt? _art;
    private bool _loaded;
    private bool _busy;
    private bool _dirty;
    private string _savedJson = string.Empty;
    private string _problem = string.Empty;
    private string _status = "Open this page to load the sellers.";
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
            : $"The libconfig rate is {GoodsRow.Format(_selectedMap.Map.BaseRate)}. A rate of 0 counts as 1, as in the original server. The rate multiplies every price on this map.";

    public void EnsureLoaded()
    {
        if (!_loaded)
        {
            Reload();
        }
    }

    public void Reload()
    {
        ShopsSource source;
        ShopOverrides overrides;
        try
        {
            source = _sourceFactory();
            overrides = ShopOverrides.Load(_overridesPath);
        }
        catch (Exception ex) when (ex is HostingException or IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidDataException)
        {
            _problem = "The shop data could not be read: " + ex.Message;
            _status = "Nothing loaded.";
            _apply.Log("[shops] load failed: " + ex.Message);
            Raise();
            return;
        }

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
        _status = $"{source.Maps.Count} maps with sellers loaded" + (overrides.IsEmpty ? "." : ", with your saved changes.");
        Raise();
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

        if (!TryRate(PriceRateText, "The price rate", out var rate))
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

        AfterEdit($"The price rate of {row.Map.Name} is {GoodsRow.Format(rate)}. Save to apply it.");
    }

    public void ApplySeller()
    {
        if (_editor is null || _selectedSeller is not { } seller)
        {
            return;
        }

        if (!TryRate(SellerPurchaseText, "The purchase rate", out var purchase) || !TryRate(SellerSellingText, "The selling rate", out var selling))
        {
            return;
        }

        if (SellerTable.Trim().Length == 0)
        {
            Fail("Give the seller a goods table.");
            return;
        }

        _editor.SetSeller(seller.View, SellerTable.Trim(), purchase, selling, SellerScript);
        AfterEdit($"Seller NPC {seller.View.NpcType} updated. Save to apply it.");
    }

    public void RemoveSeller()
    {
        if (_editor is null || _selectedSeller is not { } seller)
        {
            return;
        }

        _editor.RemoveSeller(seller.View);
        _selectedSeller = null;
        AfterEdit($"Seller NPC {seller.View.NpcType} removed from {_selectedMap?.Map.Name}. Save to apply it.");
    }

    public void RestoreSeller()
    {
        if (_editor is null || _selectedSeller is not { } seller)
        {
            return;
        }

        _editor.RestoreSeller(seller.View);
        AfterEdit($"Seller NPC {seller.View.NpcType} is back to the libconfig row. Save to apply it.");
    }

    public void AddSeller()
    {
        if (_editor is null || _selectedMap is not { } row)
        {
            return;
        }

        if (!int.TryParse(NewNpcTypeText.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var npcType) || npcType <= 0)
        {
            Fail("Give the new seller an NPC type number.");
            return;
        }

        if (_newPoint is not { } point)
        {
            Fail("Pick a free map point.");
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
        AfterEdit($"New seller NPC {npcType} on point {point} of {row.Map.Name}. Save to apply it.");
    }

    public void ApplyGoodsRows()
    {
        if (_editor is null || _selectedSeller is not { } seller || !CommitGoodsRows(seller))
        {
            return;
        }

        AfterEdit($"Goods of {seller.View.ItemTable} updated. Save to apply them.");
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

        AfterEdit($"{name} moved to place {Math.Clamp(toIndex, 0, Math.Max(0, Goods.Count - 1)) + 1} of {seller.View.ItemTable}. Save to apply it.");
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

        AfterEdit($"{_editor.NameOf(itemId)} and {_editor.NameOf(targetItemId)} swapped places in {seller.View.ItemTable}. Save to apply it.");
    }

    public void ResetGoodsOrder()
    {
        if (_editor is null || _selectedSeller is not { } seller)
        {
            return;
        }

        _editor.ResetGoodsOrder(seller.View.ItemTable);
        AfterEdit($"The goods of {seller.View.ItemTable} are back in the libconfig order. Save to apply it.");
    }

    private bool CommitGoodsRows(SellerRow seller)
    {
        foreach (var row in Goods)
        {
            if (!TryRate(row.PurchaseText, $"The purchase rate of {row.ItemName}", out var purchase) || !TryRate(row.SellingText, $"The selling rate of {row.ItemName}", out var selling))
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
        AfterEdit($"{row.ItemName} removed from {seller.View.ItemTable}. Save to apply it.");
    }

    public void RestoreGoods(GoodsRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (_editor is null || _selectedSeller is not { } seller)
        {
            return;
        }

        _editor.RestoreGoods(seller.View.ItemTable, row.ItemId);
        AfterEdit($"{row.ItemName} is back to the libconfig row. Save to apply it.");
    }

    public void AddSelectedItem()
    {
        if (_editor is null || _selectedSeller is not { } seller || SelectedItem is not { } item)
        {
            return;
        }

        if (Goods.Any(row => row.ItemId == item.Id))
        {
            Fail($"{item.Name} is already sold by {seller.View.ItemTable}.");
            return;
        }

        _editor.SetGoods(seller.View.ItemTable, item.Id, 0f, 0f, false);
        AfterEdit($"{item.Name} added to {seller.View.ItemTable}. It sells at the seller's own rates until you change them. Save to apply it.");
    }

    public void Discard()
    {
        if (_editor is null)
        {
            return;
        }

        _editor.Replace(ShopOverrides.Load(_overridesPath));
        AfterEdit("Your unsaved changes were dropped.");
        _dirty = false;
        Raise();
    }

    public async Task SaveAsync()
    {
        if (_editor is null || _busy)
        {
            return;
        }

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
            _apply.Log("[shops] saved " + _overridesPath);
            if (watch is null)
            {
                _status = "Saved. No game server is running; the changes load at the next start.";
                return;
            }

            var outcome = await watch.WaitAsync(ApplyTimeout).ConfigureAwait(true);
            _status = outcome switch
            {
                { Failed.Count: > 0 } => $"Reload failed on {string.Join(", ", outcome.Failed)}. Check the log; the servers keep their last good shop data.",
                { NotConfirmed.Count: > 0 } => $"Saved, but {string.Join(", ", outcome.NotConfirmed)} did not confirm the reload yet.",
                _ => "Applied on " + string.Join(", ", outcome.Applied) + ". Players see added or removed sellers when they enter the map again; goods and prices apply at the next shop window.",
            };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _status = "The changes could not be saved: " + ex.Message;
            _apply.Log("[shops] save FAILED: " + ex.Message);
            _apply.Warn("Shops not saved", ex.Message);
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

        Fail($"{what} must be a number of 0 or more.");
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
                ? $"{check.FreePoints.Count} free point(s) on {row.Map.Name}. A new seller stands on the chosen point."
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
            MissingPoints.Add($"{map}: {(kind == SellerKind.Shop ? "shop" : "skill shop")} NPC {npcType} point {posId}  (no map point, not placed by the server)");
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

    private void Raise() => Changed?.Invoke();
}
