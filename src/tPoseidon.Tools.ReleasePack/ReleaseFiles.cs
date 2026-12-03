using System.Formats.Tar;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using tPoseidon.Core.Common.Updates;

namespace tPoseidon.Tools.ReleasePack;

internal static class ReleaseFiles
{
    public static ReleaseFileList FromPackage(string version, string rid, PackageResult package)
    {
        ArgumentNullException.ThrowIfNull(package);
        return new ReleaseFileList(version, rid, StripTop(package.Entries));
    }

    public static string FileNameFor(string version, string rid) => PatchNames.Files(version, rid);

    public static async Task<PackageResult> BuildPatchAsync(PackageResult package, string packageTop, PreviousRelease release, ReleaseFileList next, string output, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(release);
        ArgumentNullException.ThrowIfNull(next);
        var previous = release.List;
        if (package.Sources is null)
        {
            throw new InvalidOperationException("The package has no recorded sources to build a patch from.");
        }

        var delta = ReleaseDelta.Compute(previous, next);
        var deltas = PatchDeltas.Plan(release, delta, package, packageTop, ct);
        var name = PatchNames.Patch(previous.Version, next.Version, next.Rid);
        var top = name[..^".zip".Length];
        var sources = package.Sources.ToDictionary(source => source.Entry, StringComparer.Ordinal);
        var path = Path.Combine(output, name);
        IReadOnlyList<PackageEntry> entries;
        using (var archive = new PackageArchive(path, zip: true, comment: $"{ReleaseManifest.Product} patch {previous.Version} to {next.Version}", CompressionLevel.Optimal))
        {
            foreach (var file in delta.Changed)
            {
                if (deltas.TryGetValue(file.Path, out var planned))
                {
                    archive.AddBytes(top + "/" + PatchInfo.DeltaEntry(file.Path), planned.Content, PackageArchive.RegularMode);
                    continue;
                }

                var source = sources[packageTop + "/" + file.Path];
                if (source.SourcePath is not null)
                {
                    archive.AddFile(source.SourcePath, top + "/" + file.Path, source.Mode);
                }
                else
                {
                    archive.AddText(top + "/" + file.Path, source.Text ?? "", source.Mode);
                }
            }

            var info = new PatchInfo(previous.Version, next.Version, next.Rid, delta.Removed, delta.Changed, deltas.Values.Select(planned => planned.Info).OrderBy(item => item.Path, StringComparer.Ordinal).ToList());
            archive.AddText(top + "/" + PatchInfo.FileName, System.Text.Encoding.UTF8.GetString(PatchInfo.Write(info)), PackageArchive.RegularMode);
            entries = archive.Entries;
        }

        return new PackageResult(path, new FileInfo(path).Length, await PackageTools.HashOfAsync(path, ct).ConfigureAwait(false), entries);
    }

    public static IReadOnlyList<PreviousRelease> LoadPrevious(string location, string rid)
    {
        var found = new List<PreviousRelease>();
        if (Directory.Exists(location))
        {
            var lists = new List<ReleaseFileList>();
            foreach (var file in Directory.EnumerateFiles(location, "tposeidon-*-" + rid + "-files.json").Order(StringComparer.Ordinal))
            {
                lists.Add(ReleaseFileList.Parse(File.ReadAllBytes(file)));
            }

            if (lists.Count == 0)
            {
                foreach (var file in Directory.EnumerateFiles(location, "tposeidon-*-manifest.json").Order(StringComparer.Ordinal))
                {
                    lists.Add(FromManifest(file, rid));
                }
            }

            return lists.Select(list => new PreviousRelease(list, ArchiveIn(location, list.Version, rid))).ToList();
        }

        if (!File.Exists(location))
        {
            throw new InvalidDataException($"The previous release {location} does not exist.");
        }

        var directory = Path.GetDirectoryName(Path.GetFullPath(location)) ?? "";
        if (location.EndsWith("-files.json", StringComparison.Ordinal))
        {
            var list = ReleaseFileList.Parse(File.ReadAllBytes(location));
            found.Add(new PreviousRelease(list, ArchiveIn(directory, list.Version, rid)));
        }
        else if (location.EndsWith("-manifest.json", StringComparison.Ordinal))
        {
            var list = FromManifest(location, rid);
            found.Add(new PreviousRelease(list, ArchiveIn(directory, list.Version, rid)));
        }
        else
        {
            found.Add(new PreviousRelease(FromArchive(location, rid), location));
        }

        return found;
    }

    public static IReadOnlyDictionary<string, byte[]> ReadFromArchive(string archive, IReadOnlySet<string> paths)
    {
        var found = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        if (paths.Count == 0)
        {
            return found;
        }

        if (archive.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            using var zip = ZipFile.OpenRead(archive);
            foreach (var entry in zip.Entries)
            {
                if (WantedPath(entry.FullName, paths) is { } path)
                {
                    using var stream = entry.Open();
                    using var memory = new MemoryStream();
                    stream.CopyTo(memory);
                    found[path] = memory.ToArray();
                }
            }

            return found;
        }

        using var file = File.OpenRead(archive);
        using var gzip = new GZipStream(file, CompressionMode.Decompress);
        using var tar = new TarReader(gzip);
        while (tar.GetNextEntry() is { } entry)
        {
            if (entry.DataStream is { } stream && WantedPath(entry.Name, paths) is { } path)
            {
                using var memory = new MemoryStream();
                stream.CopyTo(memory);
                found[path] = memory.ToArray();
            }
        }

        return found;
    }

    private static string? WantedPath(string entryName, IReadOnlySet<string> paths)
    {
        var slash = entryName.IndexOf('/', StringComparison.Ordinal);
        if (slash <= 0)
        {
            return null;
        }

        var path = entryName[(slash + 1)..];
        return paths.Contains(path) ? path : null;
    }

    private static string? ArchiveIn(string directory, string version, string rid)
    {
        foreach (var extension in new[] { ".zip", ".tar.gz" })
        {
            var candidate = Path.Combine(directory, $"tposeidon-{version}-{rid}{extension}");
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }

    public static ReleaseFileList FromManifest(string manifestPath, string rid)
    {
        using var document = JsonDocument.Parse(File.ReadAllBytes(manifestPath));
        var root = document.RootElement;
        if (root.GetProperty("schema").GetString() != ReleaseManifest.Schema)
        {
            throw new InvalidDataException($"{manifestPath} is not a tPoseidon release manifest.");
        }

        var version = root.GetProperty("version").GetString() ?? "";
        var packageName = $"tposeidon-{version}-{rid}";
        foreach (var package in root.GetProperty("packages").EnumerateArray())
        {
            var file = package.GetProperty("file").GetString() ?? "";
            if (file != packageName + ".zip" && file != packageName + ".tar.gz")
            {
                continue;
            }

            var entries = package.GetProperty("entries").EnumerateArray()
                .Select(entry => new PackageEntry(entry.GetProperty("path").GetString() ?? "", entry.GetProperty("bytes").GetInt64(), entry.GetProperty("sha256").GetString() ?? ""))
                .ToList();
            return new ReleaseFileList(version, rid, StripTop(entries));
        }

        throw new InvalidDataException($"{manifestPath} has no package for {rid}.");
    }

    public static ReleaseFileList FromArchive(string archive, string rid)
    {
        var name = Path.GetFileName(archive);
        var stem = name.EndsWith(".tar.gz", StringComparison.Ordinal) ? name[..^".tar.gz".Length] : Path.GetFileNameWithoutExtension(name);
        var prefix = "tposeidon-";
        var suffix = "-" + rid;
        if (!stem.StartsWith(prefix, StringComparison.Ordinal) || !stem.EndsWith(suffix, StringComparison.Ordinal))
        {
            throw new InvalidDataException($"{name} is not a tposeidon-<version>-{rid} package.");
        }

        var version = stem[prefix.Length..^suffix.Length];
        var entries = new List<PackageEntry>();
        if (archive.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            using var zip = ZipFile.OpenRead(archive);
            foreach (var entry in zip.Entries.Where(entry => !entry.FullName.EndsWith('/')))
            {
                using var stream = entry.Open();
                entries.Add(new PackageEntry(entry.FullName, entry.Length, Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant()));
            }
        }
        else
        {
            using var file = File.OpenRead(archive);
            using var gzip = new GZipStream(file, CompressionMode.Decompress);
            using var tar = new TarReader(gzip);
            while (tar.GetNextEntry() is { } entry)
            {
                if (entry.EntryType is TarEntryType.RegularFile or TarEntryType.V7RegularFile && entry.DataStream is { } stream)
                {
                    entries.Add(new PackageEntry(entry.Name, entry.Length, Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant()));
                }
            }
        }

        return new ReleaseFileList(version, rid, StripTop(entries));
    }

    private static List<ReleaseFile> StripTop(IEnumerable<PackageEntry> entries) =>
        entries
            .Select(entry => (Slash: entry.Path.IndexOf('/', StringComparison.Ordinal), Entry: entry))
            .Where(item => item.Slash > 0)
            .Select(item => new ReleaseFile(item.Entry.Path[(item.Slash + 1)..], item.Entry.Bytes, item.Entry.Sha256))
            .OrderBy(file => file.Path, StringComparer.Ordinal)
            .ToList();
}
