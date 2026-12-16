using Npgsql;

namespace tPoseidon.Core.Data.Postgres;

public sealed class PostgresSlotCouponStore : ISlotCouponStore
{
    private readonly NpgsqlDataSource _dataSource;

    public PostgresSlotCouponStore(NpgsqlDataSource dataSource)
    {
        _dataSource = dataSource ?? throw new ArgumentNullException(nameof(dataSource));
    }

    public int Unused(uint accountId) => Count(accountId, used: false);

    public int Used(uint accountId) => Count(accountId, used: true);

    public bool Consume(uint accountId)
    {
        using var conn = _dataSource.OpenConnectionForActiveSchema();
        using var cmd = new NpgsqlCommand(
            """
            UPDATE tbl_slot_coupon SET coupon_used = TRUE, used_date = NOW()
            WHERE coupon_code = (
                SELECT coupon_code FROM tbl_slot_coupon
                WHERE account_code = @account AND NOT coupon_used
                ORDER BY coupon_code LIMIT 1 FOR UPDATE SKIP LOCKED)
            """,
            conn);
        cmd.Parameters.AddWithValue("account", (long)accountId);
        return cmd.ExecuteNonQuery() == 1;
    }

    private int Count(uint accountId, bool used)
    {
        using var conn = _dataSource.OpenConnectionForActiveSchema();
        using var cmd = new NpgsqlCommand(
            "SELECT COUNT(*) FROM tbl_slot_coupon WHERE account_code = @account AND coupon_used = @used",
            conn);
        cmd.Parameters.AddWithValue("account", (long)accountId);
        cmd.Parameters.AddWithValue("used", used);
        return Convert.ToInt32(cmd.ExecuteScalar());
    }
}
