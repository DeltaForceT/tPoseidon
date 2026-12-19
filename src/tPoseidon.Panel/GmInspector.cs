using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using tPoseidon.Core.Data;
using tPoseidon.Hosting.GameMaster;

namespace tPoseidon.Panel;

public sealed record GmInspectorSection(string Key, string Title, Func<GmKit, Control[]> Build);

public enum GmItemOrder
{
    ById,
    ByName,
    ByCount,
}

public sealed class GmItemShelf : Border
{
    public const string TakeCommand = "inspect-take-item";
    public const string SortCommand = "inspect-sort";

    private readonly GmKit _kit;
    private readonly ListBox _list = new() { Background = Tokens.Surface0, BorderBrush = Tokens.BorderSubtle, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), FontSize = Tokens.FontSizeBody };
    private readonly ComboBox _order;
    private readonly TextBox _count = GmKit.Box(Loc.T(Str.InspRemoveCount), 90, "1");
    private readonly TextBlock _note = GmKit.Hint(string.Empty);
    private GameCatalog? _catalog;
    private IReadOnlyList<Item> _items = [];

    public GmItemShelf(GmKit kit, InspectPlace place)
    {
        ArgumentNullException.ThrowIfNull(kit);
        _kit = kit;
        Place = place;
        _list.Height = place == InspectPlace.Bag ? 240 : 90;
        _order = GmKit.Choice([Loc.T(Str.InspSortById), Loc.T(Str.InspSortByName), Loc.T(Str.InspSortByCount)], 150);
        _order.SelectionChanged += (_, _) => Show();
        _list.SelectionChanged += (_, _) =>
        {
            if (Selected is { } held)
            {
                _count.Text = held.Stack.ToString(CultureInfo.InvariantCulture);
            }
        };
        Remove = kit.Tool(Loc.T(Str.InspRemove), TakeCommand, PrepareRemove, ConfirmRemove, Done);
        var line = new List<Control> { GmKit.Field(Loc.T(Str.InspSort), _order), GmKit.Field(Loc.T(Str.InspRemoveCount), _count), Remove };
        if (place != InspectPlace.Bag)
        {
            Tidy = kit.Tool(Loc.T(Str.InspTidy), SortCommand, TidyArguments, arguments => new GmConfirm(Loc.F(Str.InspTidyConfirm, Words.Of(place), arguments[0]), Loc.T(Str.InspTidyDetail), Loc.T(Str.InspTidy)), Done);
            line.Add(Tidy);
        }

        var stack = new StackPanel { Spacing = 4 };
        stack.Children.Add(new TextBlock { Text = Words.Title(place), FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 0, 0, 2) });
        stack.Children.Add(GmKit.Hint(Words.Hint(place)));
        stack.Children.Add(_note);
        stack.Children.Add(_list);
        stack.Children.Add(GmKit.Line([.. line]));
        Background = Tokens.Surface1;
        BorderBrush = Tokens.BorderSubtle;
        BorderThickness = new Thickness(1);
        CornerRadius = new CornerRadius(8);
        Padding = new Thickness(14, 10, 14, 6);
        Child = stack;
        _kit.Model.InspectedChanged += () => _ = LoadAsync();
        Show();
    }

    public InspectPlace Place { get; }

    public Button Remove { get; }

    public Button? Tidy { get; }

    public ListBox List => _list;

    public ComboBox Order => _order;

    public TextBox Count => _count;

    public IReadOnlyList<Item> Items => _items;

    public Item? Selected => (_list.SelectedItem as ListBoxItem)?.Tag as Item;

    public static IReadOnlyList<Item> Sorted(IReadOnlyList<Item> items, GmItemOrder order, Func<int, string> name)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(name);
        return order switch
        {
            GmItemOrder.ByName => items.OrderBy(item => name(item.ItemIndex), StringComparer.CurrentCultureIgnoreCase).ThenBy(item => item.ItemIndex).ThenBy(item => item.ItemUid).ToList(),
            GmItemOrder.ByCount => items.OrderByDescending(item => item.Stack).ThenBy(item => item.ItemIndex).ThenBy(item => item.ItemUid).ToList(),
            _ => items.OrderBy(item => item.ItemIndex).ThenBy(item => item.ItemUid).ToList(),
        };
    }

    public async Task LoadAsync()
    {
        var player = _kit.Model.Inspected;
        if (player is null)
        {
            _items = [];
            Show();
            return;
        }

        _catalog = await _kit.Model.CatalogAsync().ConfigureAwait(true);
        _items = await _kit.Model.ItemsAsync(player, Place).ConfigureAwait(true);
        Show();
    }

    public string NameOf(int itemIndex) => _catalog?.Items.Find(itemIndex)?.Name ?? Loc.F(Str.InspUnknownItem, itemIndex);

    private void Show()
    {
        var kept = Selected?.ItemUid;
        var rows = Sorted(_items, (GmItemOrder)Math.Max(0, _order.SelectedIndex), NameOf);
        _list.ItemsSource = rows.Select(Row).ToList();
        if (kept is { } uid && rows.FirstOrDefault(item => item.ItemUid == uid) is { } again)
        {
            _list.SelectedIndex = rows.ToList().IndexOf(again);
        }

        _note.Text = _kit.Model.Inspected is null ? Loc.T(Str.InspNoPlayer) : _items.Count == 0 ? Loc.T(Str.InspEmpty) : Loc.F(Str.InspItemCount, _items.Count);
    }

    private ListBoxItem Row(Item item)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("32,*,Auto"), Margin = new Thickness(4, 2) };
        var art = _catalog?.Items.Find(item.ItemIndex) is { } found ? GmPickers.Icon(found.Definition) : null;
        var picture = new GmPictureSlot(() => _kit.Model.Art, 28, 1, art);
        Grid.SetColumn(picture, 0);
        var name = new TextBlock { Text = $"{NameOf(item.ItemIndex)} · {item.ItemIndex}", VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(6, 0) };
        Grid.SetColumn(name, 1);
        var count = new TextBlock { Text = Loc.F(Str.InspTimes, item.Stack), VerticalAlignment = VerticalAlignment.Center, Foreground = Tokens.TextSecondary };
        Grid.SetColumn(count, 2);
        grid.Children.Add(picture);
        grid.Children.Add(name);
        grid.Children.Add(count);
        return new ListBoxItem { Tag = item, Content = grid };
    }

    public IReadOnlyList<string> PrepareRemove(GmChecks checks)
    {
        var player = _kit.Model.Inspected;
        checks.Require(player is not null, null, Loc.T(Str.InspNoPlayer));
        var held = Selected;
        checks.Require(held is not null, null, Loc.T(Str.InspPickItem));
        var amount = checks.Number(_count, Loc.T(Str.InspRemoveCount), 1, held?.Stack ?? 1);
        return [player?.Name ?? string.Empty, InspectPlaces.Word(Place), (held?.ItemUid ?? 0).ToString(CultureInfo.InvariantCulture), amount];
    }

    public GmConfirm ConfirmRemove(IReadOnlyList<string> arguments)
    {
        var held = _items.FirstOrDefault(item => item.ItemUid.ToString(CultureInfo.InvariantCulture) == arguments[2]);
        return new GmConfirm(Loc.F(Str.InspRemoveConfirm, arguments[3], held is null ? arguments[2] : NameOf(held.ItemIndex), Words.Of(Place), arguments[0]), Loc.T(Str.InspRemoveDetail), Loc.T(Str.InspRemove));
    }

    private IReadOnlyList<string> TidyArguments(GmChecks checks)
    {
        var player = _kit.Model.Inspected;
        checks.Require(player is not null, null, Loc.T(Str.InspNoPlayer));
        return [player?.Name ?? string.Empty, InspectPlaces.Word(Place)];
    }

    private void Done(GmOutcome outcome)
    {
        if (outcome.Ok)
        {
            _ = _kit.Model.ReloadInspectedAsync();
        }
    }

    internal static class Words
    {
        public static string Of(InspectPlace place) => place switch
        {
            InspectPlace.Bag => Loc.T(Str.InspPlaceBag),
            InspectPlace.Warehouse => Loc.T(Str.InspPlaceWarehouse),
            _ => Loc.T(Str.InspPlaceBank),
        };

        public static string Title(InspectPlace place) => place switch
        {
            InspectPlace.Bag => Loc.T(Str.InspBagTitle),
            InspectPlace.Warehouse => Loc.T(Str.InspWarehouseTitle),
            _ => Loc.T(Str.InspBankTitle),
        };

        public static string Hint(InspectPlace place) => place switch
        {
            InspectPlace.Bag => Loc.T(Str.InspBagHint),
            InspectPlace.Warehouse => Loc.T(Str.InspWarehouseHint),
            _ => Loc.T(Str.InspBankHint),
        };
    }
}

public static class GmInspector
{
    public const string GiveCommand = "inspect-give-item";
    public const string GaldersCommand = "inspect-galders";

    public static Border Header(GmKit kit)
    {
        ArgumentNullException.ThrowIfNull(kit);
        var model = kit.Model;
        var name = new TextBlock { FontWeight = FontWeight.SemiBold, FontSize = Tokens.FontSizeBody + 2 };
        var money = GmKit.Hint(string.Empty);
        void Fill()
        {
            if (model.Inspected is not { } player)
            {
                name.Text = Loc.T(Str.InspTitle);
                money.Text = Loc.T(Str.InspNoPlayer);
                return;
            }

            name.Text = Loc.F(Str.InspHeader, player.Name, player.Level, player.AccountName);
            money.Text = Loc.F(Str.InspHeaderMoney, player.Galders.ToString("N0", CultureInfo.CurrentCulture), player.BankGalders.ToString("N0", CultureInfo.CurrentCulture), player.Cash is { } cash ? cash.ToString("N0", CultureInfo.CurrentCulture) : Loc.T(Str.InspNoCash), player.TimeCapsuleCoupons, player.SlotCoupons);
        }

        model.InspectedChanged += Fill;
        model.CharacterChosen += chosen => _ = model.InspectAsync(chosen);
        Fill();
        var stack = new StackPanel { Spacing = 2 };
        stack.Children.Add(name);
        stack.Children.Add(money);
        return new Border { Background = Tokens.Surface1, BorderBrush = Tokens.Accent, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(14, 8), Child = stack };
    }

    public static Border StorageGive(GmKit kit, InspectPlace place)
    {
        ArgumentNullException.ThrowIfNull(kit);
        var picker = GmPickers.Item(kit.Model);
        picker.ResultsHeight = 50;
        var count = GmKit.Box(Loc.T(Str.GmPlayersPageCount), 80, "1");
        var give = kit.Tool(Loc.T(Str.GmPlayersPageGive), GiveCommand, checks =>
        {
            var player = kit.Model.Inspected;
            checks.Require(player is not null, null, Loc.T(Str.InspNoPlayer));
            var id = checks.Number(picker.Id, Loc.T(Str.GmPlayersPageTheItemId), 1, int.MaxValue);
            return [player?.Name ?? string.Empty, InspectPlaces.Word(place), id, checks.Number(count, Loc.T(Str.GmPlayersPageCount), 1, ushort.MaxValue)];
        }, null, outcome =>
        {
            if (outcome.Ok)
            {
                _ = kit.Model.ReloadInspectedAsync();
            }
        }, primary: true);
        return GmKit.Section(
            Loc.T(Str.InspGiveTitle),
            Loc.F(Str.InspGiveHint, GmItemShelf.Words.Of(place)),
            picker,
            GmKit.Line(GmKit.Field(Loc.T(Str.GmPlayersPageCount), count), give));
    }

    public static Border Galders(GmKit kit)
    {
        ArgumentNullException.ThrowIfNull(kit);
        Control Row(InspectPlace place, string label)
        {
            var amount = GmKit.Box(Loc.T(Str.InspAmount), 130, "1000");
            Button Change(string text, bool take) => kit.Tool(text, GaldersCommand, checks =>
            {
                var player = kit.Model.Inspected;
                checks.Require(player is not null, null, Loc.T(Str.InspNoPlayer));
                var value = checks.Number(amount, Loc.T(Str.InspAmount), 1, GmInspect.MaxMoneyStep);
                return [player?.Name ?? string.Empty, InspectPlaces.Word(place), take && value.Length > 0 ? "-" + value : value];
            }, take ? arguments => new GmConfirm(Loc.F(Str.InspTakeGaldersConfirm, arguments[2].TrimStart('-'), GmItemShelf.Words.Of(place), arguments[0]), Loc.T(Str.InspTakeGaldersDetail), Loc.T(Str.InspTake)) : null, outcome =>
            {
                if (outcome.Ok)
                {
                    _ = kit.Model.ReloadInspectedAsync();
                }
            }, primary: !take);
            return GmKit.Line(GmKit.Field(label, amount), Change(Loc.T(Str.InspAdd), false), Change(Loc.T(Str.InspTake), true));
        }

        return GmKit.Section(Loc.T(Str.InspGaldersTitle), Loc.T(Str.InspGaldersHint), Row(InspectPlace.Bag, Loc.T(Str.InspGaldersBag)), Row(InspectPlace.Bank, Loc.T(Str.InspGaldersBank)));
    }

    public static Border Cash(GmKit kit)
    {
        ArgumentNullException.ThrowIfNull(kit);
        var amount = GmKit.Box(Loc.T(Str.InspAmount), 130, "100");
        Button Change(string text, bool take) => kit.InspectBook(text, checks =>
        {
            checks.Require(kit.Model.Inspected is not null, null, Loc.T(Str.InspNoPlayer));
            return [checks.Number(amount, Loc.T(Str.InspAmount), 1, GmInspect.MaxMoneyStep)];
        }, arguments => book => GmInspect.Cash(book, kit.Model.Inspected!, (take ? -1 : 1) * long.Parse(arguments[0], CultureInfo.InvariantCulture)),
        take ? arguments => new GmConfirm(Loc.F(Str.InspTakeCashConfirm, arguments[0], kit.Model.Inspected?.AccountName ?? string.Empty), Loc.T(Str.InspTakeCashDetail), Loc.T(Str.InspTake)) : null,
        outcome =>
        {
            if (outcome.Ok)
            {
                _ = kit.Model.ReloadInspectedAsync();
            }
        }, !take);
        return GmKit.Section(Loc.T(Str.InspCashTitle), Loc.T(Str.InspCashHint), GmKit.Line(GmKit.Field(Loc.T(Str.InspAmount), amount), Change(Loc.T(Str.InspAdd), false), Change(Loc.T(Str.InspTake), true)));
    }

    public static Border Coupons(GmKit kit)
    {
        ArgumentNullException.ThrowIfNull(kit);
        var amount = GmKit.Box(Loc.T(Str.GmPlayersPageHowMany), 90, "1");
        var kind = GmKit.Choice([GmInspect.KindName(CouponKind.TimeCapsule), GmInspect.KindName(CouponKind.Slot)], 150);
        CouponKind Chosen() => kind.SelectedIndex == 1 ? CouponKind.Slot : CouponKind.TimeCapsule;
        Button Change(string text, bool take) => kit.InspectBook(text, checks =>
        {
            checks.Require(kit.Model.Inspected is not null, null, Loc.T(Str.InspNoPlayer));
            return [checks.Number(amount, Loc.T(Str.GmPlayersPageHowMany), 1, CouponRules.MaxGrant)];
        }, arguments => book => GmInspect.Coupons(book, kit.Model.Inspected!, Chosen(), (take ? -1 : 1) * int.Parse(arguments[0], CultureInfo.InvariantCulture)),
        take ? arguments => new GmConfirm(Loc.F(Str.InspTakeCouponsConfirm, arguments[0], GmInspect.KindName(Chosen()), kit.Model.Inspected?.AccountName ?? string.Empty), Loc.T(Str.InspTakeCouponsDetail), Loc.T(Str.InspTake)) : null,
        outcome =>
        {
            if (outcome.Ok)
            {
                _ = kit.Model.ReloadInspectedAsync();
            }
        }, !take);
        return GmKit.Section(Loc.T(Str.GmPlayersPageCoupons), Loc.T(Str.InspCouponsHint), GmKit.Line(GmKit.Field(Loc.T(Str.InspCouponKind), kind), GmKit.Field(Loc.T(Str.GmPlayersPageHowMany), amount), Change(Loc.T(Str.InspAdd), false), Change(Loc.T(Str.InspTake), true)));
    }

    public static Border Guardian(GmKit kit)
    {
        ArgumentNullException.ThrowIfNull(kit);
        var host = new ContentControl();
        var hint = GmKit.Hint(Loc.T(Str.InspNoPlayer));
        async Task RebuildAsync()
        {
            host.Content = null;
            if (kit.Model.Inspected is not { } player)
            {
                hint.Text = Loc.T(Str.InspNoPlayer);
                return;
            }

            var catalog = await kit.Model.CatalogAsync().ConfigureAwait(true);
            if (catalog.Guardians is null)
            {
                hint.Text = Loc.T(Str.GmGuardianNoData);
                return;
            }

            hint.Text = Loc.T(Str.GmPlayersPageGiveGuardianHint);
            host.Content = new GmGuardianView(kit, catalog.Guardians, player.Name);
        }

        kit.Model.Wire(GmGuardianView.Command);
        kit.Model.Wire(GmGuardianView.RemoveCommand);
        string? shownFor = null;
        kit.Model.InspectedChanged += () =>
        {
            if (kit.Model.Inspected?.Name != shownFor)
            {
                shownFor = kit.Model.Inspected?.Name;
                _ = RebuildAsync();
            }
        };
        return GmKit.Section(Loc.T(Str.GmPlayersPageGiveGuardian), null, hint, host);
    }

    public static Border OtherCharacters(GmKit kit)
    {
        ArgumentNullException.ThrowIfNull(kit);
        var list = new StackPanel { Spacing = 2 };
        var note = GmKit.Hint(Loc.T(Str.InspNoPlayer));
        async Task FillAsync()
        {
            list.Children.Clear();
            if (kit.Model.Inspected is not { } player)
            {
                note.Text = Loc.T(Str.InspNoPlayer);
                return;
            }

            var others = (await kit.Model.FindCharactersAsync(player.AccountName).ConfigureAwait(true)).Where(found => found.AccountName == player.AccountName && found.CharacterId != player.CharacterId).ToList();
            note.Text = others.Count == 0 ? Loc.T(Str.InspNoOthers) : Loc.F(Str.InspOthersCount, others.Count);
            foreach (var other in others)
            {
                var pick = GmKit.Plain(Loc.F(Str.InspOtherRow, other.Name, other.Level));
                pick.Click += (_, _) => kit.Model.Choose(other.Name, other.AccountName);
                list.Children.Add(pick);
            }
        }

        kit.Model.InspectedChanged += () => _ = FillAsync();
        return GmKit.Section(Loc.T(Str.InspOthersTitle), null, note, list);
    }
}
