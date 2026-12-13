using Npgsql;

namespace tPoseidon.Core.Data.Postgres;

public sealed class PostgresEventNoticeStore : IEventNoticeStore
{
    private readonly NpgsqlDataSource _dataSource;

    public PostgresEventNoticeStore(NpgsqlDataSource dataSource)
    {
        _dataSource = dataSource ?? throw new ArgumentNullException(nameof(dataSource));
    }

    public EventNotice? Latest()
    {
        using var conn = _dataSource.OpenConnectionForActiveSchema();
        using var cmd = new NpgsqlCommand(
            "SELECT version, url, is_visible, updated_date FROM tbl_event_notice ORDER BY version DESC LIMIT 1",
            conn);
        using var reader = cmd.ExecuteReader();
        if (!reader.Read()) return null;
        return new EventNotice(
            (ushort)reader.GetInt16(0),
            reader.GetString(1),
            reader.GetBoolean(2),
            reader.GetFieldValue<DateTimeOffset>(3));
    }
}
