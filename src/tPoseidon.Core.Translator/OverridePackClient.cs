using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using tPoseidon.Core.Common;
using tPoseidon.Core.Common.Launcher;
using tPoseidon.Core.Content;
using tPoseidon.Core.LibConfig;

namespace tPoseidon.Core.Translator;

public sealed record PackClientSettings
{
    public Func<bool>? ClientRunning { get; init; }

    public string? ServerCopyFolder { get; init; }

    public string? PackPath { get; init; }

    public Func<DateTime>? Now { get; init; }

    public bool Backup { get; init; } = true;

    public string? Reason { get; init; }
}

public sealed record PackClientResult(IReadOnlyList<string> Files, int Cells, IReadOnlyList<string> Notes, string Summary)
{
    public bool Deferred { get; init; }

    public string? BackupId { get; init; }
}

public sealed record PackBackupEntry(
    [property: JsonPropertyName("kind")] string Kind,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("stored")] string Stored);

public sealed record PackBackup(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("createdUtc")] DateTime CreatedUtc,
    [property: JsonPropertyName("reason")] string Reason,
    [property: JsonPropertyName("entries")] IReadOnlyList<PackBackupEntry> Entries);

public sealed record PackClientStatus(bool Applied, string PackName, int Cells, bool OutOfStep, DateTime? AppliedUtc);

public sealed record PackClientFile(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("datOriginal")] string DatOriginal,
    [property: JsonPropertyName("idxOriginal")] string IdxOriginal,
    [property: JsonPropertyName("datOutput")] string DatOutput,
    [property: JsonPropertyName("idxOutput")] string IdxOutput,
    [property: JsonPropertyName("serverCopy")] bool ServerCopy);

public sealed record PackClientChart(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("original")] string Original,
    [property: JsonPropertyName("output")] string Output);

public sealed record PackClientState(
    [property: JsonPropertyName("format")] string Format,
    [property: JsonPropertyName("version")] int Version,
    [property: JsonPropertyName("pack")] string Pack,
    [property: JsonPropertyName("cells")] int Cells,
    [property: JsonPropertyName("packHash")] string PackHash,
    [property: JsonPropertyName("appliedUtc")] DateTime AppliedUtc,
    [property: JsonPropertyName("files")] IReadOnlyList<PackClientFile> Files)
{
    [JsonPropertyName("charts")]
    public IReadOnlyList<PackClientChart>? Charts { get; init; }
}

public sealed class OverridePackClient(string folderName, string keyField, IReadOnlyDictionary<string, string>? tableKeys = null)
{
    public static OverridePackClient Game { get; } = new(".tposeidon-game", "Level", ItemNames.EditableTables.Concat(MonsterNames.EditableTables).ToDictionary(table => table, _ => "ID", StringComparer.Ordinal).Concat(ItemNames.GearTables.ToDictionary(table => table, _ => ItemNames.GearKeyField, StringComparer.Ordinal)).Concat(new[] { KeyValuePair.Create(SkillEditorSession.SkillTable, SkillEditorSession.SkillKeyField) }).Concat(RecipeNames.KeyFields).Concat(BoxNames.KeyFields).Append(new KeyValuePair<string, string>(SkillMasterNames.Table, SkillMasterNames.KeyField)).Concat(PetNames.KeyFields).Concat(GrowthNames.KeyFields).Append(new KeyValuePair<string, string>(MapMusicNames.MapTable, MapMusicNames.MapKey)).ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal));

    public const string AddedRowsPack = "game-pack";
    public const string StateName = "state.json";
    public const string OriginalsName = "originals";
    public const string BackupsName = "backups";
    public const string ManifestName = "manifest.json";
    public const string ReasonApply = "apply";
    public const string ReasonSwitchOff = "switch off";
    public const string ReasonRestore = "restore";
    public const string ReasonImport = "import";
    public const string ClientKind = "client";
    public const string ServerKind = "server";
    public const string PackKind = "pack";
    public const string StateKind = "state";
    public const string Format = "tposeidon-skill-state";
    public const int Version = 1;

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public string Folder(string clientFolder) => Path.Combine(clientFolder, folderName);

    public string StatePath(string clientFolder) => Path.Combine(Folder(clientFolder), StateName);

    public PackClientState? ReadState(string clientFolder, out bool damaged)
    {
        damaged = false;
        var path = StatePath(clientFolder);
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            var state = JsonSerializer.Deserialize<PackClientState>(File.ReadAllBytes(path), Options);
            if (state is null || state.Format != Format || state.Version != Version || state.Files is null)
            {
                damaged = true;
                return null;
            }

            return state;
        }
        catch (JsonException)
        {
            damaged = true;
            return null;
        }
    }

    public string? BaselinePath(string clientFolder, string libconfigPath)
    {
        ArgumentException.ThrowIfNullOrEmpty(clientFolder);
        ArgumentException.ThrowIfNullOrEmpty(libconfigPath);
        var root = Path.GetFullPath(clientFolder);
        var state = ReadState(root, out _);
        var name = Path.GetFileName(libconfigPath);
        var file = state?.Files.FirstOrDefault(item => string.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase));
        if (file is null || !File.Exists(libconfigPath) || !string.Equals(HashOf(libconfigPath), file.DatOutput, StringComparison.Ordinal))
        {
            return null;
        }

        var original = Path.Combine(Folder(root), OriginalsName, file.DatOriginal);
        return File.Exists(original) ? original : null;
    }

    public string? ChartText(string clientFolder, string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(clientFolder);
        ArgumentException.ThrowIfNullOrEmpty(name);
        var root = Path.GetFullPath(clientFolder);
        var target = ChartFile(root, name);
        var chart = ReadState(root, out _)?.Charts?.FirstOrDefault(item => string.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase));
        if (chart is not null && File.Exists(Path.Combine(Folder(root), OriginalsName, chart.Original)) && string.Equals(HashOf(target), chart.Output, StringComparison.Ordinal))
        {
            return File.ReadAllText(Path.Combine(Folder(root), OriginalsName, chart.Original));
        }

        return File.Exists(target) ? File.ReadAllText(target) : null;
    }

    public PackClientStatus Status(string clientFolder)
    {
        ArgumentException.ThrowIfNullOrEmpty(clientFolder);
        var root = Path.GetFullPath(clientFolder);
        var state = ReadState(root, out _);
        if (state is null)
        {
            return new PackClientStatus(false, string.Empty, 0, false, null);
        }

        var outOfStep = state.Files.Any(file => !string.Equals(HashOf(DataFile(root, file.Name, ".dat")), file.DatOutput, StringComparison.Ordinal))
            || (state.Charts ?? []).Any(chart => !string.Equals(HashOf(ChartFile(root, chart.Name)), chart.Output, StringComparison.Ordinal));
        return new PackClientStatus(true, state.Pack, state.Cells, outOfStep, state.AppliedUtc);
    }

    public bool Pending(string clientFolder, OverridePack pack)
    {
        ArgumentException.ThrowIfNullOrEmpty(clientFolder);
        ArgumentNullException.ThrowIfNull(pack);
        var root = Path.GetFullPath(clientFolder);
        var want = pack.Enabled && pack.Count > 0;
        var state = ReadState(root, out _);
        if (state is null)
        {
            return want;
        }

        return !want || !string.Equals(state.PackHash, pack.Fingerprint(), StringComparison.Ordinal) || Status(root).OutOfStep || Targets(root).Any(target => state.Files.All(file => !string.Equals(file.Name, target.Name, StringComparison.OrdinalIgnoreCase)));
    }

    public PackClientResult Apply(string clientFolder, OverridePack pack, PackClientSettings? settings = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(clientFolder);
        ArgumentNullException.ThrowIfNull(pack);
        settings ??= new PackClientSettings();
        var root = Path.GetFullPath(clientFolder);
        var want = pack.Enabled && pack.Count > 0;
        var needsClient = Pending(root, pack);
        var running = settings.ClientRunning?.Invoke() == true;
        var touchesClient = needsClient && !running;
        var items = new List<(string Kind, string Name, string Path)>();
        if (touchesClient)
        {
            items.AddRange(ClientItems(root, settings, want ? Targets(root).Select(target => target.Name) : (ReadState(root, out _)?.Files.Select(file => file.Name) ?? [])));
            items.AddRange(ChartItems(root));
        }

        var packChanged = settings.PackPath is { Length: > 0 } packPath && !SamePackFile(packPath, pack);
        PackBackup? backup = null;
        if (touchesClient || packChanged)
        {
            items.AddRange(MetaItems(root, settings, includePack: packChanged));
            backup = settings.Backup ? Snapshot(root, settings, settings.Reason ?? (want ? ReasonApply : ReasonSwitchOff), items) : null;
        }

        if (packChanged)
        {
            pack.Save(settings.PackPath!);
        }

        if (!needsClient)
        {
            return new PackClientResult([], 0, [], TranslatorMessages.Text(TranslatorMessages.SkillsNothing)) { BackupId = backup?.Id };
        }

        if (running)
        {
            return new PackClientResult([], 0, [], TranslatorMessages.Text(TranslatorMessages.SkillsDeferred)) { Deferred = true, BackupId = backup?.Id };
        }

        var result = want ? WriteClient(root, pack, settings) : RestoreCore(root, settings);
        return result with { BackupId = backup?.Id };
    }

    private PackClientResult WriteClient(string root, OverridePack pack, PackClientSettings settings)
    {
        RequireClosed(settings);
        var old = ReadState(root, out var damaged);
        if (damaged)
        {
            throw new TranslatorException(TranslatorMessages.SkillsStateDamaged, Folder(root));
        }

        var targets = Targets(root);
        if (targets.Count == 0)
        {
            throw new TranslatorException(TranslatorMessages.SkillsNoFiles, root);
        }

        var originals = Path.Combine(Folder(root), OriginalsName);
        Directory.CreateDirectory(originals);
        var notes = new List<string>();
        var entries = new List<PackClientFile>();
        var staged = new List<string>();
        var cells = 0;
        try
        {
            var plans = new List<(string Name, string Dat, string Idx, byte[] Index, string DatTemp, string IdxTemp, PackClientFile Entry)>();
            foreach (var (name, dat, idx) in targets)
            {
                var known = old?.Files.FirstOrDefault(file => string.Equals(file.Name, name, StringComparison.OrdinalIgnoreCase));
                var datOriginal = name;
                var idxOriginal = Path.GetFileName(idx);
                var ownBaseline = known is not null && string.Equals(HashOf(dat), known.DatOutput, StringComparison.Ordinal) && File.Exists(Path.Combine(originals, known.DatOriginal)) && File.Exists(Path.Combine(originals, known.IdxOriginal));
                var datSource = ownBaseline ? Path.Combine(originals, known!.DatOriginal) : dat;
                var idxSource = ownBaseline ? Path.Combine(originals, known!.IdxOriginal) : idx;
                if (!ownBaseline)
                {
                    Copy(dat, Path.Combine(originals, datOriginal));
                    Copy(idx, Path.Combine(originals, idxOriginal));
                }
                else
                {
                    datOriginal = known!.DatOriginal;
                    idxOriginal = known.IdxOriginal;
                }

                var xml = WithAddedRows(LibConfigDatDecryptor.DecryptFile(datSource), pack);
                var datTemp = dat + TranslatorStateFile.StagedSuffix;
                var idxTemp = idx + TranslatorStateFile.StagedSuffix;
                staged.Add(datTemp);
                PackPatchResult result;
                using (var stream = new FileStream(datTemp, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20))
                {
                    result = OverridePackPatcher.Patch(xml, pack, stream, keyField, KeysFor(pack));
                }

                staged.Add(idxTemp);
                File.WriteAllBytes(idxTemp, result.Index);
                ClientTranslator.Verify(datTemp, idxTemp, new TransformResult(result.Index, result.XmlSha256, result.Tables, xml.Length));
                cells = Math.Max(cells, result.Cells);
                var serverCopy = settings.ServerCopyFolder is { Length: > 0 } server && File.Exists(Path.Combine(server, name));
                plans.Add((name, dat, idx, result.Index, datTemp, idxTemp, new PackClientFile(name, datOriginal, idxOriginal, HashOf(datTemp)!, HashOf(idxTemp)!, serverCopy)));
            }

            var chartPlans = PlanCharts(root, pack, old, originals, staged);
            var state = new PackClientState(Format, Version, pack.Name, cells, pack.Fingerprint(), DateTime.UtcNow, [.. plans.Select(plan => plan.Entry)]) { Charts = [.. chartPlans.Select(plan => plan.Entry)] };
            WriteState(root, state);
            foreach (var plan in chartPlans)
            {
                Move(plan.Temp, plan.Target);
                staged.Remove(plan.Temp);
            }

            var kept = new HashSet<string>(plans.SelectMany(plan => new[] { plan.Entry.DatOriginal, plan.Entry.IdxOriginal }).Concat(chartPlans.Select(plan => plan.Entry.Original)), StringComparer.OrdinalIgnoreCase);
            foreach (var stale in Directory.EnumerateFiles(originals).Where(file => !kept.Contains(Path.GetFileName(file))))
            {
                TryDelete(stale);
            }

            foreach (var plan in plans)
            {
                if (plan.Entry.ServerCopy)
                {
                    var server = settings.ServerCopyFolder!;
                    Copy(plan.DatTemp, Path.Combine(server, plan.Name));
                    Copy(plan.IdxTemp, Path.Combine(server, Path.GetFileName(plan.Idx)));
                }

                Move(plan.DatTemp, plan.Dat);
                Move(plan.IdxTemp, plan.Idx);
                staged.Remove(plan.DatTemp);
                staged.Remove(plan.IdxTemp);
                SyncTranslatorState(root, plan.Dat, plan.Entry.DatOutput);
                entries.Add(plan.Entry);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new TranslatorException(TranslatorMessages.WriteFailed, root, ex.Message);
        }
        finally
        {
            foreach (var path in staged)
            {
                TryDelete(path);
            }
        }

        return new PackClientResult([.. entries.Select(entry => entry.Name)], cells, notes, TranslatorMessages.Text(TranslatorMessages.SkillsApplied, entries.Count, cells));
    }

    private string KeyOf(string table)
    {
        if (tableKeys?.GetValueOrDefault(table) is { } known)
        {
            return known;
        }

        if (table.StartsWith("Compounder_", StringComparison.Ordinal))
        {
            return "CompoundID";
        }

        if (MapMusicNames.IsAreaTable(table))
        {
            return MapMusicNames.AreaKey;
        }

        return table.StartsWith("Exchange_", StringComparison.Ordinal) ? "ExchangeID" : keyField;
    }

    private static List<(string Target, string Temp, PackClientChart Entry)> PlanCharts(string root, OverridePack pack, PackClientState? old, string originals, List<string> staged)
    {
        var plans = new List<(string, string, PackClientChart)>();
        foreach (var name in ChartNames)
        {
            var target = ChartFile(root, name);
            if (!File.Exists(target))
            {
                continue;
            }

            var known = old?.Charts?.FirstOrDefault(chart => string.Equals(chart.Name, name, StringComparison.OrdinalIgnoreCase));
            var ownBaseline = known is not null && string.Equals(HashOf(target), known.Output, StringComparison.Ordinal) && File.Exists(Path.Combine(originals, known.Original));
            var stored = ownBaseline ? known!.Original : name;
            var source = ownBaseline ? Path.Combine(originals, stored) : target;
            if (!ownBaseline)
            {
                Copy(target, Path.Combine(originals, stored));
            }

            var text = File.ReadAllText(source);
            var rewritten = string.Equals(name, GrowthCharts.LevelExpFile, StringComparison.OrdinalIgnoreCase) ? GrowthCharts.OverlayLevelExp(text, pack) : GrowthCharts.OverlayStatus(text, pack);
            var temp = target + TranslatorStateFile.StagedSuffix;
            staged.Add(temp);
            File.WriteAllText(temp, rewritten, new System.Text.UTF8Encoding(false));
            plans.Add((target, temp, new PackClientChart(name, stored, HashOf(temp)!)));
        }

        return plans;
    }

    private static IReadOnlyList<string> ChartNames { get; } = [GrowthCharts.LevelExpFile, GrowthCharts.StatusFile];

    private static string ChartFile(string root, string name)
    {
        var path = Path.Combine(KrSourceCheck.DataPath(root), name);
        return ClientFiles.Locate(path) ?? path;
    }

    private static List<(string Kind, string Name, string Path)> ChartItems(string root) =>
        [.. ChartNames.Where(name => File.Exists(ChartFile(root, name))).Select(name => (ClientKind, name, ChartFile(root, name)))];

    private byte[] WithAddedRows(byte[] xml, OverridePack pack)
    {
        xml = WithAddedTables(xml, pack);
        var existing = pack.AddedRows.Where(row => !pack.IsAddedTable(row.Table)).ToList();
        if (existing.Count == 0)
        {
            return xml;
        }

        var tables = new List<ClientRowTable>();
        var likes = new List<ClientRowLike>();
        foreach (var group in existing.GroupBy(row => row.Table, StringComparer.Ordinal))
        {
            var key = KeyOf(group.Key);
            tables.Add(new ClientRowTable(AddedRowsPack, group.Key, null, [.. group.Select(row => (IReadOnlyDictionary<string, string>)new Dictionary<string, string>(StringComparer.Ordinal) { [key] = row.Key })]));
            likes.AddRange(group.Select(row => new ClientRowLike(AddedRowsPack, group.Key + ":" + row.Key, group.Key + ":" + row.Like)));
        }

        var file = new ClientRowsFile(ContentRelease.CurrentSchema, [new ContentPackEntry(AddedRowsPack, 1)], tables, likes);
        return ClientRowsMerger.Merge(xml, file).Xml;
    }

    private static byte[] WithAddedTables(byte[] xml, OverridePack pack)
    {
        var wanted = pack.AddedTables.ToList();
        if (wanted.Count == 0)
        {
            return xml;
        }

        var current = ContentBase.FromXml(xml);
        var definitions = new List<LibConfigTableDefinition>();
        foreach (var table in wanted)
        {
            if (current.HasTable(table.Name) || current.Table(table.Like) is not { KeyFields.Count: > 0 } info)
            {
                continue;
            }

            var key = info.KeyFields[0].Name;
            var rows = new List<IReadOnlyList<string>>();
            foreach (var row in pack.AddedIn(table.Name))
            {
                var reference = MapMusicNames.SplitReference(row.Like) ?? (table.Like, row.Like);
                var (sourceName, occurrence) = MapMusicNames.SplitRowKey(reference.Key);
                if (NthRow(current, reference.Table, sourceName, occurrence) is not { } source)
                {
                    continue;
                }

                var name = MapMusicNames.SplitRowKey(row.Key).Name;
                rows.Add([.. info.Fields.Select(field => string.Equals(field.Name, key, StringComparison.Ordinal) ? name : source.TryGetValue(field.Name, out var value) ? value : field.IsFree ? string.Empty : "0")]);
            }

            definitions.Add(new LibConfigTableDefinition(table.Name, AddedRowsPack, info.InfoId, [.. info.Fields.Select(field => new LibConfigFieldDefinition(field.Name, field.IsKey, field.DataType))], rows));
        }

        return definitions.Count == 0 ? xml : LibConfigXmlTableAdder.AddMissingTables(xml, definitions).Xml;
    }

    private static Dictionary<string, string>? NthRow(ContentBase current, string table, string name, int occurrence)
    {
        if (current.Table(table) is not { KeyFields.Count: > 0 } info || !current.Store.TryFind(table, out var found))
        {
            return null;
        }

        var key = info.KeyFields[0].Name;
        var seen = 0;
        Dictionary<string, string>? match = null;
        current.Store.ForEachRow(found, row =>
        {
            if (match is null && row.TryGetValue(key, out var value) && string.Equals(value.Trim(), name, StringComparison.Ordinal) && ++seen == occurrence)
            {
                match = row.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
            }
        });
        return match;
    }

    private IReadOnlyDictionary<string, string>? KeysFor(OverridePack pack)
    {
        var areas = pack.Cells.Select(cell => cell.Table).Concat(pack.AddedTables.Select(table => table.Name)).Where(MapMusicNames.IsAreaTable).Distinct(StringComparer.Ordinal).Where(table => tableKeys?.ContainsKey(table) != true).ToList();
        if (areas.Count == 0)
        {
            return tableKeys;
        }

        var keys = tableKeys is null ? new Dictionary<string, string>(StringComparer.Ordinal) : new Dictionary<string, string>(tableKeys, StringComparer.Ordinal);
        foreach (var table in areas)
        {
            keys[table] = MapMusicNames.AreaKey;
        }

        return keys;
    }

    public PackClientResult Restore(string clientFolder, PackClientSettings? settings = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(clientFolder);
        settings ??= new PackClientSettings();
        var root = Path.GetFullPath(clientFolder);
        var state = ReadState(root, out var damaged);
        if (damaged)
        {
            throw new TranslatorException(TranslatorMessages.SkillsStateDamaged, Folder(root));
        }

        if (state is null)
        {
            return new PackClientResult([], 0, [], TranslatorMessages.Text(TranslatorMessages.SkillsNothing));
        }

        RequireClosed(settings);
        var backup = Snapshot(root, settings, ReasonSwitchOff, [.. ClientItems(root, settings, state.Files.Select(file => file.Name)), .. ChartItems(root), .. MetaItems(root, settings, includePack: false)]);
        return RestoreCore(root, settings) with { BackupId = backup?.Id };
    }

    private PackClientResult RestoreCore(string root, PackClientSettings settings)
    {
        var state = ReadState(root, out var damaged);
        if (damaged)
        {
            throw new TranslatorException(TranslatorMessages.SkillsStateDamaged, Folder(root));
        }

        if (state is null)
        {
            return new PackClientResult([], 0, [], TranslatorMessages.Text(TranslatorMessages.SkillsNothing));
        }

        var notes = new List<string>();
        var restored = new List<string>();
        var originals = Path.Combine(Folder(root), OriginalsName);
        try
        {
            foreach (var file in state.Files)
            {
                var dat = DataFile(root, file.Name, ".dat");
                var idx = DataFile(root, file.Name, ".idx");
                var datBackup = Path.Combine(originals, file.DatOriginal);
                var idxBackup = Path.Combine(originals, file.IdxOriginal);
                if (!File.Exists(datBackup) || !File.Exists(idxBackup))
                {
                    notes.Add(TranslatorMessages.Text(TranslatorMessages.RestoreBackupMissing, file.Name));
                    continue;
                }

                if (!string.Equals(HashOf(dat), file.DatOutput, StringComparison.Ordinal))
                {
                    notes.Add(TranslatorMessages.Text(TranslatorMessages.SkillsChangedSince, file.Name));
                    continue;
                }

                var originalHash = HashOf(datBackup)!;
                Copy(datBackup, dat);
                Copy(idxBackup, idx);
                if (settings.ServerCopyFolder is { Length: > 0 } server && string.Equals(HashOf(Path.Combine(server, file.Name)), file.DatOutput, StringComparison.Ordinal))
                {
                    Copy(datBackup, Path.Combine(server, file.Name));
                    Copy(idxBackup, Path.Combine(server, Path.GetFileName(idx)));
                }

                SyncTranslatorState(root, dat, originalHash);
                restored.Add(file.Name);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new TranslatorException(TranslatorMessages.WriteFailed, root, ex.Message);
        }

        foreach (var chart in state.Charts ?? [])
        {
            var target = ChartFile(root, chart.Name);
            var kept = Path.Combine(originals, chart.Original);
            if (!File.Exists(kept))
            {
                notes.Add(TranslatorMessages.Text(TranslatorMessages.RestoreBackupMissing, chart.Name));
                continue;
            }

            if (!string.Equals(HashOf(target), chart.Output, StringComparison.Ordinal))
            {
                notes.Add(TranslatorMessages.Text(TranslatorMessages.SkillsChangedSince, chart.Name));
                continue;
            }

            Copy(kept, target);
            restored.Add(chart.Name);
        }

        File.Delete(StatePath(root));
        if (Directory.Exists(originals))
        {
            Directory.Delete(originals, recursive: true);
        }

        return new PackClientResult(restored, 0, notes, TranslatorMessages.Text(TranslatorMessages.SkillsRestored, restored.Count));
    }

    public IReadOnlyList<PackBackup> ListBackups(string clientFolder)
    {
        ArgumentException.ThrowIfNullOrEmpty(clientFolder);
        var folder = Path.Combine(Folder(Path.GetFullPath(clientFolder)), BackupsName);
        var found = new List<PackBackup>();
        if (!Directory.Exists(folder))
        {
            return found;
        }

        foreach (var directory in Directory.EnumerateDirectories(folder))
        {
            var manifest = Path.Combine(directory, ManifestName);
            try
            {
                if (File.Exists(manifest) && JsonSerializer.Deserialize<PackBackup>(File.ReadAllBytes(manifest), Options) is { } backup && backup.Entries is not null)
                {
                    found.Add(backup);
                }
            }
            catch (JsonException)
            {
            }
        }

        return [.. found.OrderByDescending(backup => backup.CreatedUtc).ThenByDescending(backup => backup.Id, StringComparer.Ordinal)];
    }

    public PackClientResult RestoreBackup(string clientFolder, string id, PackClientSettings? settings = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(clientFolder);
        ArgumentException.ThrowIfNullOrEmpty(id);
        settings ??= new PackClientSettings();
        var root = Path.GetFullPath(clientFolder);
        var backup = ListBackups(root).FirstOrDefault(item => string.Equals(item.Id, id, StringComparison.Ordinal)) ?? throw new TranslatorException(TranslatorMessages.SkillsBackupMissing, id);
        var stored = Path.Combine(Folder(root), BackupsName, backup.Id, "files");
        var targets = backup.Entries.Select(entry => (Entry: entry, Target: TargetOf(root, settings, entry))).Where(item => item.Target is not null).ToList();
        var touchesClient = targets.Any(item => item.Entry.Kind != PackKind);
        if (touchesClient)
        {
            RequireClosed(settings);
        }

        var before = Snapshot(root, settings, ReasonRestore + " " + backup.Id, targets.Select(item => (item.Entry.Kind, item.Entry.Name, item.Target!)));
        var hadState = backup.Entries.Any(entry => entry.Kind == StateKind);
        var hasClient = backup.Entries.Any(entry => entry.Kind == ClientKind);
        try
        {
            foreach (var (entry, target) in targets)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(target!)!);
                Copy(Path.Combine(stored, entry.Stored), target!);
            }

            if (hasClient && !hadState)
            {
                File.Delete(StatePath(root));
                var originals = Path.Combine(Folder(root), OriginalsName);
                if (Directory.Exists(originals))
                {
                    Directory.Delete(originals, recursive: true);
                }
            }

            foreach (var (entry, target) in targets.Where(item => item.Entry.Kind == ClientKind && item.Entry.Name.EndsWith(".dat", StringComparison.OrdinalIgnoreCase)))
            {
                SyncTranslatorState(root, target!, HashOf(target!)!);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new TranslatorException(TranslatorMessages.WriteFailed, root, ex.Message);
        }

        return new PackClientResult([.. targets.Select(item => item.Entry.Name)], 0, [], TranslatorMessages.Text(TranslatorMessages.SkillsBackupRestored, backup.Id, targets.Count)) { BackupId = before?.Id };
    }

    private string? TargetOf(string root, PackClientSettings settings, PackBackupEntry entry) => entry.Kind switch
    {
        ClientKind => DataFile(root, entry.Name, Path.GetExtension(entry.Name)),
        ServerKind => settings.ServerCopyFolder is { Length: > 0 } server ? Path.Combine(server, entry.Name) : null,
        PackKind => settings.PackPath is { Length: > 0 } packPath ? packPath : null,
        StateKind => StatePath(root),
        _ => null,
    };

    private static List<(string Kind, string Name, string Path)> ClientItems(string root, PackClientSettings settings, IEnumerable<string> names)
    {
        var items = new List<(string Kind, string Name, string Path)>();
        foreach (var name in names)
        {
            var index = Path.ChangeExtension(name, ".idx");
            items.Add((ClientKind, name, DataFile(root, name, ".dat")));
            items.Add((ClientKind, index, DataFile(root, name, ".idx")));
            if (settings.ServerCopyFolder is { Length: > 0 } server)
            {
                items.Add((ServerKind, name, Path.Combine(server, name)));
                items.Add((ServerKind, index, Path.Combine(server, index)));
            }
        }

        return items;
    }

    private List<(string Kind, string Name, string Path)> MetaItems(string root, PackClientSettings settings, bool includePack)
    {
        var items = new List<(string Kind, string Name, string Path)> { (StateKind, StateName, StatePath(root)) };
        if (includePack && settings.PackPath is { Length: > 0 } packPath)
        {
            items.Add((PackKind, Path.GetFileName(packPath), packPath));
        }

        return items;
    }

    private static bool SamePackFile(string path, OverridePack pack) => File.Exists(path) && OverridePack.Load(path).SameAs(pack);

    private PackBackup? Snapshot(string root, PackClientSettings settings, string reason, IEnumerable<(string Kind, string Name, string Path)> items)
    {
        var existing = items.Where(item => File.Exists(item.Path)).DistinctBy(item => item.Path, StringComparer.OrdinalIgnoreCase).ToList();
        if (existing.Count == 0)
        {
            return null;
        }

        var now = settings.Now?.Invoke() ?? DateTime.UtcNow;
        var baseId = now.ToString("yyyyMMdd-HHmmssfff", System.Globalization.CultureInfo.InvariantCulture);
        var id = baseId;
        for (var attempt = 2; Directory.Exists(Path.Combine(Folder(root), BackupsName, id)); attempt++)
        {
            id = baseId + "-" + attempt.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        var folder = Path.Combine(Folder(root), BackupsName, id);
        var files = Path.Combine(folder, "files");
        var entries = new List<PackBackupEntry>();
        try
        {
            Directory.CreateDirectory(files);
            foreach (var (kind, name, path) in existing)
            {
                var storedName = kind + "-" + name;
                File.Copy(path, Path.Combine(files, storedName), overwrite: true);
                entries.Add(new PackBackupEntry(kind, name, storedName));
            }

            var backup = new PackBackup(id, now, reason, entries);
            File.WriteAllBytes(Path.Combine(folder, ManifestName), JsonSerializer.SerializeToUtf8Bytes(backup, Options));
            return backup;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            try
            {
                Directory.Delete(folder, recursive: true);
            }
            catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException)
            {
            }

            throw new TranslatorException(TranslatorMessages.BackupFailed, Path.GetFileName(root), ex.Message);
        }
    }

    private static List<(string Name, string Dat, string Idx)> Targets(string root)
    {
        var data = KrSourceCheck.DataPath(root);
        var found = new List<(string Name, string Dat, string Idx)>();
        foreach (var language in ClientLanguage.All.DistinctBy(language => language.TextFile, StringComparer.OrdinalIgnoreCase))
        {
            var dat = ClientFiles.Locate(Path.Combine(data, language.TextFile));
            var idx = ClientFiles.Locate(Path.Combine(data, language.IndexFile));
            if (dat is not null && idx is not null && KrSourceCheck.LooksLikeLibConfig(dat))
            {
                found.Add((Path.GetFileName(dat), dat, idx));
            }
        }

        return found;
    }

    private static string DataFile(string root, string name, string extension)
    {
        var path = Path.Combine(KrSourceCheck.DataPath(root), Path.ChangeExtension(name, extension));
        return ClientFiles.Locate(path) ?? path;
    }

    private static void SyncTranslatorState(string root, string datPath, string outputHash)
    {
        var state = TranslatorStateFile.Read(root, out var damaged);
        if (state is null || damaged)
        {
            return;
        }

        var key = Path.GetRelativePath(root, datPath).Replace('\\', '/');
        var index = -1;
        for (var i = 0; i < state.Files.Count; i++)
        {
            if (string.Equals(state.Files[i].Key, key, StringComparison.OrdinalIgnoreCase))
            {
                index = i;
            }
        }

        if (index < 0)
        {
            return;
        }

        var files = state.Files.ToList();
        files[index] = files[index] with { Output = outputHash };
        TranslatorStateFile.Write(root, state with { Files = files });
    }

    private void WriteState(string root, PackClientState state)
    {
        Directory.CreateDirectory(Folder(root));
        var path = StatePath(root);
        var temporary = path + TranslatorStateFile.StagedSuffix;
        File.WriteAllBytes(temporary, JsonSerializer.SerializeToUtf8Bytes(state, Options));
        File.Move(temporary, path, overwrite: true);
    }

    private static void RequireClosed(PackClientSettings settings)
    {
        if (settings.ClientRunning?.Invoke() == true)
        {
            throw new TranslatorException(TranslatorMessages.ClientRunning);
        }
    }

    private static void Copy(string from, string to)
    {
        var temporary = to + TranslatorStateFile.StagedSuffix;
        File.Copy(from, temporary, overwrite: true);
        File.Move(temporary, to, overwrite: true);
    }

    private static void Move(string from, string to) => File.Move(from, to, overwrite: true);

    private static string? HashOf(string path)
    {
        if (!File.Exists(path))
        {
            return null;
        }

        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }
}
