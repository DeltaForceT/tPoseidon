using tPoseidon.Core.LibConfig;

namespace tPoseidon.Core.Game.Items;

public enum ItemUseHelper
{
    NoHelper,
    Refuses,
    Money,
    Potion,
    Card,
    Misc,
    Use,
    Throw,
    SkillCard,
    Bullet,
}

public enum ItemUseRefusal
{
    NotUsable,
    BelowLevel,
    WrongCharacterType,
    PotionNotNeeded,
}

public enum ItemUseEntry
{
    Plain,
    OnTarget,
    WithData,
}

public static class ItemUseRules
{
    public const int NoItemUseCondition = 4;
    public const int NonPotionBlockingCondition = 0x400;
    public const int ItemBanCondition = 0x80000;

    public static bool RefusedByCondition(int condition, int itemType, ItemUseEntry entry)
    {
        if ((condition & NoItemUseCondition) != 0) return true;
        if (entry == ItemUseEntry.OnTarget) return false;
        if ((condition & NonPotionBlockingCondition) != 0 && itemType != ItemParamEntry.PotionType) return true;
        return entry == ItemUseEntry.Plain && (condition & ItemBanCondition) != 0;
    }

    public const int MoneyType = 1;
    public const int CardType = 11;
    public const int MiscType = 14;
    public const int ThrowType = 16;
    public const int SkillCardType = 28;
    public const int BulletType = 29;
    public const int FirstMonsterCardSubType = 18;
    public const int LastMonsterCardSubType = 27;

    public const int FirstAttackCardSubType = 13;
    public const int SecondAttackCardSubType = 16;

    public static bool IsAttackCard(ItemParamEntry definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        return definition.Type == CardType && definition.SubType is FirstAttackCardSubType or SecondAttackCardSubType;
    }

    public static bool IsMonsterCard(ItemParamEntry definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        return definition.Type == CardType && definition.SubType is >= FirstMonsterCardSubType and <= LastMonsterCardSubType;
    }

    public static ItemUseHelper HelperOf(int type) => type switch
    {
        MoneyType => ItemUseHelper.Money,
        ItemParamEntry.PotionType => ItemUseHelper.Potion,
        CardType => ItemUseHelper.Card,
        MiscType => ItemUseHelper.Misc,
        ItemParamEntry.UseItemType => ItemUseHelper.Use,
        ThrowType => ItemUseHelper.Throw,
        SkillCardType => ItemUseHelper.SkillCard,
        BulletType => ItemUseHelper.Bullet,
        >= 2 and <= 8 or 13 or >= 17 and <= 27 or 34 => ItemUseHelper.Refuses,
        _ => ItemUseHelper.NoHelper,
    };

    public static ItemUseRefusal? Check(ItemParamEntry definition, int level, int characterType)
    {
        ArgumentNullException.ThrowIfNull(definition);
        if (!definition.IsUsable) return ItemUseRefusal.NotUsable;
        if (level < definition.MinLevel) return ItemUseRefusal.BelowLevel;
        if ((definition.Options & EquipmentRules.CharacterTypeOption) != 0
            && !EquipmentRules.FitsCharacterType(EquipmentRules.CharacterTypeMask(definition), characterType))
        {
            return ItemUseRefusal.WrongCharacterType;
        }
        return null;
    }

    public static bool PotionNotNeeded(ItemParamEntry definition, long hp, long maxHp, long mp, long maxMp)
    {
        ArgumentNullException.ThrowIfNull(definition);
        return (definition.Hp > 0 && hp >= maxHp) || (definition.Mp > 0 && mp >= maxMp);
    }
}
