using tPoseidon.Core.Data;
using tPoseidon.Core.LibConfig;

namespace tPoseidon.Core.Game.Items;

public static class ItemRepairRules
{
    public const int MaterialItemId = 19629;
    public const int MaterialSubType = 63;
    public const int MinimumRequestBytes = 8;
    public const byte Repaired = 0;

    public static bool Repairable(ItemParamEntry definition, Item item)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(item);
        return definition.ObjectClass == ItemParamEntry.RareClass
            && item.RefineLevel < RefineRules.MaxLevel
            && definition.RefineType is >= 1 and <= RefineTables.Types
            && item.RefineState == RefineRules.Broken;
    }

    public static ushort Cost(Item item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return Math.Max((ushort)1, item.RefineLevel);
    }

    public static Item? Material(IEnumerable<Item> bag)
    {
        ArgumentNullException.ThrowIfNull(bag);
        return bag.Where(held => held.ItemIndex == MaterialItemId).OrderBy(held => held.ItemUid).FirstOrDefault();
    }

    public static bool MaterialUsable(ItemParamEntry definition, Item material, ushort cost)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(material);
        return definition.SubType == MaterialSubType && material.Stack >= cost;
    }
}
