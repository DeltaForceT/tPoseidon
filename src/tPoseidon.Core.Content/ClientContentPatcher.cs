using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using tPoseidon.Core.Common;
using tPoseidon.Core.Common.Launcher;
using tPoseidon.Core.LibConfig;

namespace tPoseidon.Core.Content;

public sealed class ContentMergeException(string key, params string[] args) : Exception(key)
{
    public string Key { get; } = key;

    public IReadOnlyList<string> Args { get; } = args;

    public string Text(IContentMessageSource? source = null) => ContentMessages.Text(Key, Args, source);
}

public sealed record ClientContentLayout(string Root, string DataFolder, string MapFolder)
{
    public const string StateFolderName = PatchedClient.StateFolderName;

    public string StateFolder => Path.Combine(Root, StateFolderName);

    public string StateFile => Path.Combine(StateFolder, PatchedClient.StateFileName);

    public string OriginalsFolder => Path.Combine(StateFolder, PatchedClient.OriginalsFolderName);
}

public sealed record ContentStateFile(string Key, bool Created, string? Original, string Output);

public sealed record ContentState(int Schema, string RowsHash, IReadOnlyList<ContentPackEntry> Packs, IReadOnlyList<ContentStateFile> Files, IReadOnlyList<MergeNote> Notes);

public enum ContentOutcomeKind
{
    Nothing,
    UpToDate,
    Applied,
    Restored,
}

public sealed record ContentOutcome(ContentOutcomeKind Kind, IReadOnlyList<ContentPackEntry> Packs, int RowsAdded, int MapFiles, IReadOnlyList<MergeNote> Notes);

public static class ClientContentPatcher
{
    public const string StateFormat = "tposeidon-content-state";
    public const int StateVersion = 1;

    private const string StagedSuffix = ".tposeidon-new";
    private static readonly string[] LibConfigNames = ["libconfig.dat", "libconfig_eng.dat"];
    private static readonly JsonSerializerOptions StateOptions = new() { WriteIndented = true };

    public static ContentState? ReadState(ClientContentLayout layout, out bool damaged)
    {
        ArgumentNullException.ThrowIfNull(layout);
        damaged = false;
        if (!File.Exists(layout.StateFile)) return null;
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllBytes(layout.StateFile));
            var root = document.RootElement;
            if (root.GetProperty("format").GetString() != StateFormat || root.GetProperty("version").GetInt32() != StateVersion)
            {
                damaged = true;
                return null;
            }

            var packs = root.GetProperty("packs").EnumerateArray().Select(item => new ContentPackEntry(item.GetProperty("id").GetString()!, item.GetProperty("version").GetInt32())).ToList();
            var files = root.GetProperty("files").EnumerateArray()
                .Select(item => new ContentStateFile(item.GetProperty("key").GetString()!, item.GetProperty("created").GetBoolean(), item.TryGetProperty("original", out var original) && original.ValueKind == JsonValueKind.String ? original.GetString() : null, item.GetProperty("output").GetString()!))
                .ToList();
            var notes = root.GetProperty("notes").EnumerateArray()
                .Select(item => new MergeNote(item.GetProperty("pack").GetString()!, item.GetProperty("key").GetString()!, item.GetProperty("args").EnumerateArray().Select(arg => arg.GetString() ?? string.Empty).ToList()))
                .ToList();
            return new ContentState(root.GetProperty("schema").GetInt32(), root.GetProperty("rowsHash").GetString()!, packs, files, notes);
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or IOException)
        {
            damaged = true;
            return null;
        }
    }

    public static ContentState? CurrentState(ClientContentLayout layout, string rowsHash)
    {
        ArgumentNullException.ThrowIfNull(layout);
        var state = ReadState(layout, out _);
        return state is not null && string.Equals(state.RowsHash, rowsHash, StringComparison.Ordinal) && state.Files.All(file => string.Equals(HashOfFile(layout, file.Key), file.Output, StringComparison.Ordinal)) ? state : null;
    }

    public static ContentOutcome Apply(ClientContentLayout layout, ClientRowsFile? rows, Func<bool> clientRunning, Action<string>? progress = null)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(clientRunning);
        var state = ReadState(layout, out var damaged);
        var notes = new List<MergeNote>();
        if (damaged) notes.Add(new MergeNote(string.Empty, ContentMessages.MergeStateBad, []));
        if (rows is null) return state is null ? new ContentOutcome(ContentOutcomeKind.Nothing, [], 0, 0, notes) : Undo(layout, clientRunning, progress);
        var rowsHash = rows.Hash;
        if (state is not null && string.Equals(state.RowsHash, rowsHash, StringComparison.Ordinal) && state.Files.All(file => string.Equals(HashOfFile(layout, file.Key), file.Output, StringComparison.Ordinal)))
        {
            return new ContentOutcome(ContentOutcomeKind.UpToDate, state.Packs, 0, state.Files.Count(file => file.Key.StartsWith(MapPrefix(layout), StringComparison.OrdinalIgnoreCase)), [.. notes, .. state.Notes]);
        }

        if (clientRunning()) throw new ContentMergeException(ContentMessages.MergeClientRunning);
        if (state is not null)
        {
            foreach (var pack in rows.Packs)
            {
                if (state.Packs.FirstOrDefault(old => string.Equals(old.Id, pack.Id, StringComparison.Ordinal)) is { } before && pack.Version < before.Version)
                {
                    notes.Add(new MergeNote(pack.Id, ContentMessages.MergeVersionLower, [pack.Id, Number(pack.Version), Number(before.Version)]));
                }
            }
        }

        progress?.Invoke(ContentMessages.Text(ContentMessages.MergeApplying));
        var run = new Run(layout, state);
        var outputs = new List<Output>();
        var rowsAdded = 0;
        var libconfigs = LibConfigPaths(layout);
        if (rows.Tables.Count > 0 && libconfigs.Count == 0) throw new ContentMergeException(ContentMessages.MergeNoLibConfig);
        var refusedPacks = new HashSet<string>(StringComparer.Ordinal);
        var fashion = BuildFashion(layout, run, rows, refusedPacks, notes);
        if (refusedPacks.Count > 0)
        {
            rows = rows with
            {
                RecordedHash = rowsHash,
                Tables = rows.Tables.Where(table => !refusedPacks.Contains(table.Pack)).ToList(),
                RowLikes = rows.RowLikes.Where(like => !refusedPacks.Contains(like.Pack)).ToList(),
                MapRecipes = rows.MapRecipes.Where(recipe => !refusedPacks.Contains(recipe.Pack)).ToList(),
            };
        }

        if (rows.Tables.Count > 0)
        {
            var cache = new Dictionary<string, (RowsMergeResult Merge, byte[] Dat, byte[] Idx)>(StringComparer.Ordinal);
            foreach (var dat in libconfigs)
            {
                var pristine = run.Pristine(run.KeyOf(dat));
                if (pristine is null) continue;
                var pristineHash = MapRecipeApplier.HashOf(pristine);
                if (!cache.TryGetValue(pristineHash, out var result))
                {
                    byte[] xml;
                    try
                    {
                        xml = LibConfigDatDecryptor.Decrypt(pristine);
                    }
                    catch (Exception ex) when (ex is InvalidDataException or ArgumentException)
                    {
                        throw new ContentMergeException(ContentMessages.MergeFileDamaged, Path.GetFileName(dat), ex.Message);
                    }

                    var merge = ClientRowsMerger.Merge(xml, rows);
                    if (merge.RowsAdded == 0 && merge.TablesAdded == 0 && merge.RowsChanged == 0)
                    {
                        cache[pristineHash] = (merge, [], []);
                        foreach (var note in merge.Refused) refusedPacks.Add(note.Pack);
                        notes.AddRange(merge.Refused.Select(note => new MergeNote(note.Pack, ContentMessages.MergePackRefused, [note.Pack, note.Message()])));
                        continue;
                    }

                    var encoded = LibConfigDatEncryptor.Encode(merge.Xml);
                    Verify(Path.GetFileName(dat), encoded, merge.Xml);
                    cache[pristineHash] = result = (merge, encoded.Dat, encoded.Idx);
                    foreach (var note in merge.Refused) refusedPacks.Add(note.Pack);
                    notes.AddRange(merge.Refused.Select(note => new MergeNote(note.Pack, ContentMessages.MergePackRefused, [note.Pack, note.Message()])));
                }

                if (result.Dat.Length == 0) continue;
                rowsAdded = Math.Max(rowsAdded, result.Merge.RowsAdded + result.Merge.RowsChanged);
                outputs.Add(new Output(run.KeyOf(dat), result.Dat, false));
                var idx = Path.ChangeExtension(dat, ".idx");
                outputs.Add(new Output(run.KeyOf(idx), result.Idx, false));
            }
        }

        outputs.AddRange(fashion.Where(item => !refusedPacks.Contains(item.Pack)).Select(item => item.Output));
        var appliedPacks = rows.Packs.Select(pack => pack.Id).Where(id => !refusedPacks.Contains(id)).ToList();
        var recipes = new List<MapRecipe>();
        foreach (var item in rows.MapRecipes)
        {
            if (refusedPacks.Contains(item.Pack) || MapRecipeFormats.IsFashion(MapRecipeParser.FormatOf(item.Json))) continue;
            var parsed = MapRecipeParser.Parse(item.Pack, item.Json);
            if (parsed.Recipe is null)
            {
                notes.Add(new MergeNote(item.Pack, ContentMessages.MergeRecipeRefused, [item.Pack, MapRecipeParser.FormatOf(item.Json), ContentMessages.Text(parsed.Key!, parsed.Args)]));
                continue;
            }

            recipes.Add(parsed.Recipe);
        }

        var mapFiles = 0;
        if (recipes.Count > 0)
        {
            var result = MapRecipeApplier.Apply(recipes, name => run.Pristine(run.MapKey(name)));
            foreach (var refusal in result.Refusals) notes.Add(new MergeNote(refusal.Pack, ContentMessages.MergeRecipeRefused, [refusal.Pack, refusal.Recipe, refusal.Message()]));
            foreach (var (name, bytes) in result.Files)
            {
                outputs.Add(new Output(run.MapKey(name), bytes, result.Created.Contains(name)));
                mapFiles++;
            }
        }

        Write(layout, run, state, outputs, rows, notes, appliedPacks);
        var applied = rows.Packs.Where(pack => appliedPacks.Contains(pack.Id)).ToList();
        return new ContentOutcome(ContentOutcomeKind.Applied, applied, rowsAdded, mapFiles, notes);
    }

    public static ContentOutcome Undo(ClientContentLayout layout, Func<bool> clientRunning, Action<string>? progress = null)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(clientRunning);
        var state = ReadState(layout, out _);
        if (state is null)
        {
            DeleteStateFolder(layout);
            return new ContentOutcome(ContentOutcomeKind.Nothing, [], 0, 0, []);
        }

        if (clientRunning()) throw new ContentMergeException(ContentMessages.MergeClientRunning);
        progress?.Invoke(ContentMessages.Text(ContentMessages.MergeRestoring));
        var run = new Run(layout, state);
        var notes = new List<MergeNote>();
        var plan = new List<(ContentStateFile File, byte[]? Original)>();
        foreach (var file in state.Files)
        {
            var path = Path.Combine(layout.Root, file.Key.Replace('/', Path.DirectorySeparatorChar));
            var current = HashOfFile(layout, file.Key);
            if (!string.Equals(current, file.Output, StringComparison.Ordinal) && !(current is null && !file.Created))
            {
                notes.Add(new MergeNote(string.Empty, ContentMessages.MergeUndoSkipped, [file.Key]));
                continue;
            }

            plan.Add((file, file.Created ? null : run.Original(file)));
        }

        try
        {
            foreach (var (file, original) in plan)
            {
                var path = Path.Combine(layout.Root, file.Key.Replace('/', Path.DirectorySeparatorChar));
                if (original is null)
                {
                    if (File.Exists(path)) File.Delete(path);
                    DropEmptyFolder(layout, path);
                }
                else
                {
                    ReplaceFile(path, original);
                }
            }

            DeleteStateFolder(layout);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new ContentMergeException(ContentMessages.MergeWriteFailed, layout.Root, ex.Message);
        }

        return new ContentOutcome(ContentOutcomeKind.Restored, [], 0, plan.Count(item => item.File.Key.StartsWith(MapPrefix(layout), StringComparison.OrdinalIgnoreCase)), notes);
    }

    private static List<(string Pack, Output Output)> BuildFashion(ClientContentLayout layout, Run run, ClientRowsFile rows, HashSet<string> refusedPacks, List<MergeNote> notes)
    {
        var made = new List<(string Pack, Output Output)>();
        var keys = new SortedSet<uint>();
        var placed = new HashSet<string>(StringComparer.Ordinal);
        foreach (var group in rows.MapRecipes.Where(item => MapRecipeFormats.IsFashion(MapRecipeParser.FormatOf(item.Json))).GroupBy(item => item.Pack, StringComparer.Ordinal))
        {
            var files = new Dictionary<string, Output>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in group)
            {
                var parsed = MapRecipeParser.Parse(item.Pack, item.Json);
                var (key, args, subject) = (parsed.Key, parsed.Args, MapRecipeParser.FormatOf(item.Json));
                if (parsed.Recipe is FashionPlacesRecipe places)
                {
                    places.Keys.ToList().ForEach(place => keys.Add(place));
                    placed.Add(item.Pack);
                }

                if (parsed.Recipe is FashionRecipe recipe)
                {
                    subject = recipe.Output;
                    try
                    {
                        var target = run.KeyOf(Path.Combine(layout.DataFolder, FashionFiles.FolderName, recipe.Pack, recipe.Output));
                        files[recipe.RelativePath] = new Output(target, FashionRecipes.Build(recipe, name => run.DataFile(name)), true);
                    }
                    catch (MapPatchException ex)
                    {
                        (key, args) = (ex.Key, ex.Args);
                    }
                }

                if (key is null) continue;
                refusedPacks.Add(item.Pack);
                notes.Add(new MergeNote(item.Pack, ContentMessages.MergeFashionRefused, [item.Pack, subject, ContentMessages.Text(key, args)]));
                break;
            }

            if (!refusedPacks.Contains(group.Key)) made.AddRange(files.Values.Select(output => (group.Key, output)));
        }

        placed.ExceptWith(refusedPacks);
        if (placed.Count > 0)
        {
            try
            {
                var built = FashionPlaces.Build(keys, run.DataFile).Select(item => (placed.First(), new Output(run.KeyOf(ClientFiles.Locate(Path.Combine(layout.DataFolder, item.Name["data/".Length..].Replace('/', Path.DirectorySeparatorChar)))!), item.Bytes, false))).ToList();
                made.AddRange(built);
            }
            catch (MapPatchException ex)
            {
                foreach (var pack in placed)
                {
                    refusedPacks.Add(pack);
                    notes.Add(new MergeNote(pack, ContentMessages.MergeFashionRefused, [pack, FashionPlacesRecipe.FileName, ContentMessages.Text(ex.Key, ex.Args)]));
                }
            }
        }

        var present = made.Select(item => FashionFiles.KeyOf(FashionFiles.PathOf(item.Pack, Path.GetFileName(item.Output.Key)))).ToHashSet(StringComparer.Ordinal);
        foreach (var table in rows.Tables)
        {
            foreach (var row in table.Rows)
            {
                if (refusedPacks.Contains(table.Pack)) break;
                if (row.Values.FirstOrDefault(value => FashionFiles.IsCustom(value) && !present.Contains(FashionFiles.KeyOf(value))) is not { } missing) continue;
                refusedPacks.Add(table.Pack);
                notes.Add(new MergeNote(table.Pack, ContentMessages.MergePackRefused, [table.Pack, ContentMessages.Text(ContentMessages.MergeCustomFileMissing, [row.GetValueOrDefault("ID", string.Empty), missing])]));
            }
        }

        return made.Where(item => !refusedPacks.Contains(item.Pack)).ToList();
    }

    private sealed record Output(string Key, byte[] Bytes, bool Created);

    private sealed class Run(ClientContentLayout layout, ContentState? state)
    {
        private readonly Dictionary<string, byte[]?> _pristine = new(StringComparer.OrdinalIgnoreCase);

        public string KeyOf(string path) => Path.GetRelativePath(layout.Root, path).Replace('\\', '/');

        public string MapKey(string name) => KeyOf(ClientFiles.Locate(Path.Combine(layout.MapFolder, name)) ?? Path.Combine(layout.MapFolder, name));

        public byte[]? DataFile(string name)
        {
            var path = Path.Combine(layout.DataFolder, name["data/".Length..].Replace('/', Path.DirectorySeparatorChar));
            return ClientFiles.Locate(path) is { } found ? Pristine(KeyOf(found)) : null;
        }

        public byte[]? Pristine(string key)
        {
            if (_pristine.TryGetValue(key, out var cached)) return cached;
            var entry = state?.Files.FirstOrDefault(file => string.Equals(file.Key, key, StringComparison.OrdinalIgnoreCase));
            var path = Path.Combine(layout.Root, key.Replace('/', Path.DirectorySeparatorChar));
            var current = File.Exists(path) ? File.ReadAllBytes(path) : null;
            byte[]? result;
            if (entry is not null && ((current is not null && string.Equals(MapRecipeApplier.HashOf(current), entry.Output, StringComparison.Ordinal)) || (current is null && !entry.Created)))
            {
                result = entry.Created ? null : Original(entry);
            }
            else if (entry is not null && entry.Created && current is null)
            {
                result = null;
            }
            else
            {
                result = current;
            }

            _pristine[key] = result;
            return result;
        }

        public byte[] Original(ContentStateFile entry)
        {
            var path = Path.Combine(layout.OriginalsFolder, entry.Key.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(path)) throw new ContentMergeException(ContentMessages.MergeOriginalDamaged, entry.Key);
            var bytes = File.ReadAllBytes(path);
            if (!string.Equals(MapRecipeApplier.HashOf(bytes), entry.Original, StringComparison.Ordinal)) throw new ContentMergeException(ContentMessages.MergeOriginalDamaged, entry.Key);
            return bytes;
        }

        public bool HoldsValidOriginal(string key)
        {
            var entry = state?.Files.FirstOrDefault(file => string.Equals(file.Key, key, StringComparison.OrdinalIgnoreCase));
            if (entry is null || entry.Created) return false;
            var path = Path.Combine(layout.Root, key.Replace('/', Path.DirectorySeparatorChar));
            return File.Exists(path) && string.Equals(HashOfFile(layout, key), entry.Output, StringComparison.Ordinal);
        }
    }

    private static void Write(ClientContentLayout layout, Run run, ContentState? old, List<Output> outputs, ClientRowsFile rows, List<MergeNote> notes, List<string> appliedPacks)
    {
        var staged = new List<string>();
        var swapped = new List<(string Path, byte[]? Before)>();
        try
        {
            var files = new List<ContentStateFile>();
            foreach (var output in outputs)
            {
                var path = FullPath(layout, output.Key);
                var pristine = output.Created ? null : run.Pristine(output.Key);
                string? originalHash = null;
                if (pristine is not null)
                {
                    originalHash = MapRecipeApplier.HashOf(pristine);
                    if (!run.HoldsValidOriginal(output.Key)) AtomicWrite(Path.Combine(layout.OriginalsFolder, output.Key.Replace('/', Path.DirectorySeparatorChar)), pristine);
                }
                else if (!output.Created)
                {
                    continue;
                }

                files.Add(new ContentStateFile(output.Key, output.Created || pristine is null, originalHash, MapRecipeApplier.HashOf(output.Bytes)));
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                var temporary = path + StagedSuffix;
                File.WriteAllBytes(temporary, output.Bytes);
                staged.Add(temporary);
            }

            var dropped = old?.Files.Where(file => !files.Any(item => string.Equals(item.Key, file.Key, StringComparison.OrdinalIgnoreCase))).ToList() ?? [];
            var restores = new List<(string Path, byte[]? Bytes)>();
            foreach (var file in dropped)
            {
                var path = FullPath(layout, file.Key);
                if (!string.Equals(HashOfFile(layout, file.Key), file.Output, StringComparison.Ordinal)) continue;
                restores.Add((path, file.Created ? null : run.Original(file)));
            }

            foreach (var item in files.Zip(staged, (file, temporary) => (file, temporary)))
            {
                var path = FullPath(layout, item.file.Key);
                swapped.Add((path, File.Exists(path) ? File.ReadAllBytes(path) : null));
                File.Move(item.temporary, path, overwrite: true);
            }

            staged.Clear();
            foreach (var (path, bytes) in restores)
            {
                swapped.Add((path, File.Exists(path) ? File.ReadAllBytes(path) : null));
                if (bytes is null)
                {
                    if (File.Exists(path)) File.Delete(path);
                    DropEmptyFolder(layout, path);
                }
                else
                {
                    ReplaceFile(path, bytes);
                }
            }

            var state = new ContentState(ContentRelease.CurrentSchema, rows.Hash, rows.Packs.Where(pack => appliedPacks.Contains(pack.Id)).ToList(), files, notes.Where(note => note.Pack.Length > 0).ToList());
            AtomicWrite(layout.StateFile, Encoding.UTF8.GetBytes(Serialize(state)));
            if (files.Count == 0 && notes.Count == 0 && old is not null) DeleteStateFolder(layout);
            PruneOriginals(layout, files);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            foreach (var path in staged.Where(File.Exists)) TryDelete(path);
            foreach (var (path, before) in Enumerable.Reverse(swapped))
            {
                try
                {
                    if (before is null) File.Delete(path);
                    else ReplaceFile(path, before);
                }
                catch (Exception undo) when (undo is IOException or UnauthorizedAccessException)
                {
                }
            }

            throw new ContentMergeException(ContentMessages.MergeWriteFailed, layout.Root, ex.Message);
        }
    }

    private static void PruneOriginals(ClientContentLayout layout, IReadOnlyList<ContentStateFile> files)
    {
        if (!Directory.Exists(layout.OriginalsFolder)) return;
        var keep = files.Select(file => Path.GetFullPath(Path.Combine(layout.OriginalsFolder, file.Key.Replace('/', Path.DirectorySeparatorChar)))).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var path in Directory.EnumerateFiles(layout.OriginalsFolder, "*", SearchOption.AllDirectories))
        {
            if (!keep.Contains(Path.GetFullPath(path))) File.Delete(path);
        }
    }

    private static string Serialize(ContentState state)
    {
        using var stream = new MemoryStream();
        using (var json = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
        {
            json.WriteStartObject();
            json.WriteString("format", StateFormat);
            json.WriteNumber("version", StateVersion);
            json.WriteNumber("schema", state.Schema);
            json.WriteString("rowsHash", state.RowsHash);
            json.WriteStartArray("packs");
            foreach (var pack in state.Packs)
            {
                json.WriteStartObject();
                json.WriteString("id", pack.Id);
                json.WriteNumber("version", pack.Version);
                json.WriteEndObject();
            }

            json.WriteEndArray();
            json.WriteStartArray("files");
            foreach (var file in state.Files)
            {
                json.WriteStartObject();
                json.WriteString("key", file.Key);
                json.WriteBoolean("created", file.Created);
                if (file.Original is not null) json.WriteString("original", file.Original);
                json.WriteString("output", file.Output);
                json.WriteEndObject();
            }

            json.WriteEndArray();
            json.WriteStartArray("notes");
            foreach (var note in state.Notes)
            {
                json.WriteStartObject();
                json.WriteString("pack", note.Pack);
                json.WriteString("key", note.Key);
                json.WriteStartArray("args");
                foreach (var arg in note.Args) json.WriteStringValue(arg);
                json.WriteEndArray();
                json.WriteEndObject();
            }

            json.WriteEndArray();
            json.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static List<string> LibConfigPaths(ClientContentLayout layout)
    {
        var paths = new List<string>();
        foreach (var name in LibConfigNames)
        {
            if (ClientFiles.Locate(Path.Combine(layout.DataFolder, name)) is { } found) paths.Add(found);
        }

        return paths;
    }

    private static void Verify(string name, LibConfigEncoded encoded, byte[] xml)
    {
        try
        {
            var plain = LibConfigDatDecryptor.Decrypt(encoded.Dat);
            var padded = LibConfigDatEncryptor.PadLines(xml);
            if (!plain.AsSpan().SequenceEqual(xml) || encoded.Dat.Length != padded.Length + 1) throw new ContentMergeException(ContentMessages.MergeVerifyFailed, name);
            var tables = 0;
            var at = 0;
            var marker = "\t<TABLE name="u8;
            while (at < encoded.Idx.Length)
            {
                var end = Array.IndexOf(encoded.Idx, (byte)0, at);
                if (end < 0 || end + 5 > encoded.Idx.Length) throw new ContentMergeException(ContentMessages.MergeVerifyFailed, name);
                var offset = (int)System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(encoded.Idx.AsSpan(end + 1)) - 1;
                if (offset < 0 || offset + marker.Length > padded.Length || !padded.AsSpan(offset, marker.Length).SequenceEqual(marker)) throw new ContentMergeException(ContentMessages.MergeVerifyFailed, name);
                tables++;
                at = end + 5;
            }

            if (tables != encoded.TableCount) throw new ContentMergeException(ContentMessages.MergeVerifyFailed, name);
        }
        catch (Exception ex) when (ex is InvalidDataException or ArgumentException)
        {
            throw new ContentMergeException(ContentMessages.MergeVerifyFailed, name);
        }
    }

    private static string? HashOfFile(ClientContentLayout layout, string key)
    {
        var path = FullPath(layout, key);
        if (!File.Exists(path)) return null;
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    private static string FullPath(ClientContentLayout layout, string key) => Path.Combine(layout.Root, key.Replace('/', Path.DirectorySeparatorChar));

    private static string MapPrefix(ClientContentLayout layout) => Path.GetRelativePath(layout.Root, layout.MapFolder).Replace('\\', '/') + "/";

    private static void AtomicWrite(string path, byte[] bytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + StagedSuffix;
        File.WriteAllBytes(temporary, bytes);
        File.Move(temporary, path, overwrite: true);
    }

    private static void ReplaceFile(string path, byte[] bytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + StagedSuffix;
        File.WriteAllBytes(temporary, bytes);
        File.Move(temporary, path, overwrite: true);
    }

    private static void DeleteStateFolder(ClientContentLayout layout)
    {
        if (Directory.Exists(layout.StateFolder)) Directory.Delete(layout.StateFolder, recursive: true);
    }

    private static void DropEmptyFolder(ClientContentLayout layout, string file)
    {
        var custom = Path.GetFullPath(Path.Combine(layout.DataFolder, FashionFiles.FolderName));
        for (var folder = Path.GetDirectoryName(Path.GetFullPath(file)); folder is not null && folder.StartsWith(custom, StringComparison.OrdinalIgnoreCase) && Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any(); folder = Path.GetDirectoryName(folder)) Directory.Delete(folder);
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

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);
}
