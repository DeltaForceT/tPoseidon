namespace tPoseidon.WebShop;

public static class ShopRoutes
{
    public const string ClientFolder = "/myshop";
    public const string AgreePage = "agree_charge_cli.aspx";

    private static readonly string[] Methods = [HttpMethods.Get, HttpMethods.Post];

    public static IEnumerable<string> Prefixes { get; } = ["", ClientFolder];

    public static void Map(IEndpointRouteBuilder routes, ShopApp shop)
    {
        ArgumentNullException.ThrowIfNull(routes);
        ArgumentNullException.ThrowIfNull(shop);
        foreach (var prefix in Prefixes)
        {
            routes.MapMethods(prefix + "/BuyItem.aspx", Methods, (Delegate)shop.BuyItemPageAsync);
            routes.MapMethods(prefix + "/GiftItem.aspx", Methods, (Delegate)shop.GiftItemPageAsync);
            routes.MapMethods(prefix + "/mypoint.aspx", Methods, (Delegate)shop.MyPointAsync);
            routes.MapMethods(prefix + "/chargepoint.aspx", Methods, (Delegate)shop.ChargePointPageAsync);
            routes.MapMethods(prefix + "/" + AgreePage, Methods, (Delegate)shop.ChargePointPageAsync);
        }
    }
}
