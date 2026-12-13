namespace tPoseidon.Core.Data;

public static class ItemHolderPlaces
{
    public const string Characters = "characters";
    public const string Camp = "camp";
    public const string Charged = "charged";
    public const string Mail = "mail";
    public const string Gift = "gift";
    public const string Couple = "couple";
    public const string CashShop = "cash-shop";
}

public sealed record ItemHolderCount(string Place, int Rows);

public interface IItemHolderStore
{
    IReadOnlyList<ItemHolderCount> CountHolders(IReadOnlyCollection<int> itemIds);
}
