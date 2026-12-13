namespace tPoseidon.Core.MapEdit.Scripts;

public enum NpcServiceKind
{
    Shop,
    Bank,
    Warehouse,
    CashBox,
    Refine,
    Growth,
    LookChange,
    EquipComposing,
    EquipReform,
    PetLevelUp,
    PetRetrain,
    FortuneHouse,
    CouponExchange,
    Melting,
    SlotExtend,
}

public sealed record NpcService(NpcServiceKind Kind, int Function, string DefaultLabel, MapStr Name)
{
    public bool IsShop => Kind == NpcServiceKind.Shop;
}

public static class NpcServices
{
    public const string DefaultGreeting = "Hello, {name}! How can I help you?";

    public static readonly IReadOnlyList<NpcService> All =
    [
        new(NpcServiceKind.Shop, 0, "Shop", MapStr.ServiceShop),
        new(NpcServiceKind.Bank, 17, "Bank", MapStr.ServiceBank),
        new(NpcServiceKind.Warehouse, 16, "Storage", MapStr.ServiceWarehouse),
        new(NpcServiceKind.CashBox, 35, "Cash box", MapStr.ServiceCashBox),
        new(NpcServiceKind.Refine, 71, "Refine", MapStr.ServiceRefine),
        new(NpcServiceKind.Growth, 72, "Maturing compound", MapStr.ServiceGrowth),
        new(NpcServiceKind.LookChange, 150, "Change look", MapStr.ServiceLookChange),
        new(NpcServiceKind.EquipComposing, 152, "Equipment composing", MapStr.ServiceEquipComposing),
        new(NpcServiceKind.EquipReform, 176, "Equipment reform", MapStr.ServiceEquipReform),
        new(NpcServiceKind.PetLevelUp, 173, "Pet level up", MapStr.ServicePetLevelUp),
        new(NpcServiceKind.PetRetrain, 177, "Pet retrain", MapStr.ServicePetRetrain),
        new(NpcServiceKind.FortuneHouse, 201, "Fortune house", MapStr.ServiceFortuneHouse),
        new(NpcServiceKind.CouponExchange, 208, "Coupon exchange", MapStr.ServiceCouponExchange),
        new(NpcServiceKind.Melting, 266, "Melting", MapStr.ServiceMelting),
        new(NpcServiceKind.SlotExtend, 267, "Slot extend", MapStr.ServiceSlotExtend),
    ];

    public static NpcService Of(NpcServiceKind kind) => All.First(service => service.Kind == kind);

    public static bool Has(IReadOnlyList<NpcBlock> body, NpcService service)
    {
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(service);
        return Menu(body) is { } menu && menu.Options.Any(option => Matches(option, service));
    }

    public static long? ShopOf(IReadOnlyList<NpcBlock> body)
    {
        ArgumentNullException.ThrowIfNull(body);
        if (Menu(body) is not { } menu) return null;
        return menu.Options.Select(option => option.Body.Count == 1 ? option.Body[0] as OpenShopBlock : null).FirstOrDefault(shop => shop is not null)?.NpcType;
    }

    public static IReadOnlyList<NpcBlock> Set(IReadOnlyList<NpcBlock> body, NpcService service, bool enabled, long shopType = 0)
    {
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(service);
        var blocks = body.ToList();
        var index = MenuIndex(blocks);
        if (!enabled)
        {
            if (index < 0) return blocks;
            var menu = (MenuBlock)blocks[index];
            var kept = menu.Options.Where(option => !Matches(option, service)).ToList();
            if (kept.Count == 0) blocks.RemoveAt(index);
            else blocks[index] = new MenuBlock(kept);
            return blocks;
        }

        if (Has(blocks, service))
        {
            return service.IsShop ? ReplaceShop(blocks, index, shopType) : blocks;
        }

        var added = new MenuOptionBlock(service.DefaultLabel, null, [Opener(service, shopType)]);
        if (index >= 0)
        {
            var menu = (MenuBlock)blocks[index];
            blocks[index] = new MenuBlock(menu.Options.Append(added).ToList());
            return blocks;
        }

        if (!blocks.Any(block => block is SayBlock)) blocks.Add(new SayBlock(DefaultGreeting));
        blocks.Add(new MenuBlock([added]));
        return blocks;
    }

    private static List<NpcBlock> ReplaceShop(List<NpcBlock> blocks, int index, long shopType)
    {
        if (index < 0) return blocks;
        var menu = (MenuBlock)blocks[index];
        blocks[index] = new MenuBlock(menu.Options.Select(option => option.Body.Count == 1 && option.Body[0] is OpenShopBlock ? option with { Body = [new OpenShopBlock(shopType)] } : option).ToList());
        return blocks;
    }

    private static NpcBlock Opener(NpcService service, long shopType) =>
        service.IsShop ? new OpenShopBlock(shopType) : new OpenFunctionBlock(service.Function, null);

    private static bool Matches(MenuOptionBlock option, NpcService service) =>
        option.Condition is null && option.Body.Count == 1 && option.Body[0] switch
        {
            OpenShopBlock => service.IsShop,
            OpenFunctionBlock function => !service.IsShop && function.Table is null && function.Function == service.Function,
            _ => false,
        };

    private static int MenuIndex(IReadOnlyList<NpcBlock> blocks)
    {
        for (var i = blocks.Count - 1; i >= 0; i--)
        {
            if (blocks[i] is MenuBlock) return i;
        }

        return -1;
    }

    private static MenuBlock? Menu(IReadOnlyList<NpcBlock> blocks)
    {
        var index = MenuIndex(blocks);
        return index < 0 ? null : (MenuBlock)blocks[index];
    }
}
