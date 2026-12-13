using System.Globalization;
using tPoseidon.Core.Data;
using tPoseidon.Core.Game.Drilling;
using tPoseidon.Core.Game.Items;
using tPoseidon.Core.Game.Shop;
using tPoseidon.Core.LibConfig;

namespace tPoseidon.Hosting.GameMaster;

public sealed record ItemDetailLine(string Label, string Value);

public sealed record ItemDetails(string Title, IReadOnlyList<ItemDetailLine> Lines);

public sealed record ItemDetailData(
    IReadOnlyDictionary<string, string> Words,
    IReadOnlyDictionary<int, DrillParamEntry> Drills,
    CharacterTypeNames CharacterTypes,
    IReadOnlyDictionary<int, int> TimerMinutes)
{
    public static ItemDetailData Empty { get; } = new(new Dictionary<string, string>(), new Dictionary<int, DrillParamEntry>(), CharacterTypeNames.Empty, new Dictionary<int, int>());
}

public static class ItemDetailBuilder
{
    public const string StatWordPrefix = "ChrStatus_";

    private const int StatCount = EquipmentRules.ItemStatCount;

    private static readonly string[] StatCodes = ["AP", "AC", "DX", "MaxMP", "MA", "MD", "MaxWT", "DA", "LK", "MaxHP", "DP", "HV"];

    public static ItemDetails Build(ItemName item, ItemDetailData data)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(data);
        var words = data.Words;
        var drill = data.Drills.GetValueOrDefault(item.Id);
        var definition = item.Definition;
        var lines = new List<ItemDetailLine>
        {
            new(Loc.T(HostStr.HostItemDetailsItemId), Number(item.Id)),
            new(Loc.T(HostStr.HostItemDetailsGameDataTable), item.Table),
            new(Loc.T(HostStr.HostItemDetailsCategory), Loc.F(HostStr.HostItemDetailsTypeSubtype, ItemCategories.Of(definition).Name, Number(definition.Type), Number(definition.SubType))),
        };
        if (SlotName(definition.Type) is { } slot)
        {
            lines.Add(new(Loc.T(HostStr.HostItemDetailsWornOn), slot));
        }

        if (definition.MinLevel > 0)
        {
            lines.Add(new(Loc.T(HostStr.HostItemDetailsLevelRequired), Number(definition.MinLevel)));
        }

        if (definition.MinStatLevel != 0 && definition.MinStatType is >= 0 and < StatCount)
        {
            lines.Add(new(Loc.T(HostStr.HostItemDetailsStatRequired), $"{StatName(words, definition.MinStatType)} {Number(definition.MinStatLevel)}"));
        }

        if (CharacterTypes(definition, data.CharacterTypes) is { } types)
        {
            lines.Add(new(Loc.T(HostStr.HostItemDetailsCharacterTypes), types));
        }

        for (var index = 0; index < StatCount && index < definition.StatBonuses.Count; index++)
        {
            if (definition.StatBonuses[index] != 0)
            {
                lines.Add(new(StatName(words, index), Signed(definition.StatBonuses[index])));
            }
        }

        if (definition.SubType == ItemParamEntry.GunSubType && definition.Ap != 0)
        {
            lines.Add(new(Loc.F(HostStr.HostItemDetailsGun, StatName(words, 0)), Number(definition.Ap)));
        }

        if (definition.HpRecoveryRate != 0)
        {
            lines.Add(new(Loc.T(HostStr.HostItemDetailsHpRecoveryRate), definition.HpRecoveryRate.ToString("0.##", CultureInfo.InvariantCulture)));
        }

        if (definition.MpRecoveryRate != 0)
        {
            lines.Add(new(Loc.T(HostStr.HostItemDetailsMpRecoveryRate), definition.MpRecoveryRate.ToString("0.##", CultureInfo.InvariantCulture)));
        }

        lines.Add(new(Loc.T(HostStr.HostItemDetailsStack), definition.IsStackable ? Loc.T(HostStr.HostItemDetailsStackable) : Loc.T(HostStr.HostItemDetailsOneItemPerSlot)));
        if (data.TimerMinutes.TryGetValue(item.Id, out var minutes) && minutes > 0)
        {
            lines.Add(new(Loc.T(HostStr.HostItemDetailsTimeLimit), Duration(minutes)));
        }

        var options = Options(definition);
        if (options.Count > 0)
        {
            lines.Add(new(Loc.T(HostStr.HostItemDetailsOptions), string.Join(", ", options)));
        }

        if (definition.ReformCount > 0)
        {
            lines.Add(new(Loc.T(HostStr.HostItemDetailsReforms), Number(definition.ReformCount)));
        }

        if (definition.CompoundSlot > 0)
        {
            lines.Add(new(Loc.T(HostStr.HostItemDetailsCompoundSlots), Number(definition.CompoundSlot)));
        }

        lines.Add(new(Loc.T(HostStr.HostItemDetailsWeight), Number(definition.Weight)));
        lines.Add(new(Loc.T(HostStr.HostItemDetailsValue), Number(definition.Value)));
        if (definition.Type == ShopPrices.DrillType && drill is not null)
        {
            lines.Add(new(Loc.T(HostStr.HostItemDetailsDrillLevel), Number(drill.Grade)));
            lines.Add(new(Loc.T(HostStr.HostItemDetailsDrillDepth), Number(drill.DigDepth)));
            lines.Add(new(Loc.T(HostStr.HostItemDetailsDrillDurability), Number(drill.DrillLife)));
            lines.Add(new(Loc.T(HostStr.HostItemDetailsGroundNature), Number(drill.GroundNature)));
            lines.Add(new(Loc.T(HostStr.HostItemDetailsBarArea), Number(drill.BarEffArea)));
            lines.Add(new(Loc.T(HostStr.HostItemDetailsBarSpeed), Number(drill.BarSpeed)));
            lines.Add(new(Loc.T(HostStr.HostItemDetailsScoopMass), Number(drill.ScoopMass)));
        }

        return new ItemDetails(item.Name, lines);
    }

    public static ItemDetails Build(MyCampItemEntry item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return new ItemDetails(item.Name, [new(Loc.T(HostStr.HostItemDetailsItemId), Number(item.Id)), new(Loc.T(HostStr.HostItemDetailsGameDataTable), MyCampItemEntry.TableName)]);
    }

    public static string StatName(IReadOnlyDictionary<string, string> words, int index) =>
        words.TryGetValue(StatWordPrefix + Number(index), out var name) && name.Length > 0 ? name : StatCodes[index];

    private static string? SlotName(int type)
    {
        var slot = EquipmentRules.SlotOfType(type);
        if (slot == EquipmentRules.NoSlot)
        {
            return null;
        }

        return slot switch
        {
            EquipmentSlot.Hat => Loc.T(HostStr.HostItemDetailsHat),
            EquipmentSlot.Weapon => Loc.T(HostStr.HostItemDetailsWeapon),
            EquipmentSlot.Shield => Loc.T(HostStr.HostItemDetailsShield),
            EquipmentSlot.Belt => Loc.T(HostStr.HostItemDetailsBelt),
            EquipmentSlot.Accessory => Loc.T(HostStr.HostItemDetailsAccessory),
            EquipmentSlot.Ear => Loc.T(HostStr.HostItemDetailsEars),
            EquipmentSlot.Tail => Loc.T(HostStr.HostItemDetailsTail),
            EquipmentSlot.Drill => Loc.T(HostStr.HostItemDetailsDrill),
            EquipmentSlot.Pet => Loc.T(HostStr.HostItemDetailsPet),
            EquipmentSlot.Shoes => Loc.T(HostStr.HostItemDetailsShoes),
            EquipmentSlot.Socks => Loc.T(HostStr.HostItemDetailsSocks),
            EquipmentSlot.Cape => Loc.T(HostStr.HostItemDetailsCape),
            _ => Loc.F(HostStr.HostItemDetailsCostume, Number(slot - EquipmentSlot.FirstCostume + 1)),
        };
    }

    public static string Duration(int minutes)
    {
        var parts = new List<string>();
        var span = TimeSpan.FromMinutes(minutes);
        if (span.Days > 0) parts.Add(Plural(span.Days, "day"));
        if (span.Hours > 0) parts.Add(Plural(span.Hours, "hour"));
        if (span.Minutes > 0) parts.Add(Plural(span.Minutes, "minute"));
        return string.Join(" ", parts);
    }

    private static string Plural(int count, string unit) => $"{Number(count)} {unit}{(count == 1 ? string.Empty : "s")}";

    private static string? CharacterTypes(ItemParamEntry definition, CharacterTypeNames names)
    {
        if (!EquipmentRules.RestrictsCharacterType(definition))
        {
            return null;
        }

        var mask = EquipmentRules.CharacterTypeMask(definition);
        if ((mask & EquipmentRules.AllCharacterTypes) == EquipmentRules.AllCharacterTypes)
        {
            return null;
        }

        var allowed = Enumerable.Range(1, EquipmentRules.CharacterTypeCount).Where(type => EquipmentRules.FitsCharacterType(mask, type)).ToList();
        if (allowed.Count == 0)
        {
            return "none";
        }

        return string.Join("; ", allowed
            .GroupBy(CharacterTypeNames.SpeciesOf)
            .OrderBy(group => group.Key)
            .Select(group => $"{names.Species.GetValueOrDefault(group.Key) ?? Loc.F(HostStr.HostItemDetailsSpecies, Number(group.Key))}: {string.Join(", ", group.OrderBy(type => type).Select(type => names.Jobs.GetValueOrDefault(type) ?? Loc.F(HostStr.HostItemDetailsType, Number(type))))}"));
    }

    private static List<string> Options(ItemParamEntry definition)
    {
        var options = new List<string>();
        if (definition.IsUsable) options.Add("usable");
        if ((definition.Options & ShopPrices.NotSellableOption) != 0) options.Add(Loc.T(HostStr.HostItemDetailsCannotBeSoldToA));
        if (definition.OnlyDropperTakes) options.Add(Loc.T(HostStr.HostItemDetailsOnlyTheDropperCanPick));
        if (definition.IsKeptInBag) options.Add(Loc.T(HostStr.HostItemDetailsStaysInTheBag));
        if (definition.IsKeptWhenUsed) options.Add(Loc.T(HostStr.HostItemDetailsKeptWhenUsed));
        if (definition.HasRandomStats) options.Add(Loc.T(HostStr.HostItemDetailsRandomStats));
        if ((definition.ExtendedOptions & EquipmentRules.GmOnlyExtendedOption) != 0) options.Add(Loc.T(HostStr.HostItemDetailsGmOnly));
        if ((definition.Options & ItemParamEntry.NotReformOption) != 0) options.Add(Loc.T(HostStr.HostItemDetailsCannotBeReformed));
        return options;
    }

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static string Signed(int value) => value.ToString("+0;-0", CultureInfo.InvariantCulture);
}
