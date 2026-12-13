using Npgsql;

namespace tPoseidon.Core.Data.Postgres;

public sealed class PostgresTimeCapsuleStore : ITimeCapsuleStore
{
    private const short SleepingAuthority = CharacterAuthorities.Sleeping;
    private const short ActiveAuthority = CharacterAuthorities.Normal;
    private const short GuildMemberState = 2;
    private const short GuildApplicantState = 1;
    private const string NoExpiry = "2020-01-01 00:00:00+00";

    private readonly NpgsqlDataSource _dataSource;
    private readonly PostgresCharStore _characters;

    public PostgresTimeCapsuleStore(NpgsqlDataSource dataSource)
    {
        _dataSource = dataSource ?? throw new ArgumentNullException(nameof(dataSource));
        _characters = new PostgresCharStore(dataSource);
    }

    public int CouponsRemaining(uint accountId)
    {
        using var conn = _dataSource.OpenConnectionForActiveSchema();
        using var cmd = new NpgsqlCommand(
            "SELECT COUNT(*) FROM tbl_sleep_coupon WHERE account_code = @account AND NOT coupon_used",
            conn);
        cmd.Parameters.AddWithValue("account", (long)accountId);
        return Convert.ToInt32(cmd.ExecuteScalar());
    }

    public IReadOnlyList<SleepingCharacter> ListSleeping(uint accountId)
    {
        using var conn = _dataSource.OpenConnectionForActiveSchema();
        using var cmd = new NpgsqlCommand(
            $"""
            SELECT c.character_id, {CharacterSql.Job}, s.char_name, c.level,
                   to_char(s.sleep_date, 'YYYY-MM-DD') || '(' || (CURRENT_DATE - s.sleep_date::date)::text || ')'
            FROM tbl_sleep_char s
            JOIN characters c ON c.character_id = s.char_uid
            WHERE s.wakeup_date IS NULL AND c.account_id = @account AND c.char_authority = @sleeping
            ORDER BY s.sleep_seq
            """,
            conn);
        cmd.Parameters.AddWithValue("account", (long)accountId);
        cmd.Parameters.AddWithValue("sleeping", SleepingAuthority);
        using var reader = cmd.ExecuteReader();
        var result = new List<SleepingCharacter>();
        while (reader.Read())
        {
            result.Add(new SleepingCharacter(
                unchecked((ulong)reader.GetInt64(0)),
                (ushort)Convert.ToInt32(reader.GetValue(1), System.Globalization.CultureInfo.InvariantCulture),
                reader.GetString(2),
                Convert.ToInt32(reader.GetValue(3), System.Globalization.CultureInfo.InvariantCulture),
                reader.GetString(4)));
        }
        return result;
    }

    public int Sleep(uint accountId, ulong characterId)
    {
        using var conn = _dataSource.OpenConnectionForActiveSchema();
        using var tx = conn.BeginTransaction();
        string name = string.Empty;
        short guildState = 0;
        var found = false;
        using (var select = new NpgsqlCommand(
            "SELECT name, guild_state FROM characters WHERE character_id = @char AND account_id = @account AND char_authority <> @sleeping FOR UPDATE",
            conn, tx))
        {
            select.Parameters.AddWithValue("char", unchecked((long)characterId));
            select.Parameters.AddWithValue("account", (long)accountId);
            select.Parameters.AddWithValue("sleeping", SleepingAuthority);
            using var reader = select.ExecuteReader();
            if (reader.Read())
            {
                found = true;
                name = reader.GetString(0);
                guildState = reader.GetInt16(1);
            }
        }
        if (!found)
        {
            return Fail(tx, TimeCapsuleCodes.NotFound);
        }
        if (guildState == GuildMemberState)
        {
            return Fail(tx, TimeCapsuleCodes.GuildMember);
        }
        using (var duty = new NpgsqlCommand("SELECT 1 FROM unique_char_duty_info WHERE char_uid = @char", conn, tx))
        {
            duty.Parameters.AddWithValue("char", unchecked((long)characterId));
            if (duty.ExecuteScalar() is not null)
            {
                return Fail(tx, TimeCapsuleCodes.UniqueItem);
            }
        }
        if (guildState == GuildApplicantState)
        {
            using var standby = new NpgsqlCommand(
                "DELETE FROM guild_member_standby WHERE char_uid = @char AND standby_state IN (0, 2)", conn, tx);
            standby.Parameters.AddWithValue("char", unchecked((long)characterId));
            standby.ExecuteNonQuery();
        }
        long couponCode;
        using (var coupon = new NpgsqlCommand(
            """
            UPDATE tbl_sleep_coupon
            SET coupon_used = TRUE, sleep_world = @world, used_date = NOW()
            WHERE coupon_code = (
                SELECT coupon_code FROM tbl_sleep_coupon
                WHERE account_code = @account AND NOT coupon_used
                ORDER BY coupon_code LIMIT 1 FOR UPDATE SKIP LOCKED)
            RETURNING coupon_code
            """,
            conn, tx))
        {
            coupon.Parameters.AddWithValue("account", (long)accountId);
            coupon.Parameters.AddWithValue("world", TimeCapsuleCodes.WorldIndex);
            if (coupon.ExecuteScalar() is not long used)
            {
                return Fail(tx, TimeCapsuleCodes.CouponFailed);
            }
            couponCode = used;
        }
        foreach (var sql in new[]
        {
            "DELETE FROM friend_info WHERE owner_character_id = @char OR friend_character_id = @char",
            "DELETE FROM friend_sms WHERE sender_character_id = @char",
            "UPDATE characters SET char_authority = @sleeping WHERE character_id = @char",
        })
        {
            using var cleanup = new NpgsqlCommand(sql, conn, tx);
            cleanup.Parameters.AddWithValue("char", unchecked((long)characterId));
            cleanup.Parameters.AddWithValue("sleeping", SleepingAuthority);
            cleanup.ExecuteNonQuery();
        }
        using (var insert = new NpgsqlCommand(
            """
            INSERT INTO tbl_sleep_char (char_uid, char_name, coupon_code, sleep_date)
            VALUES (@char, @name, @coupon, date_trunc('minute', NOW() + INTERVAL '30 seconds'))
            """,
            conn, tx))
        {
            insert.Parameters.AddWithValue("char", unchecked((long)characterId));
            insert.Parameters.AddWithValue("name", name);
            insert.Parameters.AddWithValue("coupon", couponCode);
            try
            {
                insert.ExecuteNonQuery();
            }
            catch (PostgresException)
            {
                return Fail(tx, TimeCapsuleCodes.InsertFailed);
            }
        }
        tx.Commit();
        return 0;
    }

    public WakeupOutcome Wake(uint accountId, ulong characterId, string name, byte slot)
    {
        ArgumentNullException.ThrowIfNull(name);
        using var conn = _dataSource.OpenConnectionForActiveSchema();
        using var tx = conn.BeginTransaction();
        using (var lockCmd = new NpgsqlCommand("SELECT pg_advisory_xact_lock(hashtext('characters.name'))", conn, tx))
        {
            lockCmd.ExecuteNonQuery();
        }
        DateTimeOffset sleepDate;
        using (var sleep = new NpgsqlCommand(
            """
            SELECT s.sleep_date FROM tbl_sleep_char s
            JOIN characters c ON c.character_id = s.char_uid
            WHERE s.char_uid = @char AND s.wakeup_date IS NULL AND c.account_id = @account AND c.char_authority = @sleeping
            FOR UPDATE OF s
            """,
            conn, tx))
        {
            sleep.Parameters.AddWithValue("char", unchecked((long)characterId));
            sleep.Parameters.AddWithValue("account", (long)accountId);
            sleep.Parameters.AddWithValue("sleeping", SleepingAuthority);
            if (sleep.ExecuteScalar() is not DateTime stored)
            {
                return Refuse(tx, TimeCapsuleCodes.SleepNotFound);
            }
            sleepDate = new DateTimeOffset(DateTime.SpecifyKind(stored, DateTimeKind.Utc));
        }
        using (var taken = new NpgsqlCommand(
            "SELECT 1 FROM characters WHERE lower(name) = lower(@name) AND character_id <> @char LIMIT 1", conn, tx))
        {
            taken.Parameters.AddWithValue("name", name);
            taken.Parameters.AddWithValue("char", unchecked((long)characterId));
            if (taken.ExecuteScalar() is not null)
            {
                return Refuse(tx, TimeCapsuleCodes.NameTaken);
            }
        }
        var forbidden = new List<string>();
        using (var words = new NpgsqlCommand("SELECT word FROM forbidden_name", conn, tx))
        using (var reader = words.ExecuteReader())
        {
            while (reader.Read()) forbidden.Add(reader.GetString(0));
        }
        if (name.Length == 0
            || tPoseidon.Core.Common.ClientText.Encoding.GetByteCount(name) > TimeCapsuleCodes.MaxNameBytes
            || !CharacterNameValidity.IsValidChecked(name, forbidden))
        {
            return Refuse(tx, TimeCapsuleCodes.NameInvalid);
        }
        using (var occupied = new NpgsqlCommand(
            "SELECT 1 FROM characters WHERE account_id = @account AND slot = @slot AND character_id <> @char AND char_authority <> @sleeping LIMIT 1",
            conn, tx))
        {
            occupied.Parameters.AddWithValue("account", (long)accountId);
            occupied.Parameters.AddWithValue("slot", (short)slot);
            occupied.Parameters.AddWithValue("char", unchecked((long)characterId));
            occupied.Parameters.AddWithValue("sleeping", SleepingAuthority);
            if (occupied.ExecuteScalar() is not null)
            {
                return Refuse(tx, TimeCapsuleCodes.SlotTaken);
            }
        }
        using (var wake = new NpgsqlCommand(
            "UPDATE characters SET char_authority = @active, slot = @slot, name = @name WHERE character_id = @char",
            conn, tx))
        {
            wake.Parameters.AddWithValue("active", ActiveAuthority);
            wake.Parameters.AddWithValue("slot", (short)slot);
            wake.Parameters.AddWithValue("name", name);
            wake.Parameters.AddWithValue("char", unchecked((long)characterId));
            if (wake.ExecuteNonQuery() == 0)
            {
                return Refuse(tx, TimeCapsuleCodes.UpdateFailed);
            }
        }
        using (var close = new NpgsqlCommand(
            "UPDATE tbl_sleep_char SET wakeup_date = date_trunc('minute', NOW() + INTERVAL '30 seconds'), wakeup_slot = @slot WHERE char_uid = @char AND wakeup_date IS NULL",
            conn, tx))
        {
            close.Parameters.AddWithValue("slot", (short)slot);
            close.Parameters.AddWithValue("char", unchecked((long)characterId));
            if (close.ExecuteNonQuery() == 0)
            {
                return Refuse(tx, TimeCapsuleCodes.UpdateFailed);
            }
        }
        using (var shift = new NpgsqlCommand(
            $"""
            UPDATE items i
            SET item_breaked = date_trunc('minute', NOW() + INTERVAL '30 seconds') + (i.item_breaked - @sleep)
            FROM item_char ic
            WHERE ic.item_uid = i.item_uid AND ic.char_uid = @char
              AND i.item_breaked <> TIMESTAMPTZ '{NoExpiry}' AND i.item_breaked >= @sleep
            """,
            conn, tx))
        {
            shift.Parameters.AddWithValue("sleep", sleepDate);
            shift.Parameters.AddWithValue("char", unchecked((long)characterId));
            shift.ExecuteNonQuery();
        }
        tx.Commit();
        var character = _characters.GetCharacterById(characterId);
        return character is null ? new WakeupOutcome(TimeCapsuleCodes.UpdateFailed, null) : new WakeupOutcome(0, character);
    }

    private static int Fail(NpgsqlTransaction tx, int code)
    {
        tx.Rollback();
        return code;
    }

    private static WakeupOutcome Refuse(NpgsqlTransaction tx, int code)
    {
        tx.Rollback();
        return new WakeupOutcome(code, null);
    }
}
