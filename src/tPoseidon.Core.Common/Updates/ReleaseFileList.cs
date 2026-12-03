using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace tPoseidon.Core.Common.Updates;

public sealed record ReleaseFile(string Path, long Bytes, string Sha256);

public sealed record ReleaseFileList(string Version, string Rid, IReadOnlyList<ReleaseFile> Files)
{
    public const string Schema = "tposeidon/release-files/1";

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public static byte[] Write(ReleaseFileList list)
    {
        ArgumentNullException.ThrowIfNull(list);
        var document = new FileListDocument(
            Schema,
            list.Version,
            list.Rid,
            list.Files.OrderBy(file => file.Path, StringComparer.Ordinal).Select(file => new FileDocument(file.Path, file.Bytes, file.Sha256)).ToList());
        return System.Text.Encoding.UTF8.GetBytes(JsonSerializer.Serialize(document, Options) + "\n");
    }

    public static ReleaseFileList Parse(ReadOnlySpan<byte> content)
    {
        FileListDocument? document;
        try
        {
            document = JsonSerializer.Deserialize<FileListDocument>(content, Options);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("The file list is not valid JSON.", ex);
        }

        if (document is null || document.Schema != Schema || string.IsNullOrWhiteSpace(document.Version) || string.IsNullOrWhiteSpace(document.Rid) || document.Files is null)
        {
            throw new InvalidDataException("The file list is not a tPoseidon release file list.");
        }

        return new ReleaseFileList(document.Version, document.Rid, ReadFiles(document.Files));
    }

    public static IReadOnlyList<ReleaseFile> ReadFiles(IEnumerable<FileDocument> documents)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var files = new List<ReleaseFile>();
        foreach (var file in documents)
        {
            if (file.Path is null || file.Sha256 is null || !IsSafePath(file.Path) || file.Bytes < 0 || !IsSha256(file.Sha256) || !seen.Add(file.Path))
            {
                throw new InvalidDataException($"The file list has an invalid or repeated entry ({file.Path}).");
            }

            files.Add(new ReleaseFile(file.Path, file.Bytes, file.Sha256.ToLowerInvariant()));
        }

        return files;
    }

    public static bool IsSafePath(string path)
    {
        if (path.Length == 0 || path.Contains('\\', StringComparison.Ordinal) || path.StartsWith('/') || path.EndsWith('/'))
        {
            return false;
        }

        return path.Split('/').All(part => part.Length > 0 && part is not ("." or "..") && !part.Contains(':', StringComparison.Ordinal));
    }

    public static string TopFolder(string path)
    {
        var slash = path.IndexOf('/', StringComparison.Ordinal);
        return slash < 0 ? path : path[..slash];
    }

    private static bool IsSha256(string text) => text.Length == 64 && text.All(Uri.IsHexDigit);

    internal sealed record FileListDocument(string Schema, string Version, string Rid, List<FileDocument> Files);

    public sealed record FileDocument(string Path, long Bytes, string Sha256);
}

public sealed record ReleaseDelta(IReadOnlyList<ReleaseFile> Changed, IReadOnlyList<string> Removed)
{
    public static ReleaseDelta Compute(ReleaseFileList previous, ReleaseFileList next)
    {
        ArgumentNullException.ThrowIfNull(previous);
        ArgumentNullException.ThrowIfNull(next);
        var before = previous.Files.ToDictionary(file => file.Path, StringComparer.Ordinal);
        var after = next.Files.ToDictionary(file => file.Path, StringComparer.Ordinal);
        var changed = next.Files
            .Where(file => !before.TryGetValue(file.Path, out var old) || old.Sha256 != file.Sha256 || old.Bytes != file.Bytes)
            .OrderBy(file => file.Path, StringComparer.Ordinal)
            .ToList();
        var removed = previous.Files.Where(file => !after.ContainsKey(file.Path)).Select(file => file.Path).Order(StringComparer.Ordinal).ToList();
        return new ReleaseDelta(changed, removed);
    }
}

public sealed record PatchDelta(string Path, string BaseSha256, long BaseBytes, long DeltaBytes);

public sealed record PatchInfo(string From, string To, string Rid, IReadOnlyList<string> Removed, IReadOnlyList<ReleaseFile> Changed, IReadOnlyList<PatchDelta>? Deltas = null)
{
    public const string Schema = "tposeidon/release-patch/1";
    public const string FileName = "patch.json";
    public const string DeltaFolder = ".deltas";
    public const string DeltaSuffix = ".zst";

    public IReadOnlyList<PatchDelta> DeltaList => Deltas ?? Array.Empty<PatchDelta>();

    public static string DeltaEntry(string path) => DeltaFolder + "/" + path + DeltaSuffix;

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public static byte[] Write(PatchInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        var document = new PatchDocument(
            Schema,
            info.From,
            info.To,
            info.Rid,
            info.Removed.ToList(),
            info.Changed.Select(file => new ReleaseFileList.FileDocument(file.Path, file.Bytes, file.Sha256)).ToList(),
            info.DeltaList.Select(delta => new DeltaDocument(delta.Path, delta.BaseSha256, delta.BaseBytes, delta.DeltaBytes)).ToList());
        return System.Text.Encoding.UTF8.GetBytes(JsonSerializer.Serialize(document, Options) + "\n");
    }

    public static PatchInfo Parse(ReadOnlySpan<byte> content)
    {
        PatchDocument? document;
        try
        {
            document = JsonSerializer.Deserialize<PatchDocument>(content, Options);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("The patch description is not valid JSON.", ex);
        }

        if (document is null || document.Schema != Schema || string.IsNullOrWhiteSpace(document.From) || string.IsNullOrWhiteSpace(document.To)
            || string.IsNullOrWhiteSpace(document.Rid) || document.Removed is null || document.Changed is null)
        {
            throw new InvalidDataException("The patch description is not a tPoseidon release patch.");
        }

        if (document.Removed.Any(path => path is null || !ReleaseFileList.IsSafePath(path)))
        {
            throw new InvalidDataException("The patch removes a file with an unsafe path.");
        }

        var changed = ReleaseFileList.ReadFiles(document.Changed);
        var changedPaths = changed.Select(file => file.Path).ToHashSet(StringComparer.Ordinal);
        var deltas = new List<PatchDelta>();
        foreach (var delta in document.Deltas ?? new List<DeltaDocument>())
        {
            if (delta.Path is null || delta.BaseSha256 is null || !ReleaseFileList.IsSafePath(delta.Path) || !changedPaths.Contains(delta.Path)
                || delta.BaseSha256.Length != 64 || !delta.BaseSha256.All(Uri.IsHexDigit) || delta.BaseBytes < 0 || delta.DeltaBytes < 0
                || deltas.Any(known => known.Path == delta.Path))
            {
                throw new InvalidDataException($"The patch has an invalid delta entry ({delta.Path}).");
            }

            deltas.Add(new PatchDelta(delta.Path, delta.BaseSha256.ToLowerInvariant(), delta.BaseBytes, delta.DeltaBytes));
        }

        return new PatchInfo(document.From, document.To, document.Rid, document.Removed, changed, deltas);
    }

    private sealed record DeltaDocument(string Path, string BaseSha256, long BaseBytes, long DeltaBytes);

    private sealed record PatchDocument(string Schema, string From, string To, string Rid, List<string> Removed, List<ReleaseFileList.FileDocument> Changed, List<DeltaDocument>? Deltas = null);
}

public static partial class PatchNames
{
    public static string Patch(string from, string to, string rid) => string.Create(CultureInfo.InvariantCulture, $"tposeidon-patch-{from}-to-{to}-{rid}.zip");

    public static string Files(string version, string rid) => string.Create(CultureInfo.InvariantCulture, $"tposeidon-{version}-{rid}-files.json");

    public static bool TryParsePatch(string name, out string from, out string to, out string rid)
    {
        var match = PatchPattern().Match(name);
        from = match.Success ? match.Groups["from"].Value : "";
        to = match.Success ? match.Groups["to"].Value : "";
        rid = match.Success ? match.Groups["rid"].Value : "";
        return match.Success;
    }

    [GeneratedRegex(@"^tposeidon-patch-(?<from>\d+\.\d+\.\d+(?:-[0-9A-Za-z.]+)?)-to-(?<to>\d+\.\d+\.\d+(?:-[0-9A-Za-z.]+)?)-(?<rid>[a-z]+-[a-z0-9]+)\.zip$", RegexOptions.CultureInvariant)]
    private static partial Regex PatchPattern();
}
