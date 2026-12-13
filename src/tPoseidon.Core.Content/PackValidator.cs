using System.Globalization;
using System.Security.Cryptography;
using tPoseidon.Core.DataCatalog.References;

namespace tPoseidon.Core.Content;

public sealed class PackValidator(ContentOptions options)
{
    private const string MapTable = "MapInfoEx";
    private const string MapFileColumn = "FileName";
    private const string NpcPositionColumn = "PosId";
    private const string NpcTablePrefix = "NpcTalk_";
    private const long WideQuestId = 65535;
    private static readonly string[] QuestTables = ["QuestInfo", "MonsterQuestInfo", "ScenarioQuestInfo", "PartyMonQuestInfo"];

    private readonly ContentOptions _options = options ?? throw new ArgumentNullException(nameof(options));

    public (PackValidation Result, ContentBase? Merged) Validate(ContentPack pack, ContentBase current, ContentLedger ledger)
    {
        ArgumentNullException.ThrowIfNull(pack);
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(ledger);
        var run = new Run(pack, current, ledger, _options);
        return run.Execute();
    }

    private sealed class Run(ContentPack pack, ContentBase current, ContentLedger ledger, ContentOptions options)
    {
        private readonly List<PackIssue> _issues = [];
        private readonly List<ResolvedTable> _plan = [];
        private readonly Dictionary<string, string> _newKeys = new(StringComparer.Ordinal);

        public (PackValidation, ContentBase?) Execute()
        {
            CheckIdentity();
            foreach (var table in pack.Tables) Resolve(table);
            CheckRowLikes();
            CheckClaims();
            CheckMapFiles();
            CheckGeometry();
            CheckFiles();
            if (_issues.All(issue => issue.Severity != IssueSeverity.Error))
            {
                var merged = Merge();
                if (options.CheckReferences) CheckReferences(merged);
                CheckNpcPoints(merged);
                if (_issues.All(issue => issue.Severity != IssueSeverity.Error))
                {
                    Accept();
                    var rows = _plan.Sum(table => table.Values.Count);
                    return (new PackValidation(pack.Id, true, _issues, _plan.Count(table => table.IsNew), rows), merged);
                }
            }

            return (new PackValidation(pack.Id, false, _issues, 0, 0), null);
        }

        private void Add(IssueSeverity severity, string key, string[] args, string? table = null, string? rowKey = null, string? column = null, int line = 0, int position = 0) =>
            _issues.Add(new PackIssue(severity, key, args, pack.Id, table, rowKey, column, line, position));

        private void Error(string key, string[] args, string? table = null, string? rowKey = null, string? column = null, int line = 0, int position = 0) =>
            Add(IssueSeverity.Error, key, args, table, rowKey, column, line, position);

        private void CheckIdentity()
        {
            if (ledger.PackSources.TryGetValue(pack.Id, out var other)) Error(ContentMessages.PackDuplicate, [pack.Id, other]);
            if (options.PublishedVersions is { } published && published.TryGetValue(pack.Id, out var last) && pack.Version < last)
            {
                Error(ContentMessages.PackVersionLower, [Text(pack.Version), Text(last)]);
            }
        }

        private static string Text(long value) => value.ToString(CultureInfo.InvariantCulture);

        private ContentTableInfo? InfoOf(PackTable table, out bool isNew)
        {
            isNew = false;
            var existing = current.Table(table.Name);
            if (existing is not null)
            {
                if (table.Like is not null)
                {
                    Error(ContentMessages.LikeOnExisting, [table.Name, Owner(table.Name)], table.Name, null, null, table.Line, table.Column);
                    return null;
                }

                if (existing.KeyFields.Count != 1)
                {
                    Error(ContentMessages.TableNotAddable, [table.Name, ContentMessages.Text(ContentMessages.NoKeyColumn)], table.Name, null, null, table.Line, table.Column);
                    return null;
                }

                var key = existing.KeyFields[0].Name;
                if (ContentRowKeys.SecondColumn(existing) is null && !current.KeysAreUnique(table.Name, key))
                {
                    Error(ContentMessages.TableNotAddable, [table.Name, ContentMessages.Text(ContentMessages.KeyNotUnique, [key])], table.Name, null, null, table.Line, table.Column);
                    return null;
                }

                return existing;
            }

            isNew = true;
            if (table.Like is null)
            {
                Error(ContentMessages.LikeMissing, [table.Name], table.Name, null, null, table.Line, table.Column);
                return null;
            }

            var like = current.Table(table.Like);
            if (like is null)
            {
                Error(ContentMessages.LikeUnknown, [table.Like], table.Name, null, null, table.Line, table.Column);
                return null;
            }

            return like with { Name = table.Name };
        }

        private string Owner(string table) =>
            ledger.TableOwners.TryGetValue(table, out var pack1) ? ContentMessages.Text(ContentMessages.OwnerPack, [pack1]) : ContentMessages.Text(ContentMessages.OwnerBase);

        private void Resolve(PackTable table)
        {
            var info = InfoOf(table, out var isNew);
            if (info is null) return;
            var keyFields = info.KeyFields;
            var single = keyFields.Count == 1 ? keyFields[0].Name : null;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var values = new List<IReadOnlyList<string>>();
            foreach (var row in table.Rows)
            {
                var rowKey = single is null ? null : row.ValueOf(single)?.Trim();
                foreach (var cell in row.Cells)
                {
                    var field = info.Find(cell.Column);
                    if (field is null)
                    {
                        Error(ContentMessages.ColumnUnknown, [table.Name, cell.Column], table.Name, rowKey, cell.Column, cell.Line, cell.ColumnPosition);
                        continue;
                    }

                    CheckValue(table.Name, rowKey, field, cell);
                }

                if (single is not null)
                {
                    if (rowKey is null || rowKey.Length == 0)
                    {
                        Error(ContentMessages.KeyMissing, [single], table.Name, null, single, row.Line, row.Column);
                    }
                    else
                    {
                        CheckKey(table, info, isNew, single, rowKey, row, seen);
                    }
                }

                values.Add(Defaults(info, row));
            }

            var (overrides, removals) = ResolveOverrides(table, info, isNew);
            _plan.Add(new ResolvedTable(table, info, isNew, values) { Overrides = overrides, Removals = removals });
        }

        private (List<IReadOnlyDictionary<string, string>> Overrides, HashSet<string> Removals) ResolveOverrides(PackTable table, ContentTableInfo info, bool isNew)
        {
            var overrides = new List<IReadOnlyDictionary<string, string>>();
            var removals = new HashSet<string>(StringComparer.Ordinal);
            if (table.Overrides.Count == 0 && table.Removals.Count == 0) return (overrides, removals);
            if (!ClientTables.IsPlacementTable(table.Name))
            {
                Error(ContentMessages.OverrideNotAllowed, [table.Name], table.Name, null, null, table.Line, table.Column);
                return (overrides, removals);
            }

            if (isNew || info.KeyFields.Count != 1)
            {
                Error(ContentMessages.OverrideTableMissing, [table.Name], table.Name, null, null, table.Line, table.Column);
                return (overrides, removals);
            }

            var keyName = info.KeyFields[0].Name;
            var existing = current.KeyValues(table.Name, keyName);
            var touched = new HashSet<string>(StringComparer.Ordinal);

            void Touch(string key, int line, int position)
            {
                if (!existing.Contains(key)) Error(ContentMessages.OverrideKeyMissing, [key, table.Name], table.Name, key, keyName, line, position);
                else if (!touched.Add(key)) Error(ContentMessages.OverrideDuplicate, [key, table.Name], table.Name, key, keyName, line, position);
                else if (ledger.RowOwners.TryGetValue((table.Name, key), out var owner) && !string.Equals(owner, pack.Id, StringComparison.Ordinal)) Error(ContentMessages.OverrideOwned, [key, table.Name, owner], table.Name, key, keyName, line, position);
            }

            foreach (var row in table.Overrides)
            {
                var key = row.ValueOf(keyName)?.Trim();
                if (key is null || key.Length == 0)
                {
                    Error(ContentMessages.KeyMissing, [keyName], table.Name, null, keyName, row.Line, row.Column);
                    continue;
                }

                foreach (var cell in row.Cells)
                {
                    if (info.Find(cell.Column) is not { } field) Error(ContentMessages.ColumnUnknown, [table.Name, cell.Column], table.Name, key, cell.Column, cell.Line, cell.ColumnPosition);
                    else CheckValue(table.Name, key, field, cell);
                }

                if (row.Cells.All(cell => string.Equals(cell.Column, keyName, StringComparison.Ordinal))) Error(ContentMessages.OverrideEmpty, [key, table.Name], table.Name, key, null, row.Line, row.Column);
                Touch(key, row.Line, row.Column);
                overrides.Add(row.Cells.ToDictionary(cell => cell.Column, cell => cell.Value, StringComparer.Ordinal));
            }

            foreach (var removal in table.Removals)
            {
                Touch(removal.Key, removal.Line, removal.Column);
                removals.Add(removal.Key);
            }

            return (overrides, removals);
        }

        private void CheckValue(string table, string? rowKey, ContentField field, PackCell cell)
        {
            if (field.IsFree || field.IsText)
            {
                if (cell.Value.Contains("]]>", StringComparison.Ordinal)) Error(ContentMessages.ValueUnsafe, [], table, rowKey, field.Name, cell.Line, cell.ColumnPosition);
                return;
            }

            var text = cell.Value.Trim();
            var fits = field.IsReal
                ? double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out _)
                : (string.Equals(field.DataType, "Enum", StringComparison.OrdinalIgnoreCase) ? text.Split('/') : [text]).All(part => long.TryParse(part, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out _));
            if (!fits) Error(ContentMessages.ValueBad, [cell.Value, field.DataType], table, rowKey, field.Name, cell.Line, cell.ColumnPosition);
        }

        private void CheckKey(PackTable table, ContentTableInfo info, bool isNew, string keyColumn, string key, PackRow row, HashSet<string> seen)
        {
            var cell = row.Cells.First(c => string.Equals(c.Column, keyColumn, StringComparison.Ordinal));
            var rowKey = ContentRowKeys.Of(info, key, row.ValueOf);
            if (!seen.Add(rowKey))
            {
                Error(ContentMessages.KeyDuplicate, [key, table.Name], table.Name, key, keyColumn, cell.Line, cell.ColumnPosition);
                return;
            }

            if (!isNew && current.RowKeys(info).Contains(rowKey))
            {
                var owner = ledger.RowOwners.TryGetValue((table.Name, rowKey), out var packId) ? ContentMessages.Text(ContentMessages.OwnerPack, [packId]) : ContentMessages.Text(ContentMessages.OwnerBase);
                Error(ContentMessages.KeyCollision, [key, table.Name, owner], table.Name, key, keyColumn, cell.Line, cell.ColumnPosition);
                return;
            }

            if (long.TryParse(key, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number))
            {
                if (ClientTables.LimitOf(table.Name) is { } limit && string.Equals(limit.KeyColumn, keyColumn, StringComparison.Ordinal) && number > limit.MaxKey)
                {
                    Error(ContentMessages.ClientLimit, [key, table.Name, Text(limit.MaxKey)], table.Name, key, keyColumn, cell.Line, cell.ColumnPosition);
                }

                if (number > WideQuestId && QuestTables.Contains(table.Name, StringComparer.Ordinal))
                {
                    Add(IssueSeverity.Warning, ContentMessages.QuestIdWide, [key], table.Name, key, keyColumn, cell.Line, cell.ColumnPosition);
                }

                if (!isNew && !InClaim(table.Name, number))
                {
                    Error(ContentMessages.KeyOutsideClaim, [key, table.Name], table.Name, key, keyColumn, cell.Line, cell.ColumnPosition);
                }
            }
            else if (!isNew)
            {
                Error(ContentMessages.ValueBad, [key, "number"], table.Name, key, keyColumn, cell.Line, cell.ColumnPosition);
            }
        }

        private bool InClaim(string table, long key) =>
            pack.Claims.TryGetValue(table, out var ranges) && ranges.Any(range => range.Contains(key));

        private List<string> Defaults(ContentTableInfo info, PackRow row)
        {
            var key = info.KeyFields.Count == 1 ? row.ValueOf(info.KeyFields[0].Name)?.Trim() : null;
            Dictionary<string, string>? source = null;
            if (key is not null && pack.RowLikes.FirstOrDefault(like => string.Equals(like.Target, info.Name + ":" + key, StringComparison.Ordinal)) is { } rowLike)
            {
                source = SourceRow(rowLike);
            }

            var result = new List<string>(info.Fields.Count);
            foreach (var field in info.Fields)
            {
                var given = row.ValueOf(field.Name);
                if (given is not null) result.Add(given);
                else if (source is not null && source.TryGetValue(field.Name, out var inherited)) result.Add(inherited);
                else result.Add(field.IsFree ? string.Empty : "0");
            }

            return result;
        }

        private Dictionary<string, string>? SourceRow(PackRowLike like)
        {
            var colon = like.Source.IndexOf(':', StringComparison.Ordinal);
            var table = like.Source[..colon];
            var key = like.Source[(colon + 1)..];
            if (pack.Tables.FirstOrDefault(t => string.Equals(t.Name, table, StringComparison.Ordinal)) is { } own)
            {
                var info = current.Table(table);
                var keyName = info?.KeyFields.Count == 1 ? info.KeyFields[0].Name : null;
                if (keyName is not null)
                {
                    var row = own.Rows.FirstOrDefault(r => string.Equals(r.ValueOf(keyName)?.Trim(), key, StringComparison.Ordinal));
                    if (row is not null) return row.Cells.ToDictionary(cell => cell.Column, cell => cell.Value, StringComparer.Ordinal);
                }
            }

            var baseInfo = current.Table(table);
            if (baseInfo?.KeyFields.Count == 1 && current.TryGetRow(table, baseInfo.KeyFields[0].Name, key, out var found))
            {
                return found.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
            }

            return null;
        }

        private void CheckRowLikes()
        {
            foreach (var like in pack.RowLikes)
            {
                var colon = like.Target.IndexOf(':', StringComparison.Ordinal);
                var table = like.Target[..colon];
                var key = like.Target[(colon + 1)..];
                var target = _plan.Find(t => string.Equals(t.Source.Name, table, StringComparison.Ordinal));
                var keyName = target?.Info.KeyFields.Count == 1 ? target.Info.KeyFields[0].Name : null;
                var hasRow = keyName is not null && target!.Source.Rows.Any(row => string.Equals(row.ValueOf(keyName)?.Trim(), key, StringComparison.Ordinal));
                if (!hasRow)
                {
                    Error(ContentMessages.RowLikeTarget, [like.Target], null, null, null, like.Line, like.Column);
                    continue;
                }

                if (SourceRow(like) is null) Error(ContentMessages.RowLikeMissing, [like.Source, like.Target], table, key, null, like.Line, like.Column);
            }
        }

        private void CheckClaims()
        {
            foreach (var (table, ranges) in pack.Claims)
            {
                var info = current.Table(table);
                var planned = _plan.Find(t => string.Equals(t.Source.Name, table, StringComparison.Ordinal));
                if (info is null && planned is null)
                {
                    Error(ContentMessages.ClaimTableUnknown, [table], table);
                    continue;
                }

                if ((info ?? planned?.Info) is { } shared && ContentRowKeys.SecondColumn(shared) is not null) continue;
                foreach (var range in ranges)
                {
                    if (info is { KeyFields.Count: 1 })
                    {
                        var clash = current.KeyValues(table, info.KeyFields[0].Name)
                            .Select(value => long.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var n) ? (long?)n : null)
                            .FirstOrDefault(n => n is { } v && range.Contains(v));
                        if (clash is { } hit) Error(ContentMessages.ClaimOverlapsBase, [Text(range.From), Text(range.To), table, Text(hit), Owner(table)], table);
                    }

                    if (ledger.Claims.TryGetValue(table, out var others))
                    {
                        var overlap = others.Find(other => other.Range.Overlaps(range));
                        if (overlap.Pack is not null) Error(ContentMessages.ClaimOverlapsPack, [Text(range.From), Text(range.To), table, overlap.Pack], table);
                    }
                }
            }

            foreach (var planned in _plan.Where(t => !t.IsNew && t.Source.Rows.Count > 0))
            {
                if (!pack.Claims.ContainsKey(planned.Source.Name))
                {
                    Error(ContentMessages.ClaimMissing, [planned.Source.Name], planned.Source.Name, null, null, planned.Source.Line, planned.Source.Column);
                }
            }
        }

        private void CheckMapFiles()
        {
            if (options.MapFileExists is not { } exists) return;
            var planned = _plan.Find(t => string.Equals(t.Source.Name, MapTable, StringComparison.Ordinal));
            if (planned is null) return;
            var packFiles = pack.Files.Select(file => Path.GetFileName(file.Path)).ToHashSet(StringComparer.OrdinalIgnoreCase);
            packFiles.UnionWith(NewMapFiles.CreatedNames([pack], options.PackFolder));
            var keyName = planned.Info.KeyFields.Count == 1 ? planned.Info.KeyFields[0].Name : "ID";
            foreach (var row in planned.Source.Rows)
            {
                var file = row.ValueOf(MapFileColumn)?.Replace('\\', '/');
                if (string.IsNullOrEmpty(file)) continue;
                var name = file[(file.LastIndexOf('/') + 1)..];
                if (file.Length > NewMapFiles.FileNameLimit || !file.EndsWith(".md3", StringComparison.OrdinalIgnoreCase))
                {
                    var longCell = row.Cells.First(c => string.Equals(c.Column, MapFileColumn, StringComparison.Ordinal));
                    Error(ContentMessages.MapFileNameInvalid, [row.ValueOf(keyName) ?? string.Empty, file], MapTable, row.ValueOf(keyName)?.Trim(), MapFileColumn, longCell.Line, longCell.ColumnPosition);
                }

                if (exists(name) || packFiles.Contains(name)) continue;
                var cell = row.Cells.First(c => string.Equals(c.Column, MapFileColumn, StringComparison.Ordinal));
                Error(ContentMessages.MapFileMissing, [row.ValueOf(keyName) ?? string.Empty, name], MapTable, row.ValueOf(keyName)?.Trim(), MapFileColumn, cell.Line, cell.ColumnPosition);
            }
        }

        private HashSet<string> KnownMaps()
        {
            var maps = new HashSet<string>(current.KeyValues(MapTable, "ID"), StringComparer.Ordinal);
            var planned = _plan.Find(t => string.Equals(t.Source.Name, MapTable, StringComparison.Ordinal));
            if (planned is not null)
            {
                foreach (var row in planned.Source.Rows)
                {
                    if (row.ValueOf("ID")?.Trim() is { } id) maps.Add(id);
                }
            }

            return maps;
        }

        private void CheckGeometry()
        {
            if (pack.Geometry.Count == 0) return;
            var maps = KnownMaps();
            foreach (var geometry in pack.Geometry)
            {
                var id = Text(geometry.MapId);
                if (!maps.Contains(id)) Error(ContentMessages.GeometryMapUnknown, [id], null, null, null, geometry.Line, geometry.Column);
                var points = new HashSet<(int, int)>();
                foreach (var point in geometry.Points)
                {
                    if (!points.Add((point.Id, point.Type))) Error(ContentMessages.GeometryPointDuplicate, [id, Text(point.Id), Text(point.Type)], null, null, null, point.Line, point.Column);
                }

                var regions = new HashSet<(int, int)>();
                foreach (var region in geometry.Regions)
                {
                    if (!regions.Add((region.Id, region.Type))) Error(ContentMessages.GeometryRegionDuplicate, [id, Text(region.Id), Text(region.Type)], null, null, null, region.Line, region.Column);
                    if (region.X1 > region.X2 || region.Y1 > region.Y2) Error(ContentMessages.GeometryRegionShape, [Text(region.Id), id], null, null, null, region.Line, region.Column);
                }
            }
        }

        private void CheckFiles()
        {
            foreach (var file in pack.Files)
            {
                if (!SafePath(file.Path))
                {
                    Error(ContentMessages.FilePathBad, [file.Path], null, null, null, file.Line, file.Column);
                    continue;
                }

                if (options.PackFolder is not { } folder) continue;
                var full = Path.Combine(folder, pack.Id, file.Path.Replace('/', Path.DirectorySeparatorChar));
                if (!File.Exists(full))
                {
                    Error(ContentMessages.FileMissing, [file.Path], null, null, null, file.Line, file.Column);
                    continue;
                }

                var length = new FileInfo(full).Length;
                if (length != file.Size)
                {
                    Error(ContentMessages.FileSizeMismatch, [file.Path, Text(length), Text(file.Size)], null, null, null, file.Line, file.Column);
                    continue;
                }

                var hash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(full)));
                if (!string.Equals(hash, file.Sha256, StringComparison.OrdinalIgnoreCase)) Error(ContentMessages.FileHashMismatch, [file.Path], null, null, null, file.Line, file.Column);
            }
        }

        private static bool SafePath(string path) =>
            path.Length > 0 && !Path.IsPathRooted(path) && !path.Contains('\\', StringComparison.Ordinal) && !path.Contains(':', StringComparison.Ordinal)
            && !path.Split('/').Any(part => part is ".." or "." or "");

        private ContentBase Merge() => ContentBase.FromXml(PackMerger.Merge(current.Xml, _plan));

        private void CheckReferences(ContentBase merged)
        {
            var report = ReferenceCheck.Run(merged.Store);
            foreach (var item in report.Unresolved)
            {
                var planned = _plan.Find(t => string.Equals(t.Source.Name, item.Table, StringComparison.Ordinal));
                if (planned is null) continue;
                var before = planned.IsNew ? 0 : current.RowCount(item.Table);
                var index = item.Row - before - 1;
                if (index < 0 || index >= planned.Source.Rows.Count) continue;
                var row = planned.Source.Rows[index];
                var cell = row.Cells.FirstOrDefault(c => string.Equals(c.Column, item.Column, StringComparison.Ordinal));
                var key = planned.Info.KeyFields.Count == 1 ? row.ValueOf(planned.Info.KeyFields[0].Name)?.Trim() : null;
                Error(
                    ContentMessages.ReferenceUnresolved,
                    [item.Table + "." + item.Column, item.Target.ToString(), item.Value],
                    item.Table,
                    key,
                    item.Column,
                    cell?.Line ?? row.Line,
                    cell?.ColumnPosition ?? row.Column);
            }
        }

        private void CheckNpcPoints(ContentBase merged)
        {
            var pointExists = options.PointExists ?? (options.MapFolder is { } folder ? Md3Points.Resolver(folder, merged) : null);
            if (pointExists is null) return;
            foreach (var planned in _plan.Where(t => t.Source.Name.StartsWith(NpcTablePrefix, StringComparison.Ordinal)))
            {
                var maps = MapsUsing(merged, planned.Source.Name);
                foreach (var map in maps)
                {
                    foreach (var row in planned.Source.Rows)
                    {
                        if (!int.TryParse(row.ValueOf(NpcPositionColumn)?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var position)) continue;
                        var overlay = pack.Geometry.Any(g => g.MapId == map && g.Points.Any(p => p.Id == position));
                        if (overlay || pointExists(map, position)) continue;
                        var cell = row.Cells.First(c => string.Equals(c.Column, NpcPositionColumn, StringComparison.Ordinal));
                        Error(ContentMessages.NpcPointMissing, [Text(position), planned.Source.Name, Text(map)], planned.Source.Name, null, NpcPositionColumn, cell.Line, cell.ColumnPosition);
                    }
                }
            }
        }

        private static List<int> MapsUsing(ContentBase merged, string npcTable)
        {
            var maps = new List<int>();
            if (!merged.Store.TryFind(MapTable, out var table)) return maps;
            merged.Store.ForEachRow(table, row =>
            {
                if (row.TryGetValue("NpcTable", out var name) && string.Equals(name.Trim(), npcTable, StringComparison.Ordinal)
                    && row.TryGetValue("ID", out var id) && int.TryParse(id.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var map))
                {
                    maps.Add(map);
                }
            });
            return maps;
        }

        private void Accept()
        {
            ledger.PackSources[pack.Id] = pack.SourcePath;
            foreach (var planned in _plan)
            {
                if (planned.IsNew) ledger.TableOwners[planned.Source.Name] = pack.Id;
                var key = planned.Info.KeyFields.Count == 1 ? planned.Info.KeyFields[0].Name : null;
                if (key is null) continue;
                foreach (var row in planned.Source.Rows)
                {
                    if (row.ValueOf(key)?.Trim() is not { } value) continue;
                    ledger.RowOwners[(planned.Source.Name, value)] = pack.Id;
                    ledger.RowOwners[(planned.Source.Name, ContentRowKeys.Of(planned.Info, value, row.ValueOf))] = pack.Id;
                }

                foreach (var row in planned.Source.Overrides)
                {
                    if (row.ValueOf(key)?.Trim() is { } value) ledger.RowOwners[(planned.Source.Name, value)] = pack.Id;
                }

                foreach (var removal in planned.Source.Removals) ledger.RowOwners[(planned.Source.Name, removal.Key)] = pack.Id;
            }

            foreach (var (table, ranges) in pack.Claims)
            {
                if (!ledger.Claims.TryGetValue(table, out var list)) ledger.Claims[table] = list = [];
                list.AddRange(ranges.Select(range => (range, pack.Id)));
            }
        }
    }
}
