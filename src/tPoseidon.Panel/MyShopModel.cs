using System.Globalization;
using tPoseidon.Core.Data;
using tPoseidon.Hosting;

namespace tPoseidon.Panel;

public sealed record MyShopRow(ShopGoods Goods, int Tab = 0, int SubTab = 0)
{
    public string Display
    {
        get
        {
            var option = Goods.Options.Count > 0 ? Goods.Options[0] : null;
            var price = option is null ? Loc.T(Str.MyShopModelNoPrice) : Loc.F(Str.MyShopModelCash, option.Price.ToString(CultureInfo.InvariantCulture));
            var period = option is { UseHours: > 0 } ? Loc.F(Str.MyShopModelHours, option.UseHours.ToString(CultureInfo.InvariantCulture)) : Loc.T(Str.MyShopModelPermanent);
            var items = string.Join(", ", Goods.Items.Select(item => Loc.F(Str.MyShopModelX, item.ItemIndex.ToString(CultureInfo.InvariantCulture), item.ItemCount.ToString(CultureInfo.InvariantCulture))));
            return Loc.F(Str.MyShopModelItems, Goods.GoodsCode, Goods.Name, (Goods.Category == 1 ? Loc.T(Str.GmBlocksPageMyCamp) : Loc.T(Str.MyShopModelCharacter)), price, period, items, (Goods.OnSale ? string.Empty : Loc.T(Str.MyShopModelOffSale)));
        }
    }
}

public sealed record MyShopBox(int ItemId, string Name);

public sealed record MyShopSale(int GoodsCode, string GoodsName, string Tab, string Group);

public enum CatalogState
{
    Any,
    OnSale,
    NotOnSale,
}

public sealed record CatalogRow(ClientGoodsEntry Entry, bool OnSale, bool InShop);

public sealed class MyShopModel
{
    public const int ItemSearchLimit = 80;

    private readonly Func<ICashShopStore?> _storeFactory;
    private readonly Func<(string BaseFile, InstallPaths Paths)?> _publishTarget;
    private readonly Action<string> _log;
    private readonly string? _layoutPath;
    private readonly Func<ClientGoodsCategories> _categories;
    private readonly Func<ShopArt?> _art;
    private string _itemQuery = string.Empty;
    private readonly List<int> _order = [];
    private readonly List<int> _natural = [];
    private readonly Dictionary<int, (int Tab, int Sub)> _placed = [];
    private IReadOnlyDictionary<int, (int Category0, int Category1)>? _base;
    private ClientGoodsCategories? _loadedCategories;
    private ICashShopStore? _store;
    private MyShopRow? _selected;
    private List<MyShopRow> _chosen = [];
    private List<ClientGoodsEntry> _stocks = [];
    private bool _layoutDirty;
    private byte _viewGroup;
    private int _viewTab;
    private int _viewSub;
    private IReadOnlyList<ClientGoodsEntry>? _catalog;
    private string _catalogProblem = string.Empty;
    private byte _catalogGroup;
    private int _catalogTab;
    private int _catalogSub;
    private CatalogState _catalogState;
    private string _catalogText = string.Empty;
    private ClientGoodsEntry? _stock;
    private bool _itemCamp;

    public MyShopModel(Func<ICashShopStore?> storeFactory, Func<(string BaseFile, InstallPaths Paths)?> publishTarget, Action<string> log, string? layoutPath = null, Func<ClientGoodsCategories>? categories = null, Func<ShopArt?>? art = null)
    {
        _layoutPath = layoutPath;
        _categories = categories ?? (() => ClientGoodsCategories.Fallback);
        _art = art ?? (() => null);
        _storeFactory = storeFactory ?? throw new ArgumentNullException(nameof(storeFactory));
        _publishTarget = publishTarget ?? throw new ArgumentNullException(nameof(publishTarget));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public event Action? Changed;

    public event Action<int>? OpenBoxRequested;

    public Func<int, string?>? BoxNameOf { get; set; }

    public IReadOnlyList<MyShopBox> SpecialBoxes
    {
        get
        {
            var found = new List<MyShopBox>();
            if (BoxNameOf is null)
            {
                return found;
            }

            foreach (var part in ItemsText.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var cut = part.IndexOf('x', StringComparison.OrdinalIgnoreCase);
                if (cut > 0 && int.TryParse(part[..cut], NumberStyles.Integer, CultureInfo.InvariantCulture, out var id) && found.All(box => box.ItemId != id) && BoxNameOf(id) is { } name)
                {
                    found.Add(new MyShopBox(id, name));
                }
            }

            return found;
        }
    }

    public void OpenBox(int id) => OpenBoxRequested?.Invoke(id);

    public int GoodsVersion { get; private set; }

    public int FormVersion { get; private set; }

    public List<MyShopRow> Goods { get; } = [];

    public int ViewVersion { get; private set; }

    public bool LayoutDirty => _layoutDirty;

    public bool CanArrange => _layoutPath is not null;

    public ClientGoodsCategories Categories => _loadedCategories ??= LoadCategories();

    public byte ViewGroup => _viewGroup;

    public int ViewTab => _viewTab;

    public int ViewSub => _viewSub;

    public IReadOnlyList<MyShopRow> ViewRows => Goods.Where(InView).ToList();

    public GoodsTab? ViewTabInfo => Categories.TabOf(_viewTab);

    public GmArt? IconOf(ShopGoods goods) => _art()?.Goods(goods);

    public bool HasArt => _art() is not null;

    public string Status { get; private set; } = string.Empty;

    public int CatalogVersion { get; private set; }

    public bool CatalogLoaded => _catalog is not null;

    public string CatalogProblem => _catalogProblem;

    public IReadOnlyList<ClientGoodsEntry> Catalog => _catalog ?? [];

    public byte CatalogGroup => _catalogGroup;

    public int CatalogTab => _catalogTab;

    public int CatalogSub => _catalogSub;

    public CatalogState CatalogFilterState => _catalogState;

    public string CatalogText => _catalogText;

    public ClientGoodsEntry? Stock => _stock;

    public bool ItemCamp => _itemCamp;

    public List<ItemPick> ItemResults { get; } = [];

    public int ItemResultsVersion { get; private set; }

    public ItemPick? ItemChosen { get; set; }

    public string ItemCount { get; set; } = "1";

    public bool HasItemCatalog => _art() is not null;

    public GmArt? IconOf(ClientGoodsEntry entry) => _art()?.Goods(entry.Items, entry.Category);

    public ShopGoods? ShopGoodsOf(int goodsCode) => Goods.FirstOrDefault(row => row.Goods.GoodsCode == goodsCode)?.Goods;

    public IReadOnlyList<CatalogRow> CatalogRows
    {
        get
        {
            if (_catalog is null)
            {
                return [];
            }

            var inShop = Goods.ToDictionary(row => row.Goods.GoodsCode, row => row.Goods.OnSale);
            var text = _catalogText.Trim();
            var rows = new List<CatalogRow>();
            foreach (var entry in _catalog)
            {
                if (entry.Category != _catalogGroup
                    || (_catalogTab != 0 && entry.Tab != _catalogTab)
                    || (_catalogSub != 0 && entry.Sub != _catalogSub))
                {
                    continue;
                }

                var present = inShop.TryGetValue(entry.GoodsCode, out var sale);
                if ((_catalogState == CatalogState.OnSale && !(present && sale)) || (_catalogState == CatalogState.NotOnSale && present && sale))
                {
                    continue;
                }

                if (text.Length > 0 && !CatalogMatches(entry, text))
                {
                    continue;
                }

                rows.Add(new CatalogRow(entry, present && sale, present));
            }

            return rows;
        }
    }

    public bool OnSaleChecked { get; set; } = true;

    public MyShopRow? Selected => _selected;

    public IReadOnlyList<MyShopRow> SelectedRows => _chosen;

    public IReadOnlyList<ClientGoodsEntry> StockPicked => _stocks;

    public string CodeText { get; set; } = string.Empty;

    public string NameText { get; set; } = string.Empty;

    public string DescriptionText { get; set; } = string.Empty;

    public string ItemsText { get; set; } = string.Empty;

    public string PriceText { get; set; } = string.Empty;

    public string HoursText { get; set; } = "0";

    public bool CampCategory { get; set; }

    public void Choose(MyShopRow? row) => ChooseRows(row is null ? [] : [row], row);

    public void ChooseRows(IReadOnlyList<MyShopRow> rows, MyShopRow? form)
    {
        ArgumentNullException.ThrowIfNull(rows);
        _chosen = Resolve(rows.Select(row => row.Goods.GoodsCode));
        var last = form is not null && _chosen.Any(row => row.Goods.GoodsCode == form.Goods.GoodsCode) ? form : _chosen.LastOrDefault();
        _selected = last is null ? null : Row(last.Goods.GoodsCode);
        if (_selected is { } chosen)
        {
            var goods = chosen.Goods;
            var option = goods.Options.Count > 0 ? goods.Options[0] : null;
            CodeText = goods.GoodsCode.ToString(CultureInfo.InvariantCulture);
            NameText = goods.Name;
            DescriptionText = goods.Description;
            ItemsText = string.Join(", ", goods.Items.Select(item => $"{item.ItemIndex}x{item.ItemCount}@{item.ItemClass}"));
            PriceText = (option?.Price ?? 0).ToString(CultureInfo.InvariantCulture);
            HoursText = (option?.UseHours ?? 0).ToString(CultureInfo.InvariantCulture);
            CampCategory = goods.Category == 1;
            OnSaleChecked = goods.OnSale;
            FormVersion++;
        }

        Raise();
    }

    private List<MyShopRow> Resolve(IEnumerable<int> codes) =>
        codes.Distinct().Select(Row).OfType<MyShopRow>().ToList();

    public static string StockItemsText(ClientGoodsEntry entry) =>
        string.Join(", ", entry.Items.Select(item => $"{item.ItemIndex.ToString(CultureInfo.InvariantCulture)}x{item.ItemCount.ToString(CultureInfo.InvariantCulture)}@{item.ItemClass.ToString(CultureInfo.InvariantCulture)}"));

    public void LoadCatalog()
    {
        if (_catalog is null)
        {
            ApplyCatalog(ReadCatalog(CatalogFile()));
        }
    }

    public async Task LoadCatalogAsync()
    {
        if (_catalog is not null)
        {
            return;
        }

        var file = CatalogFile();
        var read = await Task.Run(() => ReadCatalog(file)).ConfigureAwait(true);
        if (_catalog is null)
        {
            ApplyCatalog(read);
        }
    }

    private string? CatalogFile() => _publishTarget() is { } target && File.Exists(target.BaseFile) ? target.BaseFile : null;

    private static CatalogRead ReadCatalog(string? file)
    {
        if (file is null)
        {
            return new CatalogRead(null, Loc.T(Str.MyShopModelTheClientsMyShopFileWas), null);
        }

        try
        {
            return new CatalogRead(ClientGoodsCatalog.Entries(File.ReadAllBytes(file)), string.Empty, null);
        }
        catch (Exception ex) when (PackFlow.IsLoadFailure(ex))
        {
            return new CatalogRead(null, Loc.F(Str.MyShopModelTheClientsMyShopFileCould, ex.Message), Loc.F(Str.MyShopModelShopsMyShopBaseFile, ex.Message));
        }
    }

    private void ApplyCatalog(CatalogRead read)
    {
        _catalog = read.Entries;
        _catalogProblem = read.Problem;
        if (read.Log is not null)
        {
            _log(read.Log);
        }

        CatalogVersion++;
        Raise();
    }

    private sealed record CatalogRead(IReadOnlyList<ClientGoodsEntry>? Entries, string Problem, string? Log);

    public void FilterCatalog(byte? group = null, int? tab = null, int? sub = null, CatalogState? state = null, string? text = null)
    {
        if (group is { } chosenGroup && chosenGroup != _catalogGroup)
        {
            _catalogGroup = chosenGroup == ClientGoodsCatalog.CampCategory ? ClientGoodsCatalog.CampCategory : ClientGoodsCatalog.CharacterCategory;
            _catalogTab = 0;
            _catalogSub = 0;
        }

        if (tab is { } chosenTab && chosenTab != _catalogTab)
        {
            _catalogTab = chosenTab;
            _catalogSub = 0;
        }

        if (sub is { } chosenSub)
        {
            _catalogSub = chosenSub;
        }

        if (state is { } chosenState)
        {
            _catalogState = chosenState;
        }

        if (text is not null)
        {
            _catalogText = text;
        }

        CatalogVersion++;
        Raise();
    }

    public void PickStock(ClientGoodsEntry? entry) => PickStocks(entry is null ? [] : [entry], entry);

    public void PickStocks(IReadOnlyList<ClientGoodsEntry> entries, ClientGoodsEntry? form)
    {
        ArgumentNullException.ThrowIfNull(entries);
        _stocks = entries.GroupBy(entry => entry.GoodsCode).Select(group => group.First()).ToList();
        var entry = form is not null && _stocks.Any(candidate => candidate.GoodsCode == form.GoodsCode) ? form : _stocks.LastOrDefault();
        _stock = entry;
        if (entry is null)
        {
            Raise();
            return;
        }

        CodeText = entry.GoodsCode.ToString(CultureInfo.InvariantCulture);
        NameText = entry.Name;
        DescriptionText = entry.Description;
        ItemsText = StockItemsText(entry);
        PriceText = entry.Price.ToString(CultureInfo.InvariantCulture);
        HoursText = entry.Hours.ToString(CultureInfo.InvariantCulture);
        CampCategory = entry.Category == ClientGoodsCatalog.CampCategory;
        OnSaleChecked = true;
        FormVersion++;
        Status = _stocks.Count > 1
            ? Loc.F(Str.MyShopBulkPicked, _stocks.Count)
            : Loc.F(Str.MyShopModelGoodsTakenFromTheClientFile, entry.GoodsCode, entry.Name);
        Raise();
    }

    public void SetStockSale(bool onSale) => SetStockSale(_stocks, onSale);

    public void SetStockSale(IEnumerable<ClientGoodsEntry> entries, bool onSale)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var picked = entries.GroupBy(entry => entry.GoodsCode).Select(group => group.First()).ToList();
        var store = Store();
        if (store is null || picked.Count == 0)
        {
            return;
        }

        if (!ApplyStockSale(store, picked, onSale, out var said, out var changed))
        {
            return;
        }

        if (changed > 0)
        {
            BuildClientFile();
            said = said + " " + Status;
        }

        Status = said;
        Raise();
    }

    public void DropStocks(IEnumerable<int> goodsCodes, int? tab = null, int? sub = null)
    {
        ArgumentNullException.ThrowIfNull(goodsCodes);
        var codes = goodsCodes.Distinct().ToList();
        var entries = Catalog.Where(entry => codes.Contains(entry.GoodsCode)).ToList();
        var store = Store();
        if (store is null || entries.Count == 0)
        {
            return;
        }

        if (!ApplyStockSale(store, entries, true, out var said, out var changed))
        {
            return;
        }

        var placed = string.Empty;
        if (tab is { } targetTab && CanArrange)
        {
            var moved = 0;
            var problems = new List<string>();
            foreach (var entry in entries)
            {
                if (Row(entry.GoodsCode) is null)
                {
                    continue;
                }

                if (Place(entry.GoodsCode, targetTab, sub ?? 0, out var problem))
                {
                    moved++;
                }
                else if (problem is not null)
                {
                    problems.Add(problem);
                }
            }

            if (moved > 0)
            {
                placed = Loc.F(Str.MyShopBulkPlaced, moved, Categories.NameOf(targetTab, sub ?? 0));
                Rearranged(placed);
            }

            if (problems.Count > 0)
            {
                placed = (placed.Length > 0 ? placed + " " : string.Empty) + string.Join(" ", problems.Distinct());
            }
        }

        if (changed > 0 || placed.Length > 0)
        {
            BuildClientFile();
            said = said + " " + (placed.Length > 0 ? placed + " " : string.Empty) + Status;
        }

        Status = said;
        Raise();
    }

    private bool ApplyStockSale(ICashShopStore store, IReadOnlyList<ClientGoodsEntry> picked, bool onSale, out string said, out int changed)
    {
        changed = 0;
        var left = 0;
        var missing = 0;
        var last = picked[0];
        try
        {
            foreach (var entry in picked)
            {
                var existing = store.FindGoods(entry.GoodsCode);
                if (existing is not null)
                {
                    if (existing.OnSale == onSale)
                    {
                        left++;
                        continue;
                    }

                    store.SaveGoods(existing with { OnSale = onSale });
                }
                else if (onSale)
                {
                    ShopGoodsAdmin.Add(store, new ShopGoodsRequest(entry.GoodsCode, entry.Name, StockItemsText(entry), entry.Price, entry.Hours, entry.Category, entry.Description));
                }
                else
                {
                    left++;
                    missing++;
                    continue;
                }

                last = entry;
                changed++;
            }

            Refresh();
        }
        catch (Exception ex) when (ShopsBackend.IsDatabaseFailure(ex))
        {
            Status = Loc.F(Str.MyShopModelTheSaleStateCouldNot, ex.Message);
            _log(Loc.F(Str.MyShopModelShopsMyShopSaleFailed, ex.Message));
            Raise();
            said = Status;
            return false;
        }

        if (changed == 0)
        {
            Status = picked.Count == 1 && missing == 1
                ? Loc.F(Str.MyShopModelGoodsIsNotInTheShop, picked[0].GoodsCode)
                : Loc.T(Str.MyShopBulkNothingToChange);
            said = Status;
            Raise();
            return true;
        }

        said = changed == 1
            ? (onSale ? Loc.F(Str.MyShopModelGoodsPutOnSale, last.GoodsCode) : Loc.F(Str.MyShopModelGoodsTakenOffSale, last.GoodsCode))
            : Loc.F(onSale ? Str.MyShopBulkPutDone : Str.MyShopBulkTakeDone, changed);
        if (left > 0 && picked.Count > 1)
        {
            said += " " + Loc.F(Str.MyShopBulkLeftAlone, left);
        }

        return true;
    }

    public void ShowItemKind(bool camp)
    {
        _itemCamp = camp;
        SearchItems(string.Empty);
    }

    public void SearchItems(string text)
    {
        _itemQuery = text ?? string.Empty;
        ItemResults.Clear();
        ItemChosen = null;
        if (_art() is { } art)
        {
            ItemResults.AddRange(art.FindItems(text ?? string.Empty, _itemCamp, ItemSearchLimit));
        }

        ItemResultsVersion++;
        Raise();
    }

    public void AddChosenItem()
    {
        if (ItemChosen is not { } pick)
        {
            return;
        }

        if (!short.TryParse(ItemCount.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var count) || count < 1)
        {
            Status = Loc.T(Str.MyShopModelTheItemCountMustBe);
            Raise();
            return;
        }

        var entry = string.Create(CultureInfo.InvariantCulture, $"{pick.Id}x{count}@{pick.ItemClass}");
        ItemsText = string.IsNullOrWhiteSpace(ItemsText) ? entry : ItemsText.TrimEnd().TrimEnd(',') + ", " + entry;
        CampCategory = _itemCamp;
        FormVersion++;
        Status = Loc.F(Str.MyShopModelItemAddedToTheForm, pick.Name, pick.Id);
        Raise();
    }

    public void ArtChanged()
    {
        GoodsVersion++;
        CatalogVersion++;
        if (ItemResultsVersion > 0 && _art() is not null)
        {
            SearchItems(_itemQuery);
            return;
        }

        Raise();
    }

    private static bool CatalogMatches(ClientGoodsEntry entry, string text) =>
        entry.Name.Contains(text, StringComparison.OrdinalIgnoreCase)
        || entry.GoodsCode.ToString(CultureInfo.InvariantCulture).StartsWith(text, StringComparison.Ordinal)
        || entry.Items.Any(item => item.ItemIndex.ToString(CultureInfo.InvariantCulture).StartsWith(text, StringComparison.Ordinal));

    public bool GoodsLoaded { get; private set; }

    public bool Reading { get; private set; }

    public string ReadProblem { get; private set; } = string.Empty;

    public void Refresh()
    {
        var store = Store();
        if (store is null)
        {
            return;
        }

        try
        {
            Show(store.ListGoods());
        }
        catch (Exception ex) when (ShopsBackend.IsDatabaseFailure(ex))
        {
            ReadFailed(ex);
        }

        Raise();
    }

    public async Task LoadAsync()
    {
        if (GoodsLoaded)
        {
            return;
        }

        var store = Store();
        if (store is null)
        {
            return;
        }

        Reading = true;
        ReadProblem = string.Empty;
        Raise();
        try
        {
            var stored = await Task.Run(() => store.ListGoods()).ConfigureAwait(true);
            if (!GoodsLoaded)
            {
                Show(stored);
            }
        }
        catch (Exception ex) when (ShopsBackend.IsDatabaseFailure(ex))
        {
            ReadFailed(ex);
        }
        finally
        {
            Reading = false;
        }

        Raise();
    }

    public IReadOnlyList<MyShopSale> SoldBy(int itemId)
    {
        var found = new List<MyShopSale>();
        foreach (var row in Goods)
        {
            if (row.Goods.Items.Any(item => item.ItemIndex == itemId))
            {
                found.Add(new MyShopSale(row.Goods.GoodsCode, row.Goods.Name, Categories.NameOf(row.Tab, row.SubTab), row.Goods.Category == ClientGoodsCatalog.CampCategory ? Loc.T(Str.GmBlocksPageMyCamp) : Loc.T(Str.MyShopModelCharacter)));
            }
        }

        return found;
    }

    public void ChooseGoods(int goodsCode)
    {
        var row = Goods.FirstOrDefault(candidate => candidate.Goods.GoodsCode == goodsCode);
        if (row is null)
        {
            return;
        }

        _viewGroup = row.Goods.Category == ClientGoodsCatalog.CampCategory ? ClientGoodsCatalog.CampCategory : ClientGoodsCatalog.CharacterCategory;
        _viewTab = row.Tab;
        _viewSub = row.SubTab;
        EnsureView();
        ViewVersion++;
        Choose(row);
    }

    private void Show(IReadOnlyList<ShopGoods> stored)
    {
        var keep = _selected?.Goods.GoodsCode;
        var keepChosen = _chosen.Select(row => row.Goods.GoodsCode).ToList();
        var layoutProblem = LoadLayout();
        var listed = Arranged(stored);
        Goods.Clear();
        Goods.AddRange(listed);
        EnsureView();
        GoodsVersion++;
        ViewVersion++;
        _selected = keep is { } code ? Goods.FirstOrDefault(row => row.Goods.GoodsCode == code) : null;
        _chosen = Resolve(keepChosen);
        GoodsLoaded = true;
        Status = (Goods.Count == 0 ? Loc.T(Str.MyShopModelTheMyShopHasNo) : Loc.F(Str.MyShopModelGoodsInTheMyShop, Goods.Count)) + (layoutProblem is null ? string.Empty : " " + layoutProblem);
    }

    private void ReadFailed(Exception ex)
    {
        Status = Loc.F(Str.MyShopModelTheGoodsCouldNotBe, ex.Message);
        ReadProblem = Status;
        _log(Loc.F(Str.MyShopModelShopsMyShopReadFailed, ex.Message));
    }

    public void SaveGoods() => Save();

    private bool Save()
    {
        var store = Store();
        if (store is null)
        {
            return false;
        }

        if (!int.TryParse(CodeText.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var code)
            || !int.TryParse(PriceText.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var price)
            || !int.TryParse(HoursText.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var hours))
        {
            Status = Loc.T(Str.MyShopModelTheGoodsCodeThePrice);
            Raise();
            return false;
        }

        try
        {
            var saved = ShopGoodsAdmin.Add(store, new ShopGoodsRequest(code, NameText, ItemsText, price, hours, CampCategory ? (byte)1 : (byte)0, DescriptionText, OnSaleChecked));
            Refresh();
            Status = saved.OnSale
                ? Loc.F(Str.MyShopModelGoodsSavedBuildTheClient, saved.GoodsCode, saved.Name)
                : Loc.F(Str.MyShopModelGoodsSavedOffSale, saved.GoodsCode, saved.Name);
        }
        catch (Exception ex) when (ShopsBackend.IsDatabaseFailure(ex))
        {
            Status = ex.Message;
            Raise();
            return false;
        }

        Raise();
        return true;
    }

    public void SaveGoodsAndBuild()
    {
        OnSaleChecked = true;
        if (!Save())
        {
            return;
        }

        var said = Loc.F(Str.MyShopModelGoodsPutOnSale, CodeText.Trim());
        BuildClientFile();
        Status = said + " " + Status;
        Raise();
    }

    public void RemoveGoods() => Remove(_chosen.Count > 0 ? _chosen : _selected is { } single ? [single] : []);

    public void Remove(IEnumerable<MyShopRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var picked = rows.GroupBy(row => row.Goods.GoodsCode).Select(group => group.First()).ToList();
        var store = Store();
        if (store is null || picked.Count == 0)
        {
            return;
        }

        var removed = 0;
        try
        {
            foreach (var row in picked)
            {
                if (store.RemoveGoods(row.Goods.GoodsCode))
                {
                    removed++;
                }
            }

            Refresh();
        }
        catch (Exception ex) when (ShopsBackend.IsDatabaseFailure(ex))
        {
            Refresh();
            Status = Loc.F(Str.MyShopModelTheGoodsCouldNotBe2, ex.Message);
            _log(Loc.F(Str.MyShopModelShopsMyShopRemoveFailed, ex.Message));
            Raise();
            return;
        }

        var said = picked.Count == 1
            ? (removed == 1 ? Loc.F(Str.MyShopModelGoodsRemovedGoodsThatWere, picked[0].Goods.GoodsCode) : Loc.F(Str.MyShopModelThereAreNoGoodsWith, picked[0].Goods.GoodsCode))
            : Loc.F(Str.MyShopBulkRemoved, removed);
        if (removed > 0)
        {
            BuildClientFile();
            said = said + " " + Status;
        }

        Status = said;
        Raise();
    }

    public void ToggleSale()
    {
        if (_selected is { } row)
        {
            SetSale(!row.Goods.OnSale);
        }
    }

    public void SetSale(bool onSale) => Sale(_chosen.Count > 0 ? _chosen : _selected is { } single ? [single] : [], onSale);

    public void TakeOffListed(IEnumerable<int> goodsCodes)
    {
        ArgumentNullException.ThrowIfNull(goodsCodes);
        Sale(Resolve(goodsCodes), false);
    }

    public void Sale(IEnumerable<MyShopRow> rows, bool onSale)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var picked = rows.GroupBy(row => row.Goods.GoodsCode).Select(group => group.First()).ToList();
        var store = Store();
        if (store is null || picked.Count == 0)
        {
            return;
        }

        var changed = 0;
        var last = picked[0].Goods;
        try
        {
            foreach (var row in picked)
            {
                if (row.Goods.OnSale == onSale)
                {
                    continue;
                }

                store.SaveGoods(row.Goods with { OnSale = onSale });
                last = row.Goods;
                changed++;
            }

            Refresh();
        }
        catch (Exception ex) when (ShopsBackend.IsDatabaseFailure(ex))
        {
            Refresh();
            Status = Loc.F(Str.MyShopModelTheSaleStateCouldNot, ex.Message);
            _log(Loc.F(Str.MyShopModelShopsMyShopSaleFailed, ex.Message));
            Raise();
            return;
        }

        if (changed == 0)
        {
            Status = Loc.T(Str.MyShopBulkNothingToChange);
            Raise();
            return;
        }

        var said = changed == 1
            ? (onSale ? Loc.F(Str.MyShopModelGoodsPutOnSale, last.GoodsCode) : Loc.F(Str.MyShopModelGoodsTakenOffSale, last.GoodsCode))
            : Loc.F(onSale ? Str.MyShopBulkPutDone : Str.MyShopBulkTakeDone, changed);
        if (picked.Count > changed)
        {
            said += " " + Loc.F(Str.MyShopBulkLeftAlone, picked.Count - changed);
        }

        BuildClientFile();
        Status = said + " " + Status;
        Raise();
    }

    public void BuildClientFile()
    {
        var store = Store();
        if (store is null)
        {
            return;
        }

        if (_layoutDirty && !SaveLayoutFile())
        {
            Raise();
            return;
        }

        if (_publishTarget() is not { } target)
        {
            Status = Loc.T(Str.MyShopModelSetTheClientFolderIn);
            Raise();
            return;
        }

        if (!File.Exists(target.BaseFile))
        {
            Status = Loc.F(Str.MyShopModelTheClientFileWasNot, target.BaseFile);
            Raise();
            return;
        }

        try
        {
            var outcome = ClientGoodsStep.Write(target.Paths, target.BaseFile, store.ListGoods());
            Status = Loc.F(Str.MyShopModelDataLibcmgdsDatIsReady, outcome.OnSale, outcome.Added, outcome.Disabled);
            _log(Loc.F(Str.MyShopModelShopsBuilt, ClientGoodsStep.TargetFile(target.Paths)));
        }
        catch (Exception ex) when (ShopsBackend.IsDatabaseFailure(ex))
        {
            Status = ex.Message;
        }

        Raise();
    }

    public void ShowGroup(byte category)
    {
        _viewGroup = category == ClientGoodsCatalog.CampCategory ? ClientGoodsCatalog.CampCategory : ClientGoodsCatalog.CharacterCategory;
        _viewTab = 0;
        _viewSub = 0;
        EnsureView();
        ViewVersion++;
        Raise();
    }

    public void ShowTab(int tab)
    {
        _viewTab = tab;
        _viewSub = 0;
        EnsureView();
        ViewVersion++;
        Raise();
    }

    public void ShowSubTab(int sub)
    {
        _viewSub = sub;
        ViewVersion++;
        Raise();
    }

    public void DropGoods(int goodsCode, int targetCode, bool swap)
    {
        if (!CanArrange || goodsCode == targetCode || Row(goodsCode) is not { } source || Row(targetCode) is not { } target)
        {
            return;
        }

        var sourceKind = KindOf(source);
        if (swap && sourceKind != KindOf(target))
        {
            Fail(Loc.T(Str.MyShopModelOnlyGoodsOfTheSame));
            return;
        }

        if (!TabFor(sourceKind, target.Tab, target.SubTab))
        {
            Fail(Loc.F(Str.MyShopModelIsAGoodsAndCannot, source.Goods.Name, GroupName(sourceKind), Categories.NameOf(target.Tab, target.SubTab)));
            return;
        }

        var from = _order.IndexOf(goodsCode);
        var to = _order.IndexOf(targetCode);
        if (swap)
        {
            (_order[from], _order[to]) = (_order[to], _order[from]);
            _placed[goodsCode] = (target.Tab, target.SubTab);
            _placed[targetCode] = (source.Tab, source.SubTab);
        }
        else
        {
            _order.RemoveAt(from);
            _order.Insert(to, goodsCode);
            _placed[goodsCode] = (target.Tab, target.SubTab);
        }

        Rearranged(swap
            ? Loc.F(Str.MyShopModelAndSwappedPlacesSaveThe, source.Goods.Name, target.Goods.Name)
            : Loc.F(Str.MyShopModelMovedToSaveTheLayout, source.Goods.Name, Categories.NameOf(target.Tab, target.SubTab)));
    }

    public void DropOnSubTab(int goodsCode, int tab, int sub)
    {
        if (!CanArrange || Row(goodsCode) is not { } source)
        {
            return;
        }

        if (!Place(goodsCode, tab, sub, out var problem))
        {
            Fail(problem!);
            return;
        }

        Rearranged(Loc.F(Str.MyShopModelMovedToSaveTheLayout, source.Goods.Name, Categories.NameOf(tab, sub)));
    }

    private bool Place(int goodsCode, int tab, int sub, out string? problem)
    {
        problem = null;
        if (Row(goodsCode) is not { } source)
        {
            return false;
        }

        var kind = KindOf(source);
        if (!TabFor(kind, tab, sub))
        {
            problem = Loc.F(Str.MyShopModelIsAGoodsAndCannot, source.Goods.Name, GroupName(kind), Categories.NameOf(tab, sub));
            return false;
        }

        _order.Remove(goodsCode);
        var last = _order.FindLastIndex(code => Row(code) is { } row && (_placed.TryGetValue(code, out var at) ? at : (row.Tab, row.SubTab)) == (tab, sub));
        _order.Insert(last < 0 ? _order.Count : last + 1, goodsCode);
        _placed[goodsCode] = (tab, sub);
        return true;
    }

    public void ResetLayout()
    {
        _order.Clear();
        _placed.Clear();
        _order.AddRange(_natural);
        Rearranged(Loc.T(Str.MyShopModelTheGoodsAreBackIn));
    }

    public void SaveLayout()
    {
        SaveLayoutFile();
        Raise();
    }

    private bool SaveLayoutFile()
    {
        if (_layoutPath is null)
        {
            Status = Loc.T(Str.MyShopModelTheLayoutCanOnlyBe);
            return false;
        }

        var layout = new MyShopLayout { Wearers = KeptWearers(_layoutPath) };
        if (!_order.SequenceEqual(_natural) || _placed.Count > 0)
        {
            foreach (var code in _order)
            {
                var placement = new MyShopPlacement { GoodsCode = code };
                if (_placed.TryGetValue(code, out var tab))
                {
                    placement.Category0 = tab.Tab;
                    placement.Category1 = tab.Sub;
                }

                layout.Goods.Add(placement);
            }
        }

        try
        {
            layout.Save(_layoutPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Status = Loc.F(Str.MyShopModelTheLayoutCouldNotBe, ex.Message);
            _log(Loc.F(Str.MyShopModelShopsMyShopLayoutSave, ex.Message));
            return false;
        }

        _layoutDirty = false;
        Status = layout.Goods.Count == 0
            ? Loc.T(Str.MyShopModelTheGoodsAreInThe)
            : Loc.F(Str.MyShopModelLayoutOfGoodsSavedBuild, layout.Goods.Count);
        _log(Loc.F(Str.MyShopModelShopsSaved, _layoutPath));
        return true;
    }

    private static Dictionary<int, ShopWearer> KeptWearers(string path)
    {
        try
        {
            return MyShopLayout.Load(path).Wearers;
        }
        catch (HostingException)
        {
            return [];
        }
    }

    private string? LoadLayout()
    {
        if (_layoutPath is null || _layoutDirty)
        {
            return null;
        }

        MyShopLayout layout;
        string? problem = null;
        try
        {
            layout = MyShopLayout.Load(_layoutPath);
        }
        catch (HostingException ex)
        {
            problem = ex.Message;
            _log(Loc.F(Str.MyShopModelShopsMyShopLayoutRead, ex.Message));
            layout = new MyShopLayout();
        }

        _order.Clear();
        _placed.Clear();
        foreach (var entry in layout.Goods)
        {
            _order.Add(entry.GoodsCode);
            if (entry.Category0 is { } tab && entry.Category1 is { } sub)
            {
                _placed[entry.GoodsCode] = (tab, sub);
            }
        }

        return problem;
    }

    private List<MyShopRow> Arranged(IReadOnlyList<ShopGoods> stored)
    {
        var byCode = stored.GroupBy(goods => goods.GoodsCode).ToDictionary(group => group.Key, group => group.First());
        _natural.Clear();
        _natural.AddRange(stored.Select(goods => goods.GoodsCode).Distinct());
        var ordered = new List<int>();
        foreach (var code in _order.Concat(_natural))
        {
            if (byCode.ContainsKey(code) && !ordered.Contains(code))
            {
                ordered.Add(code);
            }
        }

        _order.Clear();
        _order.AddRange(ordered);
        foreach (var code in _placed.Keys.Where(code => !byCode.ContainsKey(code)).ToList())
        {
            _placed.Remove(code);
        }

        return ordered.Select(code => RowOf(byCode[code])).ToList();
    }

    private MyShopRow RowOf(ShopGoods goods)
    {
        var (tab, sub) = PlacementOf(goods);
        return new MyShopRow(goods, tab, sub);
    }

    private (int Tab, int Sub) PlacementOf(ShopGoods goods)
    {
        if (_placed.TryGetValue(goods.GoodsCode, out var placed))
        {
            return placed;
        }

        var kind = goods.Category == ClientGoodsCatalog.CampCategory ? ClientGoodsCatalog.CampCategory : ClientGoodsCatalog.CharacterCategory;
        if (BasePlacements().TryGetValue(goods.GoodsCode, out var own) && MyShopLayout.TabFits(kind, own.Category0, own.Category1))
        {
            return (own.Category0, own.Category1);
        }

        return kind == ClientGoodsCatalog.CampCategory
            ? (ClientGoodsCatalog.CampCategory0, ClientGoodsCatalog.CampCategory1)
            : (ClientGoodsCatalog.CharacterCategory0, ClientGoodsCatalog.CharacterCategory1);
    }

    private IReadOnlyDictionary<int, (int Category0, int Category1)> BasePlacements()
    {
        if (_base is not null)
        {
            return _base;
        }

        var found = new Dictionary<int, (int, int)>();
        if (_publishTarget() is { } target && File.Exists(target.BaseFile))
        {
            try
            {
                foreach (var (code, tab) in ClientGoodsCatalog.Placements(File.ReadAllBytes(target.BaseFile)))
                {
                    found[code] = tab;
                }
            }
            catch (Exception ex) when (PackFlow.IsLoadFailure(ex))
            {
                _log(Loc.F(Str.MyShopModelShopsMyShopBaseFile, ex.Message));
            }
        }

        _base = found;
        return found;
    }

    private ClientGoodsCategories LoadCategories()
    {
        try
        {
            return _categories();
        }
        catch (HostingException ex)
        {
            Status = ex.Message;
            _log(Loc.F(Str.MyShopModelShopsMyShopCategoriesUnreadable, ex.Message));
            return ClientGoodsCategories.Fallback;
        }
    }

    private void Rearranged(string message)
    {
        var rows = _order.Select(code => Goods.First(row => row.Goods.GoodsCode == code)).Select(row => RowOf(row.Goods)).ToList();
        var keep = _selected?.Goods.GoodsCode;
        var keepChosen = _chosen.Select(row => row.Goods.GoodsCode).ToList();
        Goods.Clear();
        Goods.AddRange(rows);
        _selected = keep is { } code ? Goods.FirstOrDefault(row => row.Goods.GoodsCode == code) : null;
        _chosen = Resolve(keepChosen);
        _layoutDirty = true;
        Status = message;
        GoodsVersion++;
        ViewVersion++;
        Raise();
    }

    private void EnsureView()
    {
        var tabs = Categories.Group(_viewGroup).Tabs;
        if (_viewTab == 0 || tabs.All(tab => tab.Code != _viewTab))
        {
            _viewTab = tabs.Count > 0 ? tabs[0].Code : 0;
            _viewSub = 0;
        }
        else if (_viewSub != 0 && Categories.TabOf(_viewTab)?.SubTabs.All(sub => sub.Code != _viewSub) != false)
        {
            _viewSub = 0;
        }
    }

    private bool InView(MyShopRow row) =>
        KindOf(row) == _viewGroup && (_viewTab == 0 || row.Tab == _viewTab) && (_viewSub == 0 || row.SubTab == _viewSub);

    private MyShopRow? Row(int code) => Goods.FirstOrDefault(row => row.Goods.GoodsCode == code);

    private static byte KindOf(MyShopRow row) => row.Goods.Category == ClientGoodsCatalog.CampCategory ? ClientGoodsCatalog.CampCategory : ClientGoodsCatalog.CharacterCategory;

    private static bool TabFor(byte kind, int tab, int sub) => MyShopLayout.TabFits(kind, tab, sub);

    private static string GroupName(byte kind) => kind == ClientGoodsCatalog.CampCategory ? Loc.T(Str.GmBlocksPageMyCamp) : Loc.T(Str.MyShopModelCharacter);

    private void Fail(string message)
    {
        Status = message;
        Raise();
    }

    private ICashShopStore? Store()
    {
        if (_store is not null)
        {
            return _store;
        }

        try
        {
            _store = _storeFactory();
        }
        catch (Exception ex) when (ShopsBackend.IsDatabaseFailure(ex))
        {
            Status = Loc.F(Str.MyShopModelTheMyShopNeedsThe, ex.Message);
            Raise();
            return null;
        }

        if (_store is null)
        {
            Status = Loc.T(Str.MyShopModelTheDatabaseIsNotSet);
            Raise();
        }

        return _store;
    }

    private void Raise() => Changed?.Invoke();
}
