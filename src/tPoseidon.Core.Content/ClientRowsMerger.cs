namespace tPoseidon.Core.Content;

public sealed record MergeNote(string Pack, string Key, IReadOnlyList<string> Args)
{
    public string Message(IContentMessageSource? source = null) => ContentMessages.Text(Key, Args, source);
}

public sealed record RowsMergeResult(byte[] Xml, int RowsAdded, int RowsPresent, int TablesAdded, int RowsChanged, IReadOnlyList<string> AppliedPacks, IReadOnlyList<MergeNote> Refused);

public static class ClientRowsMerger
{
    public static RowsMergeResult Merge(byte[] xml, ClientRowsFile file)
    {
        ArgumentNullException.ThrowIfNull(xml);
        ArgumentNullException.ThrowIfNull(file);
        var refused = new List<MergeNote>();
        if (file.Tables.Count == 0) return new RowsMergeResult(xml, 0, 0, 0, 0, file.Packs.Select(pack => pack.Id).ToList(), refused);
        var current = ContentBase.FromXml(xml);
        var planned = new Dictionary<string, List<(string Pack, ContentTableInfo Info, bool IsNew, List<IReadOnlyList<string>> Rows)>>(StringComparer.Ordinal);
        var overrides = new Dictionary<string, List<IReadOnlyDictionary<string, string>>>(StringComparer.Ordinal);
        var removals = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        var applied = new List<string>();
        foreach (var pack in file.Packs)
        {
            var tables = file.Tables.Where(table => string.Equals(table.Pack, pack.Id, StringComparison.Ordinal)).ToList();
            var plan = new List<(string Name, ContentTableInfo Info, bool IsNew, List<IReadOnlyList<string>> Rows)>();
            var failure = Plan(current, file, pack.Id, tables, plan);
            if (failure is not null)
            {
                refused.Add(new MergeNote(pack.Id, failure.Value.Key, failure.Value.Args));
                continue;
            }

            applied.Add(pack.Id);
            foreach (var table in tables.Where(table => table.Overrides.Count > 0 || table.Removals.Count > 0))
            {
                if (current.Table(table.Name) is not { } target || target.KeyFields.Count != 1) continue;
                var keyName = target.KeyFields[0].Name;
                var existingKeys = current.KeyValues(table.Name, keyName);
                if (!overrides.TryGetValue(table.Name, out var changes)) overrides[table.Name] = changes = [];
                changes.AddRange(table.Overrides.Where(row => row.TryGetValue(keyName, out var key) && existingKeys.Contains(key.Trim())));
                if (!removals.TryGetValue(table.Name, out var gone)) removals[table.Name] = gone = new HashSet<string>(StringComparer.Ordinal);
                foreach (var key in table.Removals.Where(existingKeys.Contains)) gone.Add(key);
            }

            foreach (var (name, info, isNew, rows) in plan)
            {
                if (!planned.TryGetValue(name, out var list)) planned[name] = list = [];
                list.Add((pack.Id, info, isNew, rows));
            }
        }

        var resolved = new List<ResolvedTable>();
        var present = 0;
        var added = 0;
        var tablesAdded = 0;
        var overridden = 0;
        foreach (var (name, entries) in planned)
        {
            var info = entries[0].Info;
            var isNew = entries.Any(entry => entry.IsNew) && !current.HasTable(name);
            var rows = new List<IReadOnlyList<string>>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var keyIndex = info.Fields.ToList().FindIndex(field => field.IsKey);
            var existing = isNew ? new HashSet<string>(StringComparer.Ordinal) : current.RowKeys(info).ToHashSet(StringComparer.Ordinal);
            var columns = info.Fields.ToList();
            foreach (var row in entries.SelectMany(entry => entry.Rows))
            {
                var key = ContentRowKeys.Of(info, row[keyIndex], column => row[columns.FindIndex(field => string.Equals(field.Name, column, StringComparison.Ordinal))]);
                if (existing.Contains(key)) present++;
                else if (seen.Add(key)) { rows.Add(row); added++; }
            }

            if (isNew) tablesAdded++;
            resolved.Add(new ResolvedTable(new PackTable(name, null, [], 0, 0), info, isNew, rows));
        }

        foreach (var name in overrides.Keys.Concat(removals.Keys).Distinct(StringComparer.Ordinal))
        {
            var info = current.Table(name)!;
            var index = resolved.FindIndex(item => string.Equals(item.Info.Name, name, StringComparison.Ordinal));
            var changes = overrides.TryGetValue(name, out var list) ? list : [];
            var gone = removals.TryGetValue(name, out var set) ? set : [];
            if (changes.Count == 0 && gone.Count == 0) continue;
            var source = new PackTable(name, null, [], 0, 0);
            if (index >= 0) resolved[index] = resolved[index] with { Overrides = changes, Removals = gone };
            else resolved.Add(new ResolvedTable(source, info, false, []) { Overrides = changes, Removals = gone });
            overridden += changes.Count + gone.Count;
        }

        var merged = resolved.Count == 0 ? xml : PackMerger.Merge(xml, resolved);
        return new RowsMergeResult(merged, added, present, tablesAdded, overridden, applied, refused);
    }

    private static (string Key, IReadOnlyList<string> Args)? Plan(ContentBase current, ClientRowsFile file, string pack, List<ClientRowTable> tables, List<(string Name, ContentTableInfo Info, bool IsNew, List<IReadOnlyList<string>> Rows)> plan)
    {
        var likes = file.RowLikes.Where(like => string.Equals(like.Pack, pack, StringComparison.Ordinal)).ToDictionary(like => like.Target, like => like.Source, StringComparer.Ordinal);
        foreach (var table in tables)
        {
            var existing = current.Table(table.Name);
            var isNew = existing is null;
            var info = existing;
            if (info is null)
            {
                if (table.Like is null || current.Table(table.Like) is not { } like) return (ContentMessages.MergeLikeMissing, [table.Name, table.Like ?? string.Empty]);
                info = like with { Name = table.Name };
            }

            if (info.KeyFields.Count != 1) return (ContentMessages.MergeTableNoKey, [table.Name]);
            var keyName = info.KeyFields[0].Name;
            var rows = new List<IReadOnlyList<string>>();
            foreach (var row in table.Rows)
            {
                foreach (var column in row.Keys)
                {
                    if (info.Find(column) is null) return (ContentMessages.MergeColumnUnknown, [table.Name, column]);
                }

                if (!row.TryGetValue(keyName, out var rawKey) || rawKey.Trim().Length == 0) return (ContentMessages.MergeRowKeyMissing, [table.Name, keyName]);
                var key = rawKey.Trim();
                IReadOnlyDictionary<string, string>? source = null;
                if (likes.TryGetValue(table.Name + ":" + key, out var sourceRef)) source = SourceRow(current, file, tables, sourceRef);
                var values = new List<string>(info.Fields.Count);
                foreach (var field in info.Fields)
                {
                    if (row.TryGetValue(field.Name, out var given)) values.Add(given);
                    else if (source is not null && source.TryGetValue(field.Name, out var inherited)) values.Add(inherited);
                    else values.Add(field.IsFree ? string.Empty : "0");
                }

                rows.Add(values);
            }

            plan.Add((table.Name, info, isNew, rows));
        }

        return null;
    }

    private static IReadOnlyDictionary<string, string>? SourceRow(ContentBase current, ClientRowsFile file, List<ClientRowTable> own, string reference)
    {
        var colon = reference.IndexOf(':', StringComparison.Ordinal);
        if (colon <= 0) return null;
        var table = reference[..colon];
        var key = reference[(colon + 1)..];
        var info = current.Table(table);
        if (info is null || info.KeyFields.Count != 1) return null;
        var keyName = info.KeyFields[0].Name;
        foreach (var candidate in own.Where(item => string.Equals(item.Name, table, StringComparison.Ordinal)))
        {
            var row = candidate.Rows.FirstOrDefault(item => item.TryGetValue(keyName, out var value) && string.Equals(value.Trim(), key, StringComparison.Ordinal));
            if (row is not null) return row;
        }

        return current.TryGetRow(table, keyName, key, out var found) ? found : null;
    }
}
