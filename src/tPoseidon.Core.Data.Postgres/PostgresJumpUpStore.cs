using Npgsql;

namespace tPoseidon.Core.Data.Postgres;

public sealed class PostgresJumpUpStore : IJumpUpStore
{
    private readonly NpgsqlDataSource _dataSource;

    public PostgresJumpUpStore(NpgsqlDataSource dataSource)
    {
        _dataSource = dataSource ?? throw new ArgumentNullException(nameof(dataSource));
    }

    public JumpUpStatus? StatusOf(ulong characterId)
    {
        using var conn = _dataSource.OpenConnectionForActiveSchema();
        using var cmd = new NpgsqlCommand(
            """
            SELECT
                EXISTS (SELECT 1 FROM char_jump_up j WHERE j.account_id = c.account_id),
                (SELECT COALESCE(MAX(o.level), 0) FROM characters o WHERE o.account_id = c.account_id)
            FROM characters c
            WHERE c.character_id = @char_uid
            """,
            conn);
        cmd.Parameters.AddWithValue("char_uid", unchecked((long)characterId));
        using var reader = cmd.ExecuteReader();
        return reader.Read() ? new JumpUpStatus(reader.GetBoolean(0), reader.GetInt32(1)) : null;
    }

    public bool Record(ulong characterId, int levelBefore, int tmLevelBefore)
    {
        using var conn = _dataSource.OpenConnectionForActiveSchema();
        using var transaction = conn.BeginTransaction();
        long accountId;
        using (var owner = new NpgsqlCommand("SELECT account_id FROM characters WHERE character_id = @char_uid", conn, transaction))
        {
            owner.Parameters.AddWithValue("char_uid", unchecked((long)characterId));
            if (owner.ExecuteScalar() is not long found) return false;
            accountId = found;
        }
        using (var guard = new NpgsqlCommand("SELECT pg_advisory_xact_lock(@account_id)", conn, transaction))
        {
            guard.Parameters.AddWithValue("account_id", accountId);
            guard.ExecuteNonQuery();
        }
        using var insert = new NpgsqlCommand(
            """
            INSERT INTO char_jump_up (char_uid, account_id, level_before, tm_level_before)
            SELECT @char_uid, @account_id, @level_before, @tm_level_before
            WHERE NOT EXISTS (SELECT 1 FROM char_jump_up WHERE account_id = @account_id)
            """,
            conn, transaction);
        insert.Parameters.AddWithValue("char_uid", unchecked((long)characterId));
        insert.Parameters.AddWithValue("account_id", accountId);
        insert.Parameters.AddWithValue("level_before", levelBefore);
        insert.Parameters.AddWithValue("tm_level_before", tmLevelBefore);
        var inserted = insert.ExecuteNonQuery() == 1;
        transaction.Commit();
        return inserted;
    }
}
