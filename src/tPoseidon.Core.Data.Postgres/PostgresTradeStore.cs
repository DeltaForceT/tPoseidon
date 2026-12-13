using Npgsql;

namespace tPoseidon.Core.Data.Postgres;

public sealed class PostgresTradeStore : ITradeStore
{
    private readonly NpgsqlDataSource _dataSource;

    public PostgresTradeStore(NpgsqlDataSource dataSource)
    {
        _dataSource = dataSource ?? throw new ArgumentNullException(nameof(dataSource));
    }

    public TradeApplied Apply(TradeApply request)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var conn = _dataSource.OpenConnectionForActiveSchema();
        using var tx = conn.BeginTransaction();
        if (request.FirstMoney.Changes && !SetMoney(conn, tx, request.FirstCharacterId, request.FirstMoney.After)) return Refused(TradeRules.StoreFailed);
        if (request.SecondMoney.Changes && !SetMoney(conn, tx, request.SecondCharacterId, request.SecondMoney.After)) return Refused(TradeRules.StoreFailed);
        var first = request.FirstOps.ToArray();
        var second = request.SecondOps.ToArray();
        var lists = new[] { (Character: request.FirstCharacterId, Other: request.SecondCharacterId, Ops: first, Opposite: second), (Character: request.SecondCharacterId, Other: request.FirstCharacterId, Ops: second, Opposite: first) };
        var moved = new HashSet<ulong>();
        foreach (var list in lists)
        {
            foreach (var op in list.Ops.Where(op => op.Kind == TradeOpKind.Insert && op.ItemUid != 0))
            {
                if (!list.Opposite.Any(other => other.Kind == TradeOpKind.Delete && other.ItemUid == op.ItemUid)) return Refused(TradeRules.ItemMismatch);
                moved.Add(op.ItemUid);
            }
        }
        foreach (var list in lists)
        {
            foreach (var op in list.Ops.Where(op => op.Kind == TradeOpKind.Delete && !moved.Contains(op.ItemUid)))
            {
                if (Held(conn, tx, list.Character, op) is null) return Refused(TradeRules.ItemMismatch);
                Execute(conn, tx, "DELETE FROM item_char WHERE item_uid = @u", ("u", unchecked((long)op.ItemUid)));
                Execute(conn, tx, "DELETE FROM items WHERE item_uid = @u", ("u", unchecked((long)op.ItemUid)));
            }
        }
        foreach (var list in lists)
        {
            foreach (var op in list.Ops.Where(op => op.Kind == TradeOpKind.Insert && op.ItemUid != 0))
            {
                if (Held(conn, tx, list.Other, op) is null || !MoveOwner(conn, tx, list.Other, list.Character, op)) return Refused(TradeRules.ItemMismatch);
            }
        }
        foreach (var list in lists)
        {
            foreach (var op in list.Ops.Where(op => op.Kind == TradeOpKind.Update))
            {
                if (Held(conn, tx, list.Character, op) is null) return Refused(TradeRules.ItemMismatch);
                Execute(conn, tx, "UPDATE items SET item_stack = @n WHERE item_uid = @u", ("n", (int)op.Count), ("u", unchecked((long)op.ItemUid)));
            }
        }
        for (var side = 0; side < lists.Length; side++)
        {
            var ops = lists[side].Ops;
            for (var i = 0; i < ops.Length; i++)
            {
                if (ops[i].Kind != TradeOpKind.Insert || ops[i].ItemUid != 0) continue;
                if (ops[i].ItemClass != TradeRules.CommonClass) return Refused(TradeRules.ItemMismatch);
                ops[i] = ops[i] with { ItemUid = NewStack(conn, tx, lists[side].Character, ops[i].ItemIndex, ops[i].Count) };
            }
        }
        tx.Commit();
        return new TradeApplied(TradeRules.Ok, first, second);
    }

    private static TradeApplied Refused(int error) => new(error, [], []);

    private static (int Index, byte Class, int Stack)? Held(NpgsqlConnection conn, NpgsqlTransaction tx, ulong holder, TradeOp op)
    {
        using var cmd = new NpgsqlCommand("""
            SELECT i.item_index, i.item_class, i.item_stack
            FROM items i JOIN item_char c ON c.item_uid = i.item_uid
            WHERE i.item_uid = @u AND c.char_uid = @ch AND c.item_where = @w
            FOR UPDATE
            """, conn, tx);
        cmd.Parameters.AddWithValue("u", unchecked((long)op.ItemUid));
        cmd.Parameters.AddWithValue("ch", unchecked((long)holder));
        cmd.Parameters.AddWithValue("w", (short)SlotKind.Inventory);
        using var reader = cmd.ExecuteReader();
        if (!reader.Read()) return null;
        var held = (reader.GetInt32(0), (byte)reader.GetInt16(1), reader.GetInt32(2));
        return held.Item1 == op.ItemIndex && held.Item2 == op.ItemClass ? held : null;
    }

    private static bool MoveOwner(NpgsqlConnection conn, NpgsqlTransaction tx, ulong from, ulong to, TradeOp op)
    {
        using (var move = new NpgsqlCommand("""
            UPDATE item_char SET char_uid = @to, item_pos = (SELECT COALESCE(MIN(p.pos), 0) FROM generate_series(0, 32767) AS p(pos)
                WHERE NOT EXISTS (SELECT 1 FROM item_char o WHERE o.char_uid = @to AND o.item_where = @w AND o.item_pos = p.pos))
            WHERE item_uid = @u AND char_uid = @from AND item_where = @w
            """, conn, tx))
        {
            move.Parameters.AddWithValue("to", unchecked((long)to));
            move.Parameters.AddWithValue("from", unchecked((long)from));
            move.Parameters.AddWithValue("w", (short)SlotKind.Inventory);
            move.Parameters.AddWithValue("u", unchecked((long)op.ItemUid));
            if (move.ExecuteNonQuery() != 1) return false;
        }
        if (op.ItemClass == TradeRules.CommonClass)
        {
            Execute(conn, tx, "UPDATE items SET item_stack = @n WHERE item_uid = @u", ("n", (int)op.Count), ("u", unchecked((long)op.ItemUid)));
        }
        return true;
    }

    private static ulong NewStack(NpgsqlConnection conn, NpgsqlTransaction tx, ulong characterId, int itemIndex, ushort count)
    {
        long uid;
        using (var insert = new NpgsqlCommand("""
            INSERT INTO items (item_index, item_class, item_attr, item_charged, item_breaked, refine_type, refine_level, refine_state, item_slot, item_stack)
            VALUES (@i, @c, 0, 0, @b, 0, 0, 0, 0, @n)
            RETURNING item_uid
            """, conn, tx))
        {
            insert.Parameters.AddWithValue("i", itemIndex);
            insert.Parameters.AddWithValue("c", (short)TradeRules.CommonClass);
            insert.Parameters.AddWithValue("b", Item.NeverBreaks);
            insert.Parameters.AddWithValue("n", (int)count);
            uid = (long)insert.ExecuteScalar()!;
        }
        using (var own = new NpgsqlCommand("""
            INSERT INTO item_char (char_uid, item_uid, item_where, item_pos)
            VALUES (@ch, @u, @w, (SELECT COALESCE(MIN(p.pos), 0) FROM generate_series(0, 32767) AS p(pos)
                WHERE NOT EXISTS (SELECT 1 FROM item_char o WHERE o.char_uid = @ch AND o.item_where = @w AND o.item_pos = p.pos)))
            """, conn, tx))
        {
            own.Parameters.AddWithValue("ch", unchecked((long)characterId));
            own.Parameters.AddWithValue("u", uid);
            own.Parameters.AddWithValue("w", (short)SlotKind.Inventory);
            own.ExecuteNonQuery();
        }
        return (ulong)uid;
    }

    private static bool SetMoney(NpgsqlConnection conn, NpgsqlTransaction tx, ulong characterId, uint money)
    {
        using var cmd = new NpgsqlCommand("UPDATE characters SET money = @m WHERE character_id = @ch", conn, tx);
        cmd.Parameters.AddWithValue("m", (long)money);
        cmd.Parameters.AddWithValue("ch", unchecked((long)characterId));
        return cmd.ExecuteNonQuery() == 1;
    }

    private static void Execute(NpgsqlConnection conn, NpgsqlTransaction tx, string sql, params (string Name, object Value)[] parameters)
    {
        using var cmd = new NpgsqlCommand(sql, conn, tx);
        foreach (var (name, value) in parameters) cmd.Parameters.AddWithValue(name, value);
        cmd.ExecuteNonQuery();
    }
}
