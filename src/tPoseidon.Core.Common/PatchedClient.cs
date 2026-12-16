using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text.Json;

namespace tPoseidon.Core.Common;

public static class PatchedClient
{
    public const string StateFolderName = ".tposeidon-content";
    public const string StateFileName = "state.json";
    public const string OriginalsFolderName = "originals";
    public const string GameStateFolderName = ".tposeidon-game";

    private const int DeepestFolder = 4;

    private static readonly ConcurrentDictionary<string, (long Length, long Ticks, Dictionary<string, PatchedFile> Files)> States = new(StringComparer.OrdinalIgnoreCase);
    private static readonly ConcurrentDictionary<string, (long Length, long Ticks, string Hash)> Hashes = new(StringComparer.OrdinalIgnoreCase);

    private sealed record PatchedFile(bool Created, string Output);

    public static string? Original(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        var full = Path.GetFullPath(path);
        if (RootOf(full) is not { } root) return path;
        var key = Path.GetRelativePath(root, full).Replace('\\', '/');
        if (!StateOf(root).TryGetValue(key, out var entry) || !string.Equals(HashOf(full), entry.Output, StringComparison.OrdinalIgnoreCase)) return path;
        if (entry.Created) return null;
        var original = Path.Combine(root, StateFolderName, OriginalsFolderName, key.Replace('/', Path.DirectorySeparatorChar));
        return File.Exists(original) ? original : path;
    }

    public static string? OriginalAs(string path, string asPath)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentException.ThrowIfNullOrEmpty(asPath);
        var full = Path.GetFullPath(asPath);
        if (RootOf(full) is not { } root) return null;
        var key = Path.GetRelativePath(root, full).Replace('\\', '/');
        if (!StateOf(root).TryGetValue(key, out var entry) || !string.Equals(HashOf(Path.GetFullPath(path)), entry.Output, StringComparison.OrdinalIgnoreCase)) return null;
        if (entry.Created) return null;
        var original = Path.Combine(root, StateFolderName, OriginalsFolderName, key.Replace('/', Path.DirectorySeparatorChar));
        return File.Exists(original) ? original : null;
    }

    public static string? GameOriginal(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        var full = Path.GetFullPath(path);
        var folder = Path.GetDirectoryName(full);
        for (var depth = 0; depth < DeepestFolder && !string.IsNullOrEmpty(folder); depth++)
        {
            var state = Path.Combine(folder, GameStateFolderName, StateFileName);
            if (File.Exists(state)) return GameOriginalIn(folder, state, full);
            folder = Path.GetDirectoryName(folder);
        }

        return null;
    }

    private static string? GameOriginalIn(string root, string state, string full)
    {
        var name = Path.GetFileName(full);
        var hash = default(string);
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllBytes(state));
            foreach (var item in document.RootElement.GetProperty("files").EnumerateArray())
            {
                var data = item.GetProperty("name").GetString() ?? string.Empty;
                var isDat = string.Equals(data, name, StringComparison.OrdinalIgnoreCase);
                var isIdx = string.Equals(Path.ChangeExtension(data, ".idx"), name, StringComparison.OrdinalIgnoreCase);
                if (!isDat && !isIdx) continue;
                hash ??= HashOf(full);
                var output = item.GetProperty(isDat ? "datOutput" : "idxOutput").GetString() ?? string.Empty;
                if (!string.Equals(hash, output, StringComparison.OrdinalIgnoreCase)) continue;
                var original = Path.Combine(root, GameStateFolderName, OriginalsFolderName, item.GetProperty(isDat ? "datOriginal" : "idxOriginal").GetString() ?? string.Empty);
                return File.Exists(original) ? original : null;
            }
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or IOException)
        {
            return null;
        }

        return null;
    }

    public static string? Locate(string path) => ClientFiles.Locate(path) is { } found ? Original(found) ?? ClientFiles.LocateAlias(path) : null;

    private static string? RootOf(string file)
    {
        var folder = Path.GetDirectoryName(file);
        for (var depth = 0; depth < DeepestFolder && !string.IsNullOrEmpty(folder); depth++)
        {
            if (File.Exists(Path.Combine(folder, StateFolderName, StateFileName))) return folder;
            folder = Path.GetDirectoryName(folder);
        }

        return null;
    }

    private static Dictionary<string, PatchedFile> StateOf(string root)
    {
        var info = new FileInfo(Path.Combine(root, StateFolderName, StateFileName));
        if (!info.Exists) return [];
        if (States.TryGetValue(root, out var known) && known.Length == info.Length && known.Ticks == info.LastWriteTimeUtc.Ticks) return known.Files;
        var files = new Dictionary<string, PatchedFile>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllBytes(info.FullName));
            foreach (var item in document.RootElement.GetProperty("files").EnumerateArray())
            {
                files[item.GetProperty("key").GetString() ?? string.Empty] = new PatchedFile(item.GetProperty("created").GetBoolean(), item.GetProperty("output").GetString() ?? string.Empty);
            }
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or IOException)
        {
            files.Clear();
        }

        States[root] = (info.Length, info.LastWriteTimeUtc.Ticks, files);
        return files;
    }

    private static string HashOf(string path)
    {
        var info = new FileInfo(path);
        if (!info.Exists) return string.Empty;
        if (Hashes.TryGetValue(path, out var known) && known.Length == info.Length && known.Ticks == info.LastWriteTimeUtc.Ticks) return known.Hash;
        using var stream = File.OpenRead(path);
        var hash = Convert.ToHexString(SHA256.HashData(stream));
        Hashes[path] = (info.Length, info.LastWriteTimeUtc.Ticks, hash);
        return hash;
    }
}
