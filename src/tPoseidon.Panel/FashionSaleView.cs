using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using tPoseidon.Core.Content;

namespace tPoseidon.Panel;

public sealed class FashionSaleView : StackPanel
{
    public const int MachineOffset = 60;
    private const int DefaultMachine = 1429;

    private readonly FashionModel _model;
    private readonly ComboBox _what = GmKit.Choice([Loc.T(Str.FashionThisPiece), Loc.T(Str.FashionWholeOutfit)], 200);
    private readonly TextBox _shopName = GmKit.Box(string.Empty, 200);
    private readonly TextBox _cash = GmKit.Box(string.Empty, 90, "1000");
    private readonly TextBox _hours = GmKit.Box(string.Empty, 90, "0");
    private readonly Button _shop = GmKit.Plain(Loc.T(Str.FashionPutInMyShop), primary: true);
    private readonly ComboBox _seller = new() { Height = 22, MinHeight = 0, Width = 420, FontSize = Tokens.FontSizeBody, VerticalContentAlignment = VerticalAlignment.Center };
    private readonly Button _npc = GmKit.Plain(Loc.T(Str.FashionPutAtNpc), primary: true);
    private readonly TextBox _machineName = GmKit.Box(string.Empty, 180, "Fashion Machine");
    private readonly ComboBox _looks = new() { Height = 22, MinHeight = 0, Width = 240, FontSize = Tokens.FontSizeBody, VerticalContentAlignment = VerticalAlignment.Center };
    private readonly TextBox _machinePrice = GmKit.Box(string.Empty, 90, "5000");
    private readonly TextBox _map = GmKit.Box(string.Empty, 60);
    private readonly TextBox _x = GmKit.Box(string.Empty, 60);
    private readonly TextBox _y = GmKit.Box(string.Empty, 60);
    private readonly ComboBox _near = new() { Height = 22, MinHeight = 0, Width = 420, FontSize = Tokens.FontSizeBody, VerticalContentAlignment = VerticalAlignment.Center };
    private readonly Button _machine = GmKit.Plain(Loc.T(Str.FashionPutInMachine), primary: true);
    private readonly WrapPanel _prizes = new() { Orientation = Orientation.Horizontal };
    private readonly Button _gift = GmKit.Plain(Loc.T(Str.FashionMakeAGift), primary: true);
    private readonly WrapPanel _gifts = new() { Orientation = Orientation.Horizontal };
    private int _look = DefaultMachine;
    private FashionSales? _seen;
    private IReadOnlyList<FashionSeller>? _sellers;

    public FashionSaleView(FashionModel model)
    {
        _model = model ?? throw new ArgumentNullException(nameof(model));
        Spacing = 6;
        Children.Add(GmKit.Line(GmKit.Field(Loc.T(Str.FashionWhat), _what)));
        Tabs = new GmTabs(
            null,
            new GmTab(Loc.T(Str.FashionTabMyShop), GmKit.Hint(Loc.T(Str.FashionMyShopNote)), GmKit.Line(GmKit.Field(Loc.T(Str.FashionShopName), _shopName), GmKit.Field(Loc.T(Str.FashionCash), _cash), GmKit.Field(Loc.T(Str.FashionHours), _hours), _shop)),
            new GmTab(Loc.T(Str.FashionTabNpc), GmKit.Hint(Loc.T(Str.FashionNpcNote)), GmKit.Line(GmKit.Field(Loc.T(Str.FashionSeller), _seller), _npc)),
            new GmTab(Loc.T(Str.FashionTabMachine), GmKit.Hint(Loc.T(Str.FashionMachineNote)), GmKit.Line(GmKit.Field(Loc.T(Str.FashionMachineName), _machineName), GmKit.Field(Loc.T(Str.FashionMachinePrice), _machinePrice), GmKit.Field(Loc.T(Str.FashionMachineLook), _looks)), GmKit.Line(GmKit.Field(Loc.T(Str.FashionNextTo), _near), GmKit.Field(Loc.T(Str.FashionMap), _map), GmKit.Field("X", _x), GmKit.Field("Y", _y), _machine), _prizes),
            new GmTab(Loc.T(Str.FashionTabGift), GmKit.Hint(Loc.T(Str.FashionGiftNote)), GmKit.Line(_gift), _gifts));
        Children.Add(Tabs);
        _near.SelectionChanged += (_, _) =>
        {
            if (_near.SelectedItem is not SellerChoice { Seller: { } seller }) return;
            _map.Text = Text(seller.MapId);
            _x.Text = seller.X is { } x ? Text(x + MachineOffset) : string.Empty;
            _y.Text = seller.Y is { } y ? Text(y) : string.Empty;
        };
        _looks.SelectionChanged += (_, _) =>
        {
            if (_looks.SelectedItem is LookChoice { Look: { } look }) _look = look.NpcType;
        };
        _shop.Click += async (_, _) =>
        {
            var checks = new GmChecks();
            var cash = checks.Number(_cash, Loc.T(Str.FashionCash), 0, FashionStore.MaxPrice);
            var hours = checks.Number(_hours, Loc.T(Str.FashionHours), 0, short.MaxValue);
            if (Passed(checks)) await _model.SellInMyShopAsync(Whole, _shopName.Text ?? string.Empty, int.Parse(cash, CultureInfo.InvariantCulture), int.Parse(hours, CultureInfo.InvariantCulture)).ConfigureAwait(true);
        };
        _npc.Click += async (_, _) => await _model.SellAtNpcAsync(Whole, (_seller.SelectedItem as SellerChoice)?.Seller).ConfigureAwait(true);
        _machine.Click += async (_, _) =>
        {
            var checks = new GmChecks();
            var name = checks.Text(_machineName, Loc.T(Str.FashionMachineName), 31);
            var price = checks.Number(_machinePrice, Loc.T(Str.FashionMachinePrice), 0, FashionStore.MaxPrice);
            var map = checks.Number(_map, Loc.T(Str.FashionMap), 1, ushort.MaxValue);
            var x = checks.Number(_x, "X", 1, ushort.MaxValue);
            var y = checks.Number(_y, "Y", 1, ushort.MaxValue);
            if (Passed(checks)) await _model.AddToMachineAsync(Whole, new FashionMachine(name, _look, Whole32(map), Whole32(x), Whole32(y), long.Parse(price, CultureInfo.InvariantCulture))).ConfigureAwait(true);
        };
        _gift.Click += async (_, _) => await _model.AddToGiftAsync(Whole).ConfigureAwait(true);
    }

    public GmTabs Tabs { get; }

    public ComboBox What => _what;

    public Button ShopButton => _shop;

    public Button NpcButton => _npc;

    public ComboBox SellerBox => _seller;

    public ComboBox NearBox => _near;

    public ComboBox LooksBox => _looks;

    public Button MachineButton => _machine;

    public Button GiftButton => _gift;

    public IReadOnlyList<Button> PrizeChips => _prizes.Children.OfType<Button>().ToList();

    private bool Whole => _what.SelectedIndex == 1;

    public void Refresh()
    {
        foreach (var button in new[] { _shop, _npc, _machine, _gift }) button.IsEnabled = !_model.Busy && _model.Worn.Count > 0;
        if (!ReferenceEquals(_sellers, _model.Sellers))
        {
            _sellers = _model.Sellers;
            _seller.ItemsSource = _sellers.Select(seller => new SellerChoice(seller)).ToList();
            _looks.ItemsSource = _model.Looks.Select(look => new LookChoice(look)).ToList();
            ShowLook();
            _near.ItemsSource = _sellers.Where(seller => seller.X is not null).Select(seller => new SellerChoice(seller)).ToList();
        }

        if (ReferenceEquals(_seen, _model.Sales)) return;
        _seen = _model.Sales;
        if (_seen.Machine is { } machine)
        {
            _machineName.Text = machine.Name;
            _look = machine.NpcType;
            ShowLook();
            _machinePrice.Text = machine.Price.ToString(CultureInfo.InvariantCulture);
            _map.Text = Text(machine.MapId);
            _x.Text = Text(machine.X);
            _y.Text = Text(machine.Y);
        }

        Chips(_prizes, _seen.Prizes.Select(prize => prize.ItemId), gift: false);
        Chips(_gifts, _seen.Gifts.Select(gift => gift.ItemId), gift: true);
    }

    private void ShowLook() => _looks.SelectedItem = (_looks.ItemsSource as List<LookChoice>)?.Find(choice => choice.Look.NpcType == _look);

    private void Chips(WrapPanel panel, IEnumerable<long> items, bool gift)
    {
        panel.Children.Clear();
        foreach (var id in items)
        {
            var chip = GmKit.Plain(Loc.F(Str.FashionTakeOutLine, _model.NameOf(id)));
            chip.Margin = new Thickness(0, 0, 6, 6);
            ToolTip.SetTip(chip, Loc.T(Str.FashionTakeOutTip));
            chip.Click += (_, _) => _model.TakeOut(id, gift);
            panel.Children.Add(chip);
        }
    }

    private bool Passed(GmChecks checks)
    {
        if (checks.Ok) return true;
        _model.Say(Loc.F(Str.GmKitCheckTheMarkedFields, string.Join(" ", checks.Problems)), problem: true);
        return false;
    }

    private static int Whole32(string text) => int.Parse(text, CultureInfo.InvariantCulture);

    private static string Text(int value) => value.ToString(CultureInfo.InvariantCulture);

    private sealed record LookChoice(FashionLook Look)
    {
        public override string ToString() => Look.Name;
    }

    private sealed record SellerChoice(FashionSeller Seller)
    {
        public override string ToString() => Seller.Display;
    }
}
