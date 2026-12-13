using Npgsql;

namespace tPoseidon.Core.Data.Postgres;

public sealed class PostgresCharHackStore : ICharHackStore
{
    private readonly NpgsqlDataSource _dataSource;

    public PostgresCharHackStore(NpgsqlDataSource dataSource)
    {
        _dataSource = dataSource ?? throw new ArgumentNullException(nameof(dataSource));
    }

    public int Update(ulong characterId, byte hackIndex)
    {
        if (hackIndex >= CutReasons.Limit)
        {
            return CutReasons.UpdateFailed;
        }
        using var conn = _dataSource.OpenConnectionForActiveSchema();
        if (hackIndex == CutReasons.Cleared)
        {
            using var delete = new NpgsqlCommand("DELETE FROM char_hack_info WHERE char_uid = @char_uid", conn);
            delete.Parameters.AddWithValue("char_uid", unchecked((long)characterId));
            delete.ExecuteNonQuery();
            return 0;
        }
        using var upsert = new NpgsqlCommand(
            """
            INSERT INTO char_hack_info (char_uid, hack_index, hack_created)
            VALUES (@char_uid, @hack_index, NOW())
            ON CONFLICT (char_uid) DO UPDATE SET hack_index = EXCLUDED.hack_index, hack_created = EXCLUDED.hack_created
            """,
            conn);
        upsert.Parameters.AddWithValue("char_uid", unchecked((long)characterId));
        upsert.Parameters.AddWithValue("hack_index", (short)hackIndex);
        try
        {
            upsert.ExecuteNonQuery();
            return 0;
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.ForeignKeyViolation)
        {
            return CutReasons.UpdateFailed;
        }
    }

    public IReadOnlyDictionary<ulong, byte> HackIndexes(IEnumerable<ulong> characterIds)
    {
        ArgumentNullException.ThrowIfNull(characterIds);
        var ids = characterIds.Select(id => unchecked((long)id)).ToArray();
        var result = new Dictionary<ulong, byte>();
        if (ids.Length == 0) return result;
        using var conn = _dataSource.OpenConnectionForActiveSchema();
        using var cmd = new NpgsqlCommand("SELECT char_uid, hack_index FROM char_hack_info WHERE char_uid = ANY(@ids)", conn);
        cmd.Parameters.AddWithValue("ids", ids);
        using var reader = cmd.ExecuteReader();
        while (reader.Read()) result[unchecked((ulong)reader.GetInt64(0))] = (byte)reader.GetInt16(1);
        return result;
    }
}
