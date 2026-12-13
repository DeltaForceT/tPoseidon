using Npgsql;

namespace tPoseidon.Core.Data.Postgres;

public sealed class PostgresMyCampStore : IMyCampStore, ILevelMyCampGiftStore
{
    private readonly NpgsqlDataSource _dataSource;

    public PostgresMyCampStore(NpgsqlDataSource dataSource)
    {
        _dataSource = dataSource ?? throw new ArgumentNullException(nameof(dataSource));
    }

    public bool TryGrantStarterItems(uint accountId, IReadOnlyList<int> itemIndexes)
    {
        ArgumentNullException.ThrowIfNull(itemIndexes);
        using var conn = _dataSource.OpenConnectionForActiveSchema();
        using var tx = conn.BeginTransaction();
        using (var guard = new NpgsqlCommand(
            """
            INSERT INTO user_mycamp_log (account_id, initialized_at)
            VALUES (@account_id, NOW())
            ON CONFLICT (account_id) DO NOTHING
            """,
            conn,
            tx))
        {
            guard.Parameters.AddWithValue("account_id", (long)accountId);
            if (guard.ExecuteNonQuery() == 0) return false;
        }

        foreach (var itemIndex in itemIndexes)
        {
            using var insert = new NpgsqlCommand(
                """
                INSERT INTO mycamp_item (account_id, item_index, item_where, item_buy_date, sell_code)
                VALUES (@account_id, @item_index, @item_where, NOW(), @sell_code)
                """,
                conn,
                tx);
            insert.Parameters.AddWithValue("account_id", (long)accountId);
            insert.Parameters.AddWithValue("item_index", itemIndex);
            insert.Parameters.AddWithValue("item_where", (short)MyCampItemWhere.New);
            insert.Parameters.AddWithValue("sell_code", MyCampStarterSet.SellCode);
            insert.ExecuteNonQuery();
        }

        tx.Commit();
        return true;
    }

    public IReadOnlyList<int>? GrantLevelItems(ulong characterId, short level, IReadOnlyList<int> itemIndexes)
    {
        ArgumentNullException.ThrowIfNull(itemIndexes);
        using var conn = _dataSource.OpenConnectionForActiveSchema();
        using var tx = conn.BeginTransaction();
        long accountId;
        using (var owner = new NpgsqlCommand("SELECT account_id FROM characters WHERE character_id = @char_uid", conn, tx))
        {
            owner.Parameters.AddWithValue("char_uid", unchecked((long)characterId));
            if (owner.ExecuteScalar() is not long found) return null;
            accountId = found;
        }

        using (var guard = new NpgsqlCommand(
            """
            INSERT INTO char_level_mycamp_log (char_uid, char_level, given_at)
            VALUES (@char_uid, @char_level, NOW())
            ON CONFLICT (char_uid, char_level) DO NOTHING
            """,
            conn,
            tx))
        {
            guard.Parameters.AddWithValue("char_uid", unchecked((long)characterId));
            guard.Parameters.AddWithValue("char_level", level);
            if (guard.ExecuteNonQuery() == 0) return null;
        }

        if (itemIndexes.Count == 0) return null;
        foreach (var itemIndex in itemIndexes)
        {
            using var insert = new NpgsqlCommand(
                """
                INSERT INTO mycamp_item (account_id, item_index, item_where, item_buy_date, sell_code)
                VALUES (@account_id, @item_index, @item_where, NOW(), @sell_code)
                """,
                conn,
                tx);
            insert.Parameters.AddWithValue("account_id", accountId);
            insert.Parameters.AddWithValue("item_index", itemIndex);
            insert.Parameters.AddWithValue("item_where", (short)MyCampItemWhere.New);
            insert.Parameters.AddWithValue("sell_code", MyCampStarterSet.SellCode);
            insert.ExecuteNonQuery();
        }

        tx.Commit();
        return itemIndexes.Distinct().ToList();
    }

    public MyCampSlot CreateSlotForCharacter(ulong characterId, string slotName = "")
    {
        ArgumentNullException.ThrowIfNull(slotName);
        using var conn = _dataSource.OpenConnectionForActiveSchema();
        using var cmd = new NpgsqlCommand(
            """
            INSERT INTO mycamp_slot (char_uid, slot_name, slot_uptodate)
            VALUES (@char_uid, @slot_name, NOW())
            RETURNING slot_code, slot_uptodate
            """,
            conn);
        cmd.Parameters.AddWithValue("char_uid", unchecked((long)characterId));
        cmd.Parameters.AddWithValue("slot_name", slotName);
        using var reader = cmd.ExecuteReader();
        reader.Read();
        return new MyCampSlot
        {
            SlotCode = unchecked((ulong)reader.GetInt64(0)),
            CharacterId = characterId,
            SlotName = slotName,
            SlotUpToDate = new DateTimeOffset(reader.GetDateTime(1), TimeSpan.Zero),
        };
    }

    public MyCampSlot? FindSlot(ulong slotCode)
    {
        using var conn = _dataSource.OpenConnectionForActiveSchema();
        using var cmd = new NpgsqlCommand(
            "SELECT slot_code, char_uid, slot_name, slot_uptodate FROM mycamp_slot WHERE slot_code = @slot_code",
            conn);
        cmd.Parameters.AddWithValue("slot_code", unchecked((long)slotCode));
        using var reader = cmd.ExecuteReader();
        return reader.Read() ? ReadSlot(reader) : null;
    }

    public IReadOnlyList<MyCampSlot> GetSlotsForCharacter(ulong characterId)
    {
        using var conn = _dataSource.OpenConnectionForActiveSchema();
        using var cmd = new NpgsqlCommand(
            "SELECT slot_code, char_uid, slot_name, slot_uptodate FROM mycamp_slot WHERE char_uid = @char_uid ORDER BY slot_code",
            conn);
        cmd.Parameters.AddWithValue("char_uid", unchecked((long)characterId));
        using var reader = cmd.ExecuteReader();
        var result = new List<MyCampSlot>();
        while (reader.Read()) result.Add(ReadSlot(reader));
        return result;
    }

    public bool UpdateSlotName(ulong slotCode, string slotName)
    {
        ArgumentNullException.ThrowIfNull(slotName);
        using var conn = _dataSource.OpenConnectionForActiveSchema();
        using var cmd = new NpgsqlCommand(
            "UPDATE mycamp_slot SET slot_name = @slot_name, slot_uptodate = NOW() WHERE slot_code = @slot_code",
            conn);
        cmd.Parameters.AddWithValue("slot_code", unchecked((long)slotCode));
        cmd.Parameters.AddWithValue("slot_name", slotName);
        return cmd.ExecuteNonQuery() == 1;
    }

    public bool DeleteSlot(ulong slotCode)
    {
        using var conn = _dataSource.OpenConnectionForActiveSchema();
        using var cmd = new NpgsqlCommand(
            "DELETE FROM mycamp_slot WHERE slot_code = @slot_code",
            conn);
        cmd.Parameters.AddWithValue("slot_code", unchecked((long)slotCode));
        return cmd.ExecuteNonQuery() == 1;
    }

    public MyCampItem AddItemForAccount(uint accountId, int itemIndex, byte itemWhere = MyCampItemWhere.New)
    {
        using var conn = _dataSource.OpenConnectionForActiveSchema();
        using var cmd = new NpgsqlCommand(
            """
            INSERT INTO mycamp_item (account_id, item_index, item_where, item_buy_date)
            VALUES (@account_id, @item_index, @item_where, NOW())
            RETURNING item_uid, item_buy_date
            """,
            conn);
        cmd.Parameters.AddWithValue("account_id", (long)accountId);
        cmd.Parameters.AddWithValue("item_index", itemIndex);
        cmd.Parameters.AddWithValue("item_where", (short)itemWhere);
        using var reader = cmd.ExecuteReader();
        reader.Read();
        return new MyCampItem
        {
            ItemUid = unchecked((ulong)reader.GetInt64(0)),
            AccountId = accountId,
            ItemIndex = itemIndex,
            ItemWhere = itemWhere,
            ItemBuyDate = new DateTimeOffset(reader.GetDateTime(1), TimeSpan.Zero),
            ItemUseDate = null,
            ItemUseTime = 0,
            ItemFlag = 0,
            SellCode = 0,
            SellType = 0,
        };
    }

    public int AddItemsForAccount(uint accountId, IReadOnlyList<int> itemIndexes, byte itemWhere = MyCampItemWhere.New)
    {
        ArgumentNullException.ThrowIfNull(itemIndexes);
        if (itemIndexes.Count == 0)
        {
            return 0;
        }

        using var conn = _dataSource.OpenConnectionForActiveSchema();
        using var cmd = new NpgsqlCommand(
            """
            INSERT INTO mycamp_item (account_id, item_index, item_where, item_buy_date)
            SELECT @account_id, index, @item_where, NOW()
              FROM unnest(@item_indexes) AS index
            """,
            conn);
        cmd.Parameters.AddWithValue("account_id", (long)accountId);
        cmd.Parameters.AddWithValue("item_where", (short)itemWhere);
        cmd.Parameters.AddWithValue("item_indexes", itemIndexes.ToArray());
        return cmd.ExecuteNonQuery();
    }

    internal static void InsertPurchased(NpgsqlConnection conn, NpgsqlTransaction tx, uint accountId, MyCampPurchaseRow row)
    {
        using var cmd = new NpgsqlCommand(
            """
            INSERT INTO mycamp_item (account_id, item_index, item_where, item_buy_date, item_use_time, item_flag, sell_code, sell_type)
            VALUES (@account_id, @item_index, @item_where, NOW(), @use_time, @flag, @sell_code, @sell_type)
            """,
            conn,
            tx);
        cmd.Parameters.AddWithValue("account_id", (long)accountId);
        cmd.Parameters.AddWithValue("item_index", row.ItemIndex);
        cmd.Parameters.AddWithValue("item_where", (short)MyCampItemWhere.New);
        cmd.Parameters.AddWithValue("use_time", row.UseHours);
        cmd.Parameters.AddWithValue("flag", (short)row.Flag);
        cmd.Parameters.AddWithValue("sell_code", (long)row.SellCode);
        cmd.Parameters.AddWithValue("sell_type", (short)row.SellType);
        cmd.ExecuteNonQuery();
    }

    public MyCampItem? FindItem(ulong itemUid)
    {
        using var conn = _dataSource.OpenConnectionForActiveSchema();
        using var cmd = new NpgsqlCommand(
            ItemSelectColumns + " WHERE item_uid = @item_uid",
            conn);
        cmd.Parameters.AddWithValue("item_uid", unchecked((long)itemUid));
        using var reader = cmd.ExecuteReader();
        return reader.Read() ? ReadItem(reader) : null;
    }

    public IReadOnlyList<MyCampItem> GetItemsForAccount(uint accountId)
    {
        using var conn = _dataSource.OpenConnectionForActiveSchema();
        using var cmd = new NpgsqlCommand(
            ItemSelectColumns + " WHERE account_id = @account_id ORDER BY item_uid",
            conn);
        cmd.Parameters.AddWithValue("account_id", (long)accountId);
        using var reader = cmd.ExecuteReader();
        var result = new List<MyCampItem>();
        while (reader.Read()) result.Add(ReadItem(reader));
        return result;
    }

    public IReadOnlyList<MyCampItem> GetItemsForAccountByWhere(uint accountId, byte itemWhere)
    {
        using var conn = _dataSource.OpenConnectionForActiveSchema();
        using var cmd = new NpgsqlCommand(
            ItemSelectColumns + " WHERE account_id = @account_id AND item_where = @item_where ORDER BY item_uid",
            conn);
        cmd.Parameters.AddWithValue("account_id", (long)accountId);
        cmd.Parameters.AddWithValue("item_where", (short)itemWhere);
        using var reader = cmd.ExecuteReader();
        var result = new List<MyCampItem>();
        while (reader.Read()) result.Add(ReadItem(reader));
        return result;
    }

    public MyCampItem? GetLatestBuyItem(uint accountId)
    {
        using var conn = _dataSource.OpenConnectionForActiveSchema();
        using var cmd = new NpgsqlCommand(
            ItemSelectColumns + " WHERE account_id = @account_id ORDER BY item_buy_date DESC LIMIT 1",
            conn);
        cmd.Parameters.AddWithValue("account_id", (long)accountId);
        using var reader = cmd.ExecuteReader();
        return reader.Read() ? ReadItem(reader) : null;
    }

    public MyCampMove? MoveNewToInventory(ulong itemUid)
    {
        using var conn = _dataSource.OpenConnectionForActiveSchema();
        using var cmd = new NpgsqlCommand(
            """
            UPDATE mycamp_item
               SET item_where = @inventory, item_use_date = NOW()
             WHERE item_uid = @item_uid
            RETURNING item_use_date, item_use_time, item_flag
            """,
            conn);
        cmd.Parameters.AddWithValue("inventory", (short)MyCampItemWhere.Inventory);
        cmd.Parameters.AddWithValue("item_uid", unchecked((long)itemUid));
        using var reader = cmd.ExecuteReader();
        if (!reader.Read()) return null;
        var useDate = SmallDateTime.Round(new DateTimeOffset(reader.GetDateTime(0), TimeSpan.Zero));
        var timed = reader.GetInt16(2) == ChargedItemRules.TimedFlag;
        return new MyCampMove(useDate, timed ? SmallDateTime.Round(useDate + TimeSpan.FromHours(reader.GetInt16(1))) : null);
    }

    public DateTimeOffset ReadClock()
    {
        using var conn = _dataSource.OpenConnectionForActiveSchema();
        using var cmd = new NpgsqlCommand("SELECT NOW()", conn);
        return SmallDateTime.Round(new DateTimeOffset((DateTime)cmd.ExecuteScalar()!, TimeSpan.Zero));
    }

    public IReadOnlyList<MyCampItem> GetItemsBoughtSince(uint accountId, DateTimeOffset popupTime)
    {
        using var conn = _dataSource.OpenConnectionForActiveSchema();
        using var cmd = new NpgsqlCommand(
            ItemSelectColumns +
            """
             WHERE account_id = @account_id
               AND item_where = @new
               AND sell_type = 0
               AND date_trunc('minute', item_buy_date + interval '29.999 seconds') >= @popup_time
             ORDER BY item_uid
            """,
            conn);
        cmd.Parameters.AddWithValue("account_id", (long)accountId);
        cmd.Parameters.AddWithValue("new", (short)MyCampItemWhere.New);
        cmd.Parameters.AddWithValue("popup_time", popupTime.UtcDateTime);
        using var reader = cmd.ExecuteReader();
        var result = new List<MyCampItem>();
        while (reader.Read()) result.Add(ReadItem(reader));
        return result;
    }

    public bool MoveItemToInventory(ulong itemUid) => MoveItemTo(itemUid, MyCampItemWhere.Inventory);

    public bool MoveItemTo(ulong itemUid, byte itemWhere)
    {
        using var conn = _dataSource.OpenConnectionForActiveSchema();
        using var cmd = new NpgsqlCommand(
            "UPDATE mycamp_item SET item_where = @item_where WHERE item_uid = @item_uid",
            conn);
        cmd.Parameters.AddWithValue("item_uid", unchecked((long)itemUid));
        cmd.Parameters.AddWithValue("item_where", (short)itemWhere);
        return cmd.ExecuteNonQuery() == 1;
    }

    public bool DeleteItem(ulong itemUid)
    {
        using var conn = _dataSource.OpenConnectionForActiveSchema();
        using var cmd = new NpgsqlCommand(
            "DELETE FROM mycamp_item WHERE item_uid = @item_uid",
            conn);
        cmd.Parameters.AddWithValue("item_uid", unchecked((long)itemUid));
        return cmd.ExecuteNonQuery() == 1;
    }

    public int BulkDeleteItems(IEnumerable<ulong> itemUids)
    {
        ArgumentNullException.ThrowIfNull(itemUids);
        var uids = itemUids.Select(u => unchecked((long)u)).ToArray();
        if (uids.Length == 0) return 0;
        using var conn = _dataSource.OpenConnectionForActiveSchema();
        using var cmd = new NpgsqlCommand(
            "DELETE FROM mycamp_item WHERE item_uid = ANY(@item_uids)",
            conn);
        cmd.Parameters.AddWithValue("item_uids", uids);
        return cmd.ExecuteNonQuery();
    }

    public MyCampDeco InsertDeco(ulong slotCode, ulong itemUid, short x, short y, byte z, byte direction, ulong parentsUid = 0)
    {
        using var conn = _dataSource.OpenConnectionForActiveSchema();
        using var tx = conn.BeginTransaction();

        using (var insertCmd = new NpgsqlCommand(
            """
            INSERT INTO mycamp_deco (slot_code, item_uid, deco_x, deco_y, deco_z, deco_direction, parents_uid)
            VALUES (@slot_code, @item_uid, @deco_x, @deco_y, @deco_z, @deco_direction, @parents_uid)
            ON CONFLICT (slot_code, item_uid) DO UPDATE
                SET deco_x         = EXCLUDED.deco_x,
                    deco_y         = EXCLUDED.deco_y,
                    deco_z         = EXCLUDED.deco_z,
                    deco_direction = EXCLUDED.deco_direction,
                    parents_uid    = EXCLUDED.parents_uid
            """,
            conn, tx))
        {
            insertCmd.Parameters.AddWithValue("slot_code", unchecked((long)slotCode));
            insertCmd.Parameters.AddWithValue("item_uid", unchecked((long)itemUid));
            insertCmd.Parameters.AddWithValue("deco_x", x);
            insertCmd.Parameters.AddWithValue("deco_y", y);
            insertCmd.Parameters.AddWithValue("deco_z", (short)z);
            insertCmd.Parameters.AddWithValue("deco_direction", (short)direction);
            insertCmd.Parameters.AddWithValue("parents_uid", unchecked((long)parentsUid));
            insertCmd.ExecuteNonQuery();
        }

        using (var updCmd = new NpgsqlCommand(
            "UPDATE mycamp_item SET item_where = @inventory, item_use_date = NOW() WHERE item_uid = @item_uid AND item_where = @new",
            conn, tx))
        {
            updCmd.Parameters.AddWithValue("inventory", (short)MyCampItemWhere.Inventory);
            updCmd.Parameters.AddWithValue("new", (short)MyCampItemWhere.New);
            updCmd.Parameters.AddWithValue("item_uid", unchecked((long)itemUid));
            updCmd.ExecuteNonQuery();
        }

        tx.Commit();

        return new MyCampDeco
        {
            SlotCode = slotCode,
            ItemUid = itemUid,
            DecoX = x,
            DecoY = y,
            DecoZ = z,
            DecoDirection = direction,
            ParentsUid = parentsUid,
        };
    }

    public IReadOnlyList<MyCampDeco> GetDecoForSlot(ulong slotCode)
    {
        using var conn = _dataSource.OpenConnectionForActiveSchema();
        using var cmd = new NpgsqlCommand(
            """
            SELECT slot_code, item_uid, deco_x, deco_y, deco_z, deco_direction, parents_uid
            FROM mycamp_deco
            WHERE slot_code = @slot_code
            ORDER BY item_uid
            """,
            conn);
        cmd.Parameters.AddWithValue("slot_code", unchecked((long)slotCode));
        using var reader = cmd.ExecuteReader();
        var result = new List<MyCampDeco>();
        while (reader.Read()) result.Add(ReadDeco(reader));
        return result;
    }

    public IReadOnlySet<ulong> GetPlacedItemUidsForAccount(uint accountId)
    {
        using var conn = _dataSource.OpenConnectionForActiveSchema();
        using var cmd = new NpgsqlCommand(
            "SELECT d.item_uid FROM mycamp_deco d JOIN mycamp_item i ON i.item_uid = d.item_uid WHERE i.account_id = @account",
            conn);
        cmd.Parameters.AddWithValue("account", (long)accountId);
        using var reader = cmd.ExecuteReader();
        var placed = new HashSet<ulong>();
        while (reader.Read()) placed.Add(unchecked((ulong)reader.GetInt64(0)));
        return placed;
    }

    public void ReplaceDeco(ulong slotCode, IReadOnlyList<MyCampDeco> placed)
    {
        ArgumentNullException.ThrowIfNull(placed);
        using var conn = _dataSource.OpenConnectionForActiveSchema();
        using var tx = conn.BeginTransaction();
        using (var delCmd = new NpgsqlCommand("DELETE FROM mycamp_deco WHERE slot_code = @slot_code", conn, tx))
        {
            delCmd.Parameters.AddWithValue("slot_code", unchecked((long)slotCode));
            delCmd.ExecuteNonQuery();
        }
        foreach (var deco in placed)
        {
            using (var insertCmd = new NpgsqlCommand(
                """
                INSERT INTO mycamp_deco (slot_code, item_uid, deco_x, deco_y, deco_z, deco_direction, parents_uid)
                VALUES (@slot_code, @item_uid, @deco_x, @deco_y, @deco_z, @deco_direction, @parents_uid)
                """,
                conn, tx))
            {
                insertCmd.Parameters.AddWithValue("slot_code", unchecked((long)slotCode));
                insertCmd.Parameters.AddWithValue("item_uid", unchecked((long)deco.ItemUid));
                insertCmd.Parameters.AddWithValue("deco_x", deco.DecoX);
                insertCmd.Parameters.AddWithValue("deco_y", deco.DecoY);
                insertCmd.Parameters.AddWithValue("deco_z", (short)deco.DecoZ);
                insertCmd.Parameters.AddWithValue("deco_direction", (short)deco.DecoDirection);
                insertCmd.Parameters.AddWithValue("parents_uid", unchecked((long)deco.ParentsUid));
                insertCmd.ExecuteNonQuery();
            }
            using var updCmd = new NpgsqlCommand(
                "UPDATE mycamp_item SET item_where = @inventory, item_use_date = NOW() WHERE item_uid = @item_uid AND item_where = @new",
                conn, tx);
            updCmd.Parameters.AddWithValue("inventory", (short)MyCampItemWhere.Inventory);
            updCmd.Parameters.AddWithValue("new", (short)MyCampItemWhere.New);
            updCmd.Parameters.AddWithValue("item_uid", unchecked((long)deco.ItemUid));
            updCmd.ExecuteNonQuery();
        }
        tx.Commit();
    }

    public bool RemoveDeco(ulong slotCode, ulong itemUid)
    {
        using var conn = _dataSource.OpenConnectionForActiveSchema();
        using var tx = conn.BeginTransaction();

        int affected;
        using (var delCmd = new NpgsqlCommand(
            "DELETE FROM mycamp_deco WHERE slot_code = @slot_code AND item_uid = @item_uid",
            conn, tx))
        {
            delCmd.Parameters.AddWithValue("slot_code", unchecked((long)slotCode));
            delCmd.Parameters.AddWithValue("item_uid", unchecked((long)itemUid));
            affected = delCmd.ExecuteNonQuery();
        }

        if (affected == 1)
        {
            using var updCmd = new NpgsqlCommand(
                "UPDATE mycamp_item SET item_where = @inventory WHERE item_uid = @item_uid",
                conn, tx);
            updCmd.Parameters.AddWithValue("inventory", (short)MyCampItemWhere.Inventory);
            updCmd.Parameters.AddWithValue("item_uid", unchecked((long)itemUid));
            updCmd.ExecuteNonQuery();
        }

        tx.Commit();
        return affected == 1;
    }

    public int InitDecoForSlot(ulong slotCode)
    {
        using var conn = _dataSource.OpenConnectionForActiveSchema();
        using var cmd = new NpgsqlCommand(
            "DELETE FROM mycamp_deco WHERE slot_code = @slot_code",
            conn);
        cmd.Parameters.AddWithValue("slot_code", unchecked((long)slotCode));
        return cmd.ExecuteNonQuery();
    }

    public int MoveDecoToInventory(ulong slotCode)
    {
        using var conn = _dataSource.OpenConnectionForActiveSchema();
        using var tx = conn.BeginTransaction();

        long[] affectedUids;
        using (var selCmd = new NpgsqlCommand(
            "SELECT item_uid FROM mycamp_deco WHERE slot_code = @slot_code",
            conn, tx))
        {
            selCmd.Parameters.AddWithValue("slot_code", unchecked((long)slotCode));
            using var reader = selCmd.ExecuteReader();
            var list = new List<long>();
            while (reader.Read()) list.Add(reader.GetInt64(0));
            affectedUids = list.ToArray();
        }

        if (affectedUids.Length == 0)
        {
            tx.Commit();
            return 0;
        }

        using (var delCmd = new NpgsqlCommand(
            "DELETE FROM mycamp_deco WHERE slot_code = @slot_code",
            conn, tx))
        {
            delCmd.Parameters.AddWithValue("slot_code", unchecked((long)slotCode));
            delCmd.ExecuteNonQuery();
        }

        using (var updCmd = new NpgsqlCommand(
            "UPDATE mycamp_item SET item_where = @inventory WHERE item_uid = ANY(@uids)",
            conn, tx))
        {
            updCmd.Parameters.AddWithValue("inventory", (short)MyCampItemWhere.Inventory);
            updCmd.Parameters.AddWithValue("uids", affectedUids);
            updCmd.ExecuteNonQuery();
        }

        tx.Commit();
        return affectedUids.Length;
    }

    private const string ItemSelectColumns = """
        SELECT item_uid, account_id, item_index, item_where,
               item_buy_date, item_use_date, item_use_time,
               item_flag, sell_code, sell_type
        FROM mycamp_item
        """;

    private static MyCampSlot ReadSlot(NpgsqlDataReader reader) => new()
    {
        SlotCode = unchecked((ulong)reader.GetInt64(0)),
        CharacterId = unchecked((ulong)reader.GetInt64(1)),
        SlotName = reader.GetString(2),
        SlotUpToDate = new DateTimeOffset(reader.GetDateTime(3), TimeSpan.Zero),
    };

    private static MyCampItem ReadItem(NpgsqlDataReader reader) => new()
    {
        ItemUid = unchecked((ulong)reader.GetInt64(0)),
        AccountId = unchecked((uint)reader.GetInt64(1)),
        ItemIndex = reader.GetInt32(2),
        ItemWhere = (byte)reader.GetInt16(3),
        ItemBuyDate = new DateTimeOffset(reader.GetDateTime(4), TimeSpan.Zero),
        ItemUseDate = reader.IsDBNull(5) ? null : new DateTimeOffset(reader.GetDateTime(5), TimeSpan.Zero),
        ItemUseTime = reader.GetInt16(6),
        ItemFlag = (byte)reader.GetInt16(7),
        SellCode = reader.GetInt64(8),
        SellType = (byte)reader.GetInt16(9),
    };

    private static MyCampDeco ReadDeco(NpgsqlDataReader reader) => new()
    {
        SlotCode = unchecked((ulong)reader.GetInt64(0)),
        ItemUid = unchecked((ulong)reader.GetInt64(1)),
        DecoX = reader.GetInt16(2),
        DecoY = reader.GetInt16(3),
        DecoZ = (byte)reader.GetInt16(4),
        DecoDirection = (byte)reader.GetInt16(5),
        ParentsUid = unchecked((ulong)reader.GetInt64(6)),
    };
}
