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
            var price = option is null ? "no price" : option.Price.ToString(CultureInfo.InvariantCulture) + " cash";
            var period = option is { UseHours: > 0 } ? option.UseHours.ToString(CultureInfo.InvariantCulture) + " hours" : "permanent";
            var items = string.Join(", ", Goods.Items.Select(item => item.ItemIndex.ToString(CultureInfo.InvariantCulture) + "x" + item.ItemCount.ToString(CultureInfo.InvariantCulture)));
            return $"{Goods.GoodsCode}  {Goods.Name}  [{(Goods.Category == 1 ? "My Camp" : "character")}]  {price}, {period}  items: {items}{(Goods.OnSale ? string.Empty : "  (off sale)")}";
        }
    }
}

public sealed class MyShopModel
{
    private readonly Func<ICashShopStore?> _storeFactory;
    private readonly Func<(string BaseFile, InstallPaths Paths)?> _publishTarget;
    private readonly Action<string> _log;
    private readonly string? _layoutPath;
    private readonly Func<ClientGoodsCategories> _categories;
    private readonly Func<ShopArt?> _art;
    private readonly List<int> _order = [];
    private readonly List<int> _natural = [];
    private readonly Dictionary<int, (int Tab, int Sub)> _placed = [];
    private IReadOnlyDictionary<int, (int Category0, int Category1)>? _base;
    private ClientGoodsCategories? _loadedCategories;
    private ICashShopStore? _store;
    private MyShopRow? _selected;
    private bool _layoutDirty;
    private byte _viewGroup;
    private int _viewTab;
    private int _viewSub;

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

    public MyShopRow? Selected => _selected;

    public string CodeText { get; set; } = string.Empty;

    public string NameText { get; set; } = string.Empty;

    public string DescriptionText { get; set; } = string.Empty;

    public string ItemsText { get; set; } = string.Empty;

    public string PriceText { get; set; } = string.Empty;

    public string HoursText { get; set; } = "0";

    public bool CampCategory { get; set; }

    public void Choose(MyShopRow? row)
    {
        _selected = row is null ? null : Goods.FirstOrDefault(candidate => candidate.Goods.GoodsCode == row.Goods.GoodsCode);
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
            FormVersion++;
        }

        Raise();
    }

    public void Refresh()
    {
        var store = Store();
        if (store is null)
        {
            return;
        }

        try
        {
            var keep = _selected?.Goods.GoodsCode;
            var stored = store.ListGoods();
            var layoutProblem = LoadLayout();
            var listed = Arranged(stored);
            Goods.Clear();
            Goods.AddRange(listed);
            EnsureView();
            GoodsVersion++;
            ViewVersion++;
            _selected = keep is { } code ? Goods.FirstOrDefault(row => row.Goods.GoodsCode == code) : null;
            Status = (Goods.Count == 0 ? "The My Shop has no goods yet. Fill in the form and press Save goods." : $"{Goods.Count} goods in the My Shop.") + (layoutProblem is null ? string.Empty : " " + layoutProblem);
        }
        catch (Exception ex) when (ShopsBackend.IsDatabaseFailure(ex))
        {
            Status = "The goods could not be read from the database: " + ex.Message;
            _log("[shops] my shop read failed: " + ex.Message);
        }

        Raise();
    }

    public void SaveGoods()
    {
        var store = Store();
        if (store is null)
        {
            return;
        }

        if (!int.TryParse(CodeText.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var code)
            || !int.TryParse(PriceText.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var price)
            || !int.TryParse(HoursText.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var hours))
        {
            Status = "The goods code, the price and the hours must be whole numbers.";
            Raise();
            return;
        }

        try
        {
            var saved = ShopGoodsAdmin.Add(store, new ShopGoodsRequest(code, NameText, ItemsText, price, hours, CampCategory ? (byte)1 : (byte)0, DescriptionText));
            Refresh();
            Status = $"Goods {saved.GoodsCode} ({saved.Name}) saved. Build the client file so players see it.";
        }
        catch (Exception ex) when (ShopsBackend.IsDatabaseFailure(ex))
        {
            Status = ex.Message;
        }

        Raise();
    }

    public void RemoveGoods()
    {
        var store = Store();
        if (store is null || _selected is not { } row)
        {
            return;
        }

        try
        {
            var removed = store.RemoveGoods(row.Goods.GoodsCode);
            Refresh();
            Status = removed
                ? $"Goods {row.Goods.GoodsCode} removed (goods that were already sold are only taken off sale)."
                : $"There are no goods with code {row.Goods.GoodsCode}.";
        }
        catch (Exception ex) when (ShopsBackend.IsDatabaseFailure(ex))
        {
            Status = "The goods could not be removed: " + ex.Message;
            _log("[shops] my shop remove failed: " + ex.Message);
        }

        Raise();
    }

    public void ToggleSale()
    {
        var store = Store();
        if (store is null || _selected is not { } row)
        {
            return;
        }

        var goods = row.Goods;
        try
        {
            store.SaveGoods(goods with { OnSale = !goods.OnSale });
            Refresh();
            Status = goods.OnSale ? $"Goods {goods.GoodsCode} taken off sale." : $"Goods {goods.GoodsCode} put on sale.";
        }
        catch (Exception ex) when (ShopsBackend.IsDatabaseFailure(ex))
        {
            Status = "The sale state could not be changed: " + ex.Message;
            _log("[shops] my shop sale failed: " + ex.Message);
        }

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
            Status = "Set the client folder in the setup first; the file is built from the data\\libcmgds.dat of that client.";
            Raise();
            return;
        }

        if (!File.Exists(target.BaseFile))
        {
            Status = $"The client file {target.BaseFile} was not found. Set the client folder in the setup.";
            Raise();
            return;
        }

        try
        {
            var outcome = ClientGoodsStep.Write(target.Paths, target.BaseFile, store.ListGoods());
            Status = $"data\\libcmgds.dat is ready in the updates folder: {outcome.Enabled} goods on sale, {outcome.Added} new, {outcome.Disabled} off sale. Publish the launcher update to deliver it.";
            _log("[shops] built " + ClientGoodsStep.TargetFile(target.Paths));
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
            Fail("Only goods of the same group (character or My Camp) can swap places.");
            return;
        }

        if (!TabFor(sourceKind, target.Tab, target.SubTab))
        {
            Fail($"{source.Goods.Name} is a {GroupName(sourceKind)} goods and cannot go to the tab {Categories.NameOf(target.Tab, target.SubTab)}.");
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
            ? $"{source.Goods.Name} and {target.Goods.Name} swapped places. Save the layout to keep it."
            : $"{source.Goods.Name} moved to {Categories.NameOf(target.Tab, target.SubTab)}. Save the layout to keep it.");
    }

    public void DropOnSubTab(int goodsCode, int tab, int sub)
    {
        if (!CanArrange || Row(goodsCode) is not { } source)
        {
            return;
        }

        var kind = KindOf(source);
        if (!TabFor(kind, tab, sub))
        {
            Fail($"{source.Goods.Name} is a {GroupName(kind)} goods and cannot go to the tab {Categories.NameOf(tab, sub)}.");
            return;
        }

        _order.Remove(goodsCode);
        var last = _order.FindLastIndex(code => Row(code) is { } row && row.Tab == tab && row.SubTab == sub);
        _order.Insert(last < 0 ? _order.Count : last + 1, goodsCode);
        _placed[goodsCode] = (tab, sub);
        Rearranged($"{source.Goods.Name} moved to {Categories.NameOf(tab, sub)}. Save the layout to keep it.");
    }

    public void ResetLayout()
    {
        _order.Clear();
        _placed.Clear();
        _order.AddRange(_natural);
        Rearranged("The goods are back in the database order and in their own tabs. Save the layout to keep it.");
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
            Status = "The layout can only be saved for an install with a server data folder.";
            return false;
        }

        var layout = new MyShopLayout();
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
            Status = "The layout could not be saved: " + ex.Message;
            _log("[shops] my shop layout save failed: " + ex.Message);
            return false;
        }

        _layoutDirty = false;
        Status = layout.IsEmpty
            ? "The goods are in the database order; no layout file is kept. Build the client file to apply it."
            : $"Layout of {layout.Goods.Count} goods saved. Build the client file so players see it.";
        _log("[shops] saved " + _layoutPath);
        return true;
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
            _log("[shops] my shop layout read failed: " + ex.Message);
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
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Xml.XmlException or HostingException)
            {
                _log("[shops] my shop base file unreadable: " + ex.Message);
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
            _log("[shops] my shop categories unreadable: " + ex.Message);
            return ClientGoodsCategories.Fallback;
        }
    }

    private void Rearranged(string message)
    {
        var rows = _order.Select(code => Goods.First(row => row.Goods.GoodsCode == code)).Select(row => RowOf(row.Goods)).ToList();
        var keep = _selected?.Goods.GoodsCode;
        Goods.Clear();
        Goods.AddRange(rows);
        _selected = keep is { } code ? Goods.FirstOrDefault(row => row.Goods.GoodsCode == code) : null;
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

    private static string GroupName(byte kind) => kind == ClientGoodsCatalog.CampCategory ? "My Camp" : "character";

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
            Status = "The My Shop needs the database: " + ex.Message;
            Raise();
            return null;
        }

        if (_store is null)
        {
            Status = "The database is not set up for this install, so the My Shop goods cannot be edited here.";
            Raise();
        }

        return _store;
    }

    private void Raise() => Changed?.Invoke();
}
