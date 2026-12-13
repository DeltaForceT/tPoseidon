using tPoseidon.Core.Game.PlayerShop;
using tPoseidon.Core.LibConfig;

namespace tPoseidon.Hosting.GameMaster;

public sealed record ItemCategory(byte Id, HostStr Label)
{
    public string Name => Loc.T(Label);
}

public static class ItemCategories
{
    public static IReadOnlyList<ItemCategory> All { get; } =
    [
        new(PlayerShopSearchRules.WeaponCategory, HostStr.HostItemCategoriesWeapons),
        new(PlayerShopSearchRules.GunCategory, HostStr.HostItemCategoriesGuns),
        new(PlayerShopSearchRules.HatCategory, HostStr.HostItemCategoriesHats),
        new(PlayerShopSearchRules.ShieldCategory, HostStr.HostItemCategoriesShields),
        new(PlayerShopSearchRules.CapeCategory, HostStr.HostItemCategoriesCapes),
        new(PlayerShopSearchRules.AccessoryCategory, HostStr.HostItemCategoriesAccessories),
        new(PlayerShopSearchRules.ArmourCategory, HostStr.HostItemCategoriesBeltsAndShoes),
        new(PlayerShopSearchRules.PetCategory, HostStr.HostItemCategoriesPets),
        new(PlayerShopSearchRules.HeadCategory, HostStr.HostItemCategoriesHeadItems),
        new(PlayerShopSearchRules.FaceCategory, HostStr.HostItemCategoriesFaceItems),
        new(PlayerShopSearchRules.DrillCategory, HostStr.HostItemCategoriesDrills),
        new(PlayerShopSearchRules.FashionCategory, HostStr.HostItemCategoriesFashion),
        new(PlayerShopSearchRules.PotionCategory, HostStr.HostItemCategoriesPotions),
        new(PlayerShopSearchRules.CardCategory, HostStr.HostItemCategoriesCards),
        new(PlayerShopSearchRules.OtherCategory, HostStr.HostItemCategoriesOtherItems),
    ];

    public static ItemCategory Of(ItemParamEntry definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        var id = PlayerShopSearchRules.CategoryOf(definition);
        return All.First(category => category.Id == id);
    }
}
