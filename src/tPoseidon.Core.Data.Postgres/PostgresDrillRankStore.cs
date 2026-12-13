using Npgsql;

namespace tPoseidon.Core.Data.Postgres;

public sealed class PostgresDrillRankStore : IDrillRankStore
{
    private readonly NpgsqlDataSource _dataSource;

    public PostgresDrillRankStore(NpgsqlDataSource dataSource)
    {
        _dataSource = dataSource ?? throw new ArgumentNullException(nameof(dataSource));
    }

    public void Report(ulong characterId, int depthSum, int finds, DateTimeOffset at)
    {
        using var conn = _dataSource.OpenConnectionForActiveSchema();
        using var command = new NpgsqlCommand(
            "INSERT INTO char_drill_digup_rank (char_uid, depth_sum, find_count, reported_at) VALUES (@c, @d, @f, @t)", conn);
        command.Parameters.AddWithValue("c", unchecked((long)characterId));
        command.Parameters.AddWithValue("d", depthSum);
        command.Parameters.AddWithValue("f", finds);
        command.Parameters.AddWithValue("t", at);
        command.ExecuteNonQuery();
    }
}
