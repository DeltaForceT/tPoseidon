using Npgsql;

namespace tPoseidon.Core.Data.Postgres;

public sealed class PostgresCouponStore : ICouponStore
{
    private readonly NpgsqlDataSource _dataSource;

    public PostgresCouponStore(NpgsqlDataSource dataSource)
    {
        _dataSource = dataSource ?? throw new ArgumentNullException(nameof(dataSource));
    }

    public CouponKind? KindOf(int itemIndex)
    {
        using var conn = _dataSource.OpenConnectionForActiveSchema();
        return KindOf(conn, null, itemIndex);
    }

    public int Unused(uint accountId, CouponKind kind)
    {
        using var conn = _dataSource.OpenConnectionForActiveSchema();
        using var cmd = new NpgsqlCommand($"SELECT COUNT(*) FROM {TableOf(kind)} WHERE account_code = @account AND NOT coupon_used", conn);
        cmd.Parameters.AddWithValue("account", (long)accountId);
        return Convert.ToInt32(cmd.ExecuteScalar());
    }

    public void Grant(uint accountId, CouponKind kind, int count, long sellCode)
    {
        using var conn = _dataSource.OpenConnectionForActiveSchema();
        using var tx = conn.BeginTransaction();
        Insert(conn, tx, accountId, kind, count, sellCode);
        tx.Commit();
    }

    public int Take(uint accountId, CouponKind kind, int count)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(count, 1);
        using var conn = _dataSource.OpenConnectionForActiveSchema();
        using var cmd = new NpgsqlCommand(
            $"DELETE FROM {TableOf(kind)} WHERE ctid IN (SELECT ctid FROM {TableOf(kind)} WHERE account_code = @account AND NOT coupon_used LIMIT @count)",
            conn);
        cmd.Parameters.AddWithValue("account", (long)accountId);
        cmd.Parameters.AddWithValue("count", count);
        return cmd.ExecuteNonQuery();
    }

    internal static CouponKind? KindOf(NpgsqlConnection conn, NpgsqlTransaction? tx, int itemIndex)
    {
        using var cmd = new NpgsqlCommand("SELECT item_type FROM coupon_item_index WHERE item_index = @item", conn, tx);
        cmd.Parameters.AddWithValue("item", itemIndex);
        return cmd.ExecuteScalar() is short type ? (CouponKind)type : null;
    }

    internal static void Insert(NpgsqlConnection conn, NpgsqlTransaction tx, uint accountId, CouponKind kind, int count, long sellCode)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(count, 1);

        using var cmd = new NpgsqlCommand(
            $"INSERT INTO {TableOf(kind)} (account_code, sell_code) SELECT @account, @sell FROM generate_series(1, @count)",
            conn,
            tx);
        cmd.Parameters.AddWithValue("account", (long)accountId);
        cmd.Parameters.AddWithValue("sell", sellCode);
        cmd.Parameters.AddWithValue("count", count);
        cmd.ExecuteNonQuery();
    }

    private static string TableOf(CouponKind kind) => kind switch
    {
        CouponKind.TimeCapsule => "tbl_sleep_coupon",
        CouponKind.Slot => "tbl_slot_coupon",
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };
}
