using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using tPoseidon.Core.Data;
using tPoseidon.Core.Game.Guardian;
using tPoseidon.Core.Game.Items;
using tPoseidon.Core.Game.Progression;
using tPoseidon.Core.LibConfig;
using tPoseidon.Hosting.GameMaster;

namespace tPoseidon.Panel;

public sealed class GmProfileList<T> : StackPanel where T : class
{
    private readonly GmKit _kit;
    private readonly ListBox _list = new() { Background = Tokens.Surface0, BorderBrush = Tokens.BorderSubtle, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), FontSize = Tokens.FontSizeBody };
    private readonly TextBlock _note = GmKit.Hint(string.Empty);
    private readonly Func<InspectedPlayer, GameCatalog, Task<IReadOnlyList<T>?>> _load;
    private readonly Func<T, GameCatalog, (GmArt? Art, string Text, string Side)> _row;
    private readonly Func<int, string> _counted;
    private readonly string _empty;
    private GameCatalog? _catalog;
    private IReadOnlyList<T> _rows = [];

    public GmProfileList(GmKit kit, double height, Func<InspectedPlayer, GameCatalog, Task<IReadOnlyList<T>?>> load, Func<T, GameCatalog, (GmArt? Art, string Text, string Side)> row, Func<int, string> counted, string empty)
    {
        ArgumentNullException.ThrowIfNull(kit);
        _kit = kit;
        _load = load ?? throw new ArgumentNullException(nameof(load));
        _row = row ?? throw new ArgumentNullException(nameof(row));
        _counted = counted ?? throw new ArgumentNullException(nameof(counted));
        _empty = empty;
        _list.Height = height;
        _list.SelectionChanged += (_, _) => SelectionChanged?.Invoke();
        Spacing = 4;
        Children.Add(_note);
        Children.Add(_list);
        kit.Model.InspectedChanged += () => _ = LoadAsync();
        Show();
        if (kit.Model.Inspected is not null)
        {
            _ = LoadAsync();
        }
    }

    public event Action? SelectionChanged;

    public ListBox List => _list;

    public IReadOnlyList<T> Rows => _rows;

    public GameCatalog? Catalog => _catalog;

    public T? Selected => (_list.SelectedItem as ListBoxItem)?.Tag as T;

    public async Task LoadAsync()
    {
        if (_kit.Model.Inspected is not { } player)
        {
            _rows = [];
            Show();
            return;
        }

        _catalog = await _kit.Model.CatalogAsync().ConfigureAwait(true);
        _rows = await _load(player, _catalog).ConfigureAwait(true) ?? [];
        Show();
    }

    private void Show()
    {
        var kept = Selected;
        var catalog = _catalog;
        _list.ItemsSource = catalog is null ? new List<ListBoxItem>() : _rows.Select(row => Row(row, catalog)).ToList();
        if (kept is not null && _rows.ToList().IndexOf(kept) is var at and >= 0)
        {
            _list.SelectedIndex = at;
        }

        _note.Text = _kit.Model.Inspected is null ? Loc.T(Str.InspNoPlayer) : _rows.Count == 0 ? _empty : _counted(_rows.Count);
    }

    private ListBoxItem Row(T row, GameCatalog catalog)
    {
        var (art, text, side) = _row(row, catalog);
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("32,*,Auto"), Margin = new Thickness(4, 2) };
        var picture = new GmPictureSlot(() => _kit.Model.Art, 28, 1, art);
        Grid.SetColumn(picture, 0);
        var name = new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(6, 0) };
        Grid.SetColumn(name, 1);
        var extra = new TextBlock { Text = side, VerticalAlignment = VerticalAlignment.Center, Foreground = Tokens.TextSecondary };
        Grid.SetColumn(extra, 2);
        grid.Children.Add(picture);
        grid.Children.Add(name);
        grid.Children.Add(extra);
        return new ListBoxItem { Tag = row, Content = grid };
    }
}

public static class GmProfileSections
{
    public static string Command(ProfileOp op) => "profile-" + ProfileRules.Word(op);

    public static string ItemName(GameCatalog catalog, int itemIndex) => catalog.Items.Find(itemIndex)?.Name ?? Loc.F(Str.InspUnknownItem, itemIndex);

    public static GmArt? ItemArt(GameCatalog catalog, int itemIndex) => catalog.Items.Find(itemIndex) is { } found ? GmPickers.Icon(found.Definition) : null;

    public static string SlotName(int slot) => slot switch
    {
        EquipmentSlot.Hat => Loc.T(Str.InspSlotHat),
        EquipmentSlot.Weapon => Loc.T(Str.InspSlotWeapon),
        EquipmentSlot.Shield => Loc.T(Str.InspSlotShield),
        EquipmentSlot.Belt => Loc.T(Str.InspSlotBelt),
        EquipmentSlot.Accessory => Loc.T(Str.InspSlotAccessory),
        EquipmentSlot.SecondAccessory => Loc.T(Str.InspSlotAccessory2),
        EquipmentSlot.Ear => Loc.T(Str.InspSlotEar),
        EquipmentSlot.Tail => Loc.T(Str.InspSlotTail),
        EquipmentSlot.Drill => Loc.T(Str.InspSlotDrill),
        EquipmentSlot.Pet => Loc.T(Str.InspSlotPet),
        >= EquipmentSlot.FirstCostume and < EquipmentSlot.Shoes => Loc.F(Str.InspSlotCostume, slot - EquipmentSlot.FirstCostume + 1),
        EquipmentSlot.Shoes => Loc.T(Str.InspSlotShoes),
        EquipmentSlot.Socks => Loc.T(Str.InspSlotSocks),
        EquipmentSlot.Common => Loc.T(Str.InspSlotCommon),
        EquipmentSlot.Cape => Loc.T(Str.InspSlotCape),
        EquipmentSlot.SpeedAccessory => Loc.T(Str.InspSlotSpeed),
        _ => slot.ToString(CultureInfo.InvariantCulture),
    };

    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);

    private static void Reload(GmKit kit, GmOutcome outcome)
    {
        if (outcome.Ok)
        {
            _ = kit.Model.ReloadInspectedAsync();
        }
    }

    private static string Who(GmKit kit, GmChecks checks)
    {
        checks.Require(kit.Model.Inspected is not null, null, Loc.T(Str.InspNoPlayer));
        return kit.Model.Inspected?.Name ?? string.Empty;
    }

    public static GmProfileList<InspectSkill> SkillList(GmKit kit) => new(
        kit,
        150,
        (player, _) => kit.Model.ProfileAsync<IReadOnlyList<InspectSkill>?>(Loc.T(Str.InspSkillsTitle), book => book.Skills(player.Name)),
        (skill, catalog) =>
        {
            var found = catalog.Skills.FirstOrDefault(entry => entry.Id == skill.SkillId);
            return (found is null ? null : GmPickers.SkillIcon(found), Loc.F(Str.InspSkillRow, found?.Name ?? Number(skill.SkillId), skill.SkillId, skill.Level, found?.MaxLevel ?? ProfileRules.SkillHighestLevel), string.Empty);
        },
        count => Loc.F(Str.InspSkillCount, count),
        Loc.T(Str.InspNoSkills));

    public static Control[] Skills(GmKit kit)
    {
        var list = SkillList(kit);
        var level = GmKit.Box(Loc.T(Str.GmPickersLevel), 80, "1");
        list.SelectionChanged += () =>
        {
            if (list.Selected is { } held)
            {
                level.Text = Number(held.Level);
            }
        };
        string NameOf(int id) => list.Catalog?.Skills.FirstOrDefault(entry => entry.Id == id)?.Name ?? Number(id);
        IReadOnlyList<string> Pick(GmChecks checks, bool withLevel)
        {
            var who = Who(kit, checks);
            checks.Require(list.Selected is not null, null, Loc.T(Str.InspPickSkill));
            var id = Number(list.Selected?.SkillId ?? 0);
            return withLevel ? [who, id, checks.Number(level, Loc.T(Str.GmPickersLevel), 1, ProfileRules.SkillHighestLevel)] : [who, id];
        }

        var setLevel = kit.Tool(Loc.T(Str.InspSetLevel), Command(ProfileOp.LearnSkill), checks => Pick(checks, true), null, outcome => Reload(kit, outcome), primary: true);
        var remove = kit.Tool(Loc.T(Str.InspRemove), Command(ProfileOp.ForgetSkill), checks => Pick(checks, false), arguments => new GmConfirm(Loc.F(Str.InspForgetConfirm, NameOf(int.Parse(arguments[1], CultureInfo.InvariantCulture)), arguments[0]), Loc.T(Str.InspForgetDetail), Loc.T(Str.InspRemove)), outcome => Reload(kit, outcome));
        return [GmKit.Section(Loc.T(Str.InspSkillsTitle), Loc.T(Str.InspSkillsHint), list, GmKit.Line(GmKit.Field(Loc.T(Str.GmPickersLevel), level), setLevel, remove))];
    }

    public static Control[] Equipment(GmKit kit)
    {
        var worn = new GmProfileList<InspectItem>(
            kit,
            100,
            (player, _) => kit.Model.ProfileAsync<IReadOnlyList<InspectItem>?>(Loc.T(Str.InspEquipTitle), book => book.Worn(player.Name)),
            (item, catalog) => (ItemArt(catalog, item.ItemIndex), Loc.F(Str.InspSlotRow, SlotName(item.Slot), ItemName(catalog, item.ItemIndex)), string.Empty),
            count => Loc.F(Str.InspItemCount, count),
            Loc.T(Str.InspNothingWorn));
        var wearable = new GmProfileList<InspectItem>(
            kit,
            100,
            async (player, catalog) => (await kit.Model.ProfileAsync<IReadOnlyList<InspectItem>?>(Loc.T(Str.InspBagWearable), book => book.Bag(player.Name)))?
                .Where(item => catalog.Items.Find(item.ItemIndex) is { } found && EquipmentRules.SlotOfType(found.Definition.Type) != EquipmentRules.NoSlot).ToList(),
            (item, catalog) => (ItemArt(catalog, item.ItemIndex), $"{ItemName(catalog, item.ItemIndex)} · {item.ItemIndex}", Loc.F(Str.InspTimes, item.Stack)),
            count => Loc.F(Str.InspItemCount, count),
            Loc.T(Str.InspNoWearable));
        var slot = GmKit.Choice(Enumerable.Range(0, EquipmentSlot.Count).Select(SlotName), 170);
        slot.SelectedIndex = EquipmentSlot.Weapon;
        void SlotFor(ItemName? found)
        {
            if (found is null)
            {
                return;
            }

            var natural = EquipmentRules.SlotFor(found.Definition, taken => worn.Rows.Any(held => held.Slot == taken));
            if (natural != EquipmentRules.NoSlot)
            {
                slot.SelectedIndex = natural;
            }
        }

        wearable.SelectionChanged += () => SlotFor(wearable.Selected is { } picked ? wearable.Catalog?.Items.Find(picked.ItemIndex) : null);
        string WornName(string uid) => worn.Rows.FirstOrDefault(item => Number((long)item.Uid) == uid) is { } held && worn.Catalog is { } catalog ? ItemName(catalog, held.ItemIndex) : uid;
        IReadOnlyList<string> PickWorn(GmChecks checks)
        {
            var who = Who(kit, checks);
            checks.Require(worn.Selected is not null, null, Loc.T(Str.InspPickWorn));
            return [who, Number((long)(worn.Selected?.Uid ?? 0))];
        }

        var takeOff = kit.Tool(Loc.T(Str.InspTakeOff), Command(ProfileOp.Unequip), PickWorn, arguments => new GmConfirm(Loc.F(Str.InspTakeOffConfirm, WornName(arguments[1]), arguments[0]), Loc.T(Str.InspTakeOffDetail), Loc.T(Str.InspTakeOff)), outcome => Reload(kit, outcome), primary: true);
        var delete = kit.Tool(Loc.T(Str.InspDeleteWorn), Command(ProfileOp.DeleteWorn), PickWorn, arguments => new GmConfirm(Loc.F(Str.InspDeleteWornConfirm, WornName(arguments[1]), arguments[0]), Loc.T(Str.InspDeleteWornDetail), Loc.T(Str.InspDeleteWorn)), outcome => Reload(kit, outcome));
        var wearBag = kit.Tool(Loc.T(Str.InspWearBag), Command(ProfileOp.Equip), checks =>
        {
            var who = Who(kit, checks);
            checks.Require(wearable.Selected is not null, null, Loc.T(Str.InspPickWearable));
            return [who, Number((long)(wearable.Selected?.Uid ?? 0)), Number(wearable.Selected?.ItemIndex ?? 0), Number(Math.Max(0, slot.SelectedIndex))];
        }, arguments => new GmConfirm(Loc.F(Str.InspWearConfirm, wearable.Catalog is { } catalog ? ItemName(catalog, int.Parse(arguments[2], CultureInfo.InvariantCulture)) : arguments[2], arguments[0], SlotName(int.Parse(arguments[3], CultureInfo.InvariantCulture))), Loc.T(Str.InspWearDetail), Loc.T(Str.InspWear)), outcome => Reload(kit, outcome), primary: true);
        var wornSection = GmKit.Section(Loc.T(Str.InspEquipTitle), Loc.T(Str.InspEquipHint), worn, GmKit.Line(takeOff, delete));
        var wearSection = GmKit.Section(Loc.T(Str.InspWearTitle), Loc.T(Str.InspWearHint), wearable, GmKit.Line(GmKit.Field(Loc.T(Str.InspSlot), slot), wearBag));
        return [Side(wornSection, wearSection)];
    }

    public static Control[] WearNew(GmKit kit)
    {
        var slot = GmKit.Choice(Enumerable.Range(0, EquipmentSlot.Count).Select(SlotName), 170);
        slot.SelectedIndex = EquipmentSlot.Weapon;
        var picker = GmPickers.Item(kit.Model);
        picker.ResultsHeight = 120;
        picker.Id.TextChanged += async (_, _) =>
        {
            if (int.TryParse(picker.Id.Text, NumberStyles.None, CultureInfo.InvariantCulture, out var typed)
                && (await kit.Model.CatalogAsync().ConfigureAwait(true)).Items.Find(typed) is { } found
                && EquipmentRules.SlotFor(found.Definition, _ => false) is var natural and not EquipmentRules.NoSlot)
            {
                slot.SelectedIndex = natural;
            }
        };
        var wearGive = kit.Tool(Loc.T(Str.InspWearGive), Command(ProfileOp.GiveWorn), checks =>
        {
            var who = Who(kit, checks);
            return [who, checks.Number(picker.Id, Loc.T(Str.GmPlayersPageTheItemId), 1, int.MaxValue), Number(Math.Max(0, slot.SelectedIndex))];
        }, arguments => new GmConfirm(Loc.F(Str.InspWearConfirm, kit.Model.CatalogAsync() is { IsCompletedSuccessfully: true } loaded ? ItemName(loaded.Result, int.Parse(arguments[1], CultureInfo.InvariantCulture)) : arguments[1], arguments[0], SlotName(int.Parse(arguments[2], CultureInfo.InvariantCulture))), Loc.T(Str.InspWearDetail), Loc.T(Str.InspWear)), outcome => Reload(kit, outcome), primary: true);
        return [GmKit.Section(Loc.T(Str.InspWearTitle), Loc.T(Str.InspWearNewHint), picker, GmKit.Line(GmKit.Field(Loc.T(Str.InspSlot), slot), wearGive))];
    }

    public static Control[] Cards(GmKit kit)
    {
        var list = new GmProfileList<Item>(
            kit,
            200,
            async (player, catalog) => (await kit.Model.ItemsAsync(player, InspectPlace.Bag).ConfigureAwait(true))
                .Where(item => catalog.Items.Find(item.ItemIndex) is { } found && ProfileRules.IsCardType(found.Definition.Type))
                .OrderBy(item => item.ItemIndex).ThenBy(item => item.ItemUid).ToList(),
            (item, catalog) => (ItemArt(catalog, item.ItemIndex), $"{ItemName(catalog, item.ItemIndex)} · {item.ItemIndex}", Loc.F(Str.InspTimes, item.Stack)),
            count => Loc.F(Str.InspCardCount, count),
            Loc.T(Str.InspNoCards));
        var count = GmKit.Box(Loc.T(Str.InspRemoveCount), 90, "1");
        list.SelectionChanged += () =>
        {
            if (list.Selected is { } held)
            {
                count.Text = Number(held.Stack);
            }
        };
        var remove = kit.Tool(Loc.T(Str.InspRemove), Command(ProfileOp.TakeCard), checks =>
        {
            var who = Who(kit, checks);
            checks.Require(list.Selected is not null, null, Loc.T(Str.InspPickItem));
            var amount = checks.Number(count, Loc.T(Str.InspRemoveCount), 1, list.Selected?.Stack ?? 1);
            return [who, Number((long)(list.Selected?.ItemUid ?? 0)), Number(list.Selected?.ItemIndex ?? 0), amount];
        }, arguments => new GmConfirm(Loc.F(Str.InspRemoveConfirm, arguments[3], list.Catalog is { } catalog ? ItemName(catalog, int.Parse(arguments[2], CultureInfo.InvariantCulture)) : arguments[2], Loc.T(Str.InspPlaceBag), arguments[0]), Loc.T(Str.InspRemoveDetail), Loc.T(Str.InspRemove)), outcome => Reload(kit, outcome), primary: true);
        var sort = kit.Tool(Loc.T(Str.InspCardSort), Command(ProfileOp.SortCards), checks => [Who(kit, checks)], arguments => new GmConfirm(Loc.F(Str.InspCardSortConfirm, arguments[0]), Loc.T(Str.InspCardSortDetail), Loc.T(Str.InspCardSort)), outcome => Reload(kit, outcome));
        return [GmKit.Section(Loc.T(Str.InspCardsTitle), Loc.T(Str.InspCardsHint), list, GmKit.Line(GmKit.Field(Loc.T(Str.InspRemoveCount), count), remove, sort))];
    }

    public static Control[] GuardianEdit(GmKit kit)
    {
        var list = new GmProfileList<InspectGuardian>(
            kit,
            100,
            (player, _) => kit.Model.ProfileAsync<IReadOnlyList<InspectGuardian>?>(Loc.T(Str.InspGuardianEditTitle), book => book.Guardians(player.Name)),
            (guardian, _) => (null, Loc.F(guardian.Equipped ? Str.InspGuardianRowOut : Str.InspGuardianRow, guardian.Name, guardian.SlotNum + 1, guardian.Level, guardian.SkillPoint), string.Empty),
            count => Loc.F(Str.InspItemCount, count),
            Loc.T(Str.InspNoGuardians));
        var detail = GmKit.Hint(string.Empty);
        var level = GmKit.Box(Loc.T(Str.InspGuardianLevel), 150, "1");
        var points = GmKit.Box(Loc.T(Str.InspGuardianPoints), 150, "0");
        var runeSlot = GmKit.Choice(Enumerable.Range(1, ProfileRules.GuardianRuneSlots).Select(index => Number(index)), 70);
        runeSlot.SelectedIndex = 0;
        var rune = GmKit.Choice([Loc.T(Str.InspRuneEmpty)], 280);
        rune.SelectedIndex = 0;
        IReadOnlyList<GuardianGiftRune> runeChoices = [];
        void FillRunes()
        {
            runeChoices = list.Selected is { } picked && list.Catalog?.Guardians is { } catalog ? catalog.RunesForSlot(picked.Type, Math.Max(0, runeSlot.SelectedIndex)) : [];
            rune.ItemsSource = new[] { Loc.T(Str.InspRuneEmpty) }.Concat(runeChoices.Select(choice => $"{choice.Name} · {choice.SkillId}")).ToList();
            rune.SelectedIndex = 0;
        }

        var cardCatalog = new List<GuardianGiftCard>();
        var card = GmKit.Choice([string.Empty], 280);
        var cardLevel = GmKit.Box(Loc.T(Str.GmPickersLevel), 80, "1");
        void FillCards()
        {
            cardCatalog = list.Catalog?.Guardians?.Cards.ToList() ?? [];
            card.ItemsSource = cardCatalog.Select(choice => $"{choice.Name} · {choice.SkillId}").ToList();
            if (cardCatalog.Count > 0)
            {
                card.SelectedIndex = 0;
            }
        }

        list.SelectionChanged += () =>
        {
            if (list.Selected is not { } picked)
            {
                detail.Text = string.Empty;
                return;
            }

            level.Text = Number(picked.Level);
            points.Text = Number(picked.SkillPoint);
            var catalog = list.Catalog?.Guardians;
            var runes = picked.Skills.Where(skill => skill.Type == GuardianSkillType.Special).OrderBy(skill => skill.Slot).Select(skill => $"{skill.Slot + 1}: {catalog?.RuneOf(skill.SkillId)?.Name ?? Number(skill.SkillId)}").ToList();
            var skills = picked.Skills.Where(skill => skill.Type == GuardianSkillType.Card).OrderBy(skill => skill.Slot).Select(skill => $"{catalog?.CardOf(skill.SkillId)?.Name ?? Number(skill.SkillId)} {skill.Level}").ToList();
            detail.Text = Loc.F(Str.InspGuardianDetail, runes.Count == 0 ? Loc.T(Str.InspNoneWord) : string.Join(", ", runes), skills.Count == 0 ? Loc.T(Str.InspNoneWord) : string.Join(", ", skills));
            FillRunes();
        };
        list.List.PropertyChanged += (_, change) =>
        {
            if (change.Property == ItemsControl.ItemsSourceProperty)
            {
                FillCards();
            }
        };
        runeSlot.SelectionChanged += (_, _) => FillRunes();
        IReadOnlyList<string> Pick(GmChecks checks, params string[] more)
        {
            var who = Who(kit, checks);
            checks.Require(list.Selected is not null, null, Loc.T(Str.InspPickGuardian));
            return [who, Number((list.Selected?.SlotNum ?? 0) + 1), .. more];
        }

        string NameAt(string slot) => list.Rows.FirstOrDefault(guardian => Number(guardian.SlotNum + 1) == slot)?.Name ?? slot;
        var setLevel = kit.Tool(Loc.T(Str.InspSetLevel), Command(ProfileOp.GuardianLevel), checks => Pick(checks, checks.Number(level, Loc.T(Str.InspGuardianLevel), 1, ProfileRules.GuardianHighestLevel)),
            arguments => new GmConfirm(Loc.F(Str.InspGuardianLevelConfirm, NameAt(arguments[1]), arguments[0], arguments[2]), Loc.T(Str.InspGuardianLevelDetail), Loc.T(Str.InspSetLevel)), outcome => Reload(kit, outcome), primary: true);
        var setPoints = kit.Tool(Loc.T(Str.InspSetPoints), Command(ProfileOp.GuardianPoints), checks => Pick(checks, checks.Number(points, Loc.T(Str.InspGuardianPoints), 0, ProfileRules.GuardianPointsMost)), null, outcome => Reload(kit, outcome));
        var setRune = kit.Tool(Loc.T(Str.InspRuneSet), Command(ProfileOp.GuardianRune), checks =>
        {
            var chosen = rune.SelectedIndex > 0 && rune.SelectedIndex - 1 < runeChoices.Count ? runeChoices[rune.SelectedIndex - 1].SkillId : 0;
            return Pick(checks, Number(Math.Max(0, runeSlot.SelectedIndex) + 1), Number(chosen), Number(list.Selected?.Type ?? 0));
        }, arguments => new GmConfirm(Loc.F(Str.InspRuneConfirm, arguments[2], NameAt(arguments[1]), arguments[0]), Loc.T(Str.InspRuneDetail), Loc.T(Str.InspRuneSet)), outcome => Reload(kit, outcome));
        int ChosenCard() => card.SelectedIndex >= 0 && card.SelectedIndex < cardCatalog.Count ? cardCatalog[card.SelectedIndex].SkillId : 0;
        var setSkill = kit.Tool(Loc.T(Str.InspCardSkillSet), Command(ProfileOp.GuardianSkill), checks =>
        {
            checks.Require(ChosenCard() != 0, null, Loc.T(Str.GmGuardianNoData));
            return Pick(checks, Number(ChosenCard()), checks.Number(cardLevel, Loc.T(Str.GmPickersLevel), 1, ProfileRules.GuardianCardLevelMost));
        }, null, outcome => Reload(kit, outcome));
        var takeSkill = kit.Tool(Loc.T(Str.InspCardSkillTake), Command(ProfileOp.GuardianSkill), checks =>
        {
            checks.Require(ChosenCard() != 0, null, Loc.T(Str.GmGuardianNoData));
            return Pick(checks, Number(ChosenCard()), "0");
        }, arguments => new GmConfirm(Loc.F(Str.InspCardSkillConfirm, cardCatalog.FirstOrDefault(entry => Number(entry.SkillId) == arguments[2])?.Name ?? arguments[2], NameAt(arguments[1]), arguments[0]), Loc.T(Str.InspCardSkillDetail), Loc.T(Str.InspCardSkillTake)), outcome => Reload(kit, outcome));
        return
        [
            GmKit.Section(
                Loc.T(Str.InspGuardianEditTitle),
                Loc.T(Str.InspGuardianEditHint),
                list,
                detail,
                GmKit.Line(GmKit.Field(Loc.T(Str.InspGuardianLevel), level), setLevel, GmKit.Field(Loc.T(Str.InspGuardianPoints), points), setPoints),
                GmKit.Line(GmKit.Field(Loc.T(Str.InspRuneSlot), runeSlot), GmKit.Field(Loc.T(Str.InspRune), rune), setRune),
                GmKit.Line(GmKit.Field(Loc.T(Str.InspCardSkill), card), GmKit.Field(Loc.T(Str.GmPickersLevel), cardLevel), setSkill, takeSkill)),
        ];
    }

    public static Control[] Lower(GmKit kit)
    {
        var level = GmKit.Box(Loc.T(Str.InspLowerLevel), 110, "1");
        var tm = GmKit.Box(Loc.T(Str.InspLowerTmLevel), 110, "0");
        var lowerLevel = kit.Tool(Loc.T(Str.InspLowerButton), Command(ProfileOp.LowerLevel), checks => [Who(kit, checks), checks.Number(level, Loc.T(Str.InspLowerLevel), LevelExpChart.FirstLevel, ushort.MaxValue)],
            arguments => new GmConfirm(Loc.F(Str.InspLowerConfirm, arguments[0], arguments[1]), Loc.T(Str.InspLowerDetail), Loc.T(Str.InspLowerButton)), outcome => Reload(kit, outcome), primary: true);
        var lowerTm = kit.Tool(Loc.T(Str.InspLowerTmButton), Command(ProfileOp.LowerTmLevel), checks => [Who(kit, checks), checks.Number(tm, Loc.T(Str.InspLowerTmLevel), TmLevelChart.FirstLevel, TmLevelChart.LastLevel)],
            arguments => new GmConfirm(Loc.F(Str.InspLowerTmConfirm, arguments[0], arguments[1]), Loc.T(Str.InspLowerTmDetail), Loc.T(Str.InspLowerTmButton)), outcome => Reload(kit, outcome), primary: true);
        return
        [
            GmKit.Section(Loc.T(Str.InspLowerTitle), Loc.T(Str.InspLowerHint), GmKit.Line(GmKit.Field(Loc.T(Str.InspLowerLevel), level), lowerLevel)),
            GmKit.Section(Loc.T(Str.InspLowerTmTitle), Loc.T(Str.InspLowerTmHint), GmKit.Line(GmKit.Field(Loc.T(Str.InspLowerTmLevel), tm), lowerTm)),
        ];
    }

    public static Control[] CampItems(GmKit kit)
    {
        var list = new GmProfileList<MyCampHeld>(
            kit,
            200,
            (player, _) => kit.Model.CampReadAsync<IReadOnlyList<MyCampHeld>?>(Loc.T(Str.InspCampTitle), gifts => gifts.Find(player.Name) is { } owner ? gifts.Held(owner) : null),
            (held, catalog) =>
            {
                var camp = catalog.CampItems.FirstOrDefault(entry => entry.Id == held.ItemIndex);
                return (camp is null ? null : GmPickers.CampIcon(camp), Loc.F(Str.InspCampRow, camp?.Name ?? ItemName(catalog, held.ItemIndex), held.ItemIndex, held.NewItems, held.StoredItems), Loc.F(Str.InspTimes, held.Total));
            },
            count => Loc.F(Str.InspCampCount, count),
            Loc.T(Str.InspNoCampItems));
        var count = GmKit.Box(Loc.T(Str.InspRemoveCount), 90, "1");
        list.SelectionChanged += () =>
        {
            if (list.Selected is { } held)
            {
                count.Text = Number(held.Total);
            }
        };
        string NameOf(int id) => list.Catalog?.CampItems.FirstOrDefault(entry => entry.Id == id)?.Name ?? Number(id);
        var remove = kit.Camp(Loc.T(Str.InspRemove), GmCamp.TakeName, checks =>
        {
            var who = Who(kit, checks);
            checks.Require(list.Selected is not null, null, Loc.T(Str.InspPickItem));
            return [who, Number(list.Selected?.ItemIndex ?? 0), checks.Number(count, Loc.T(Str.InspRemoveCount), 1, list.Selected?.Total ?? 1)];
        }, arguments => gifts => GmCamp.Take(gifts, arguments[0], int.Parse(arguments[1], CultureInfo.InvariantCulture), int.Parse(arguments[2], CultureInfo.InvariantCulture)),
        arguments => new GmConfirm(Loc.F(Str.InspCampTakeConfirm, arguments[2], NameOf(int.Parse(arguments[1], CultureInfo.InvariantCulture)), arguments[0]), Loc.T(Str.InspCampTakeDetail), Loc.T(Str.InspRemove)),
        outcome =>
        {
            if (outcome.Ok)
            {
                _ = list.LoadAsync();
            }
        }, primary: true);
        return [GmKit.Section(Loc.T(Str.InspCampTitle), Loc.T(Str.InspCampHint), list, GmKit.Line(GmKit.Field(Loc.T(Str.InspRemoveCount), count), remove))];
    }

    private static Grid Side(Control left, Control right)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*") };
        Grid.SetColumn(right, 1);
        right.Margin = new Thickness(10, 0, 0, 0);
        grid.Children.Add(left);
        grid.Children.Add(right);
        return grid;
    }
}
