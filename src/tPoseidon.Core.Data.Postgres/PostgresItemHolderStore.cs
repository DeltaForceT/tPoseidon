using Npgsql;

namespace tPoseidon.Core.Data.Postgres;

public sealed class PostgresItemHolderStore : IItemHolderStore
{
    private static readonly (string Place, string Sql)[] Queries =
    [
        (ItemHolderPlaces.Characters, "SELECT COUNT(*) FROM items WHERE item_index = ANY(@ids)"),
        (ItemHolderPlaces.Camp, "SELECT COUNT(*) FROM mycamp_item WHERE item_index = ANY(@ids)"),
        (ItemHolderPlaces.Charged, "SELECT COUNT(*) FROM charged_item WHERE item_index = ANY(@ids)"),
        (ItemHolderPlaces.Mail, "SELECT COUNT(*) FROM post_item WHERE item_index = ANY(@ids) AND take_at IS NULL"),
        (ItemHolderPlaces.Gift, "SELECT COUNT(*) FROM gift_item WHERE item_index = ANY(@ids) AND take_date IS NULL"),
        (ItemHolderPlaces.Couple, "SELECT COUNT(*) FROM couple WHERE ring_item_index = ANY(@ids) OR dress_item_index = ANY(@ids)"),
        (ItemHolderPlaces.CashShop, "SELECT COUNT(*) FROM shop_goods_item WHERE item_index = ANY(@ids)"),
    ];

    private readonly NpgsqlDataSource _dataSource;

    public PostgresItemHolderStore(NpgsqlDataSource dataSource)
    {
        _dataSource = dataSource ?? throw new ArgumentNullException(nameof(dataSource));
    }

    public IReadOnlyList<ItemHolderCount> CountHolders(IReadOnlyCollection<int> itemIds)
    {
        ArgumentNullException.ThrowIfNull(itemIds);
        if (itemIds.Count == 0) return [];
        var ids = itemIds.ToArray();
        using var conn = _dataSource.OpenConnectionForActiveSchema();
        var result = new List<ItemHolderCount>(Queries.Length);
        foreach (var (place, sql) in Queries)
        {
            using var cmd = new NpgsqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("ids", ids);
            result.Add(new ItemHolderCount(place, Convert.ToInt32(cmd.ExecuteScalar() ?? 0, System.Globalization.CultureInfo.InvariantCulture)));
        }

        return result;
    }
}
