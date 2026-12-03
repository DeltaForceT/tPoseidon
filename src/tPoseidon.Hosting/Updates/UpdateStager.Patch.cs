using System.Collections.Concurrent;
using tPoseidon.Core.Common.Updates;

namespace tPoseidon.Hosting.Updates;

public sealed partial class UpdateStager
{
    public const int MaxFileListBytes = 8 * 1024 * 1024;

    private async Task<StagedUpdate> StagePatchedAsync(UpdateOffer offer, ReleaseAsset filesAsset, IReadOnlyList<PatchStep> steps, IReadOnlyList<ChecksumEntry> targetEntries, IProgress<double>? progress, CancellationToken ct)
    {
        var listBytes = await FetchSmallAsync(filesAsset.Url, ct, MaxFileListBytes).ConfigureAwait(false);
        ReleaseVerifier.VerifyBytes(listBytes, filesAsset.Name, targetEntries);
        var target = ReleaseFileList.Parse(listBytes);
        if (!string.Equals(target.Version, offer.Version.ToString(), StringComparison.Ordinal))
        {
            throw new InvalidDataException($"the file list is for {target.Version}, not {offer.Version}.");
        }

        var wanted = target.Files.Where(file => !PackageSwap.IsKept(ReleaseFileList.TopFolder(file.Path))).ToList();
        UpdateWork.DeleteFolder(_work.Download);
        Directory.CreateDirectory(_work.Download);
        var total = Math.Max(1, steps.Sum(step => step.Patch.Size));
        long done = 0;
        var archives = new List<string>();
        foreach (var step in steps)
        {
            var checksums = await FetchSmallAsync(step.Checksums.Url, ct).ConfigureAwait(false);
            var signature = await FetchSmallAsync(step.Signature.Url, ct).ConfigureAwait(false);
            var entries = ReleaseVerifier.VerifyChecksumList(checksums, signature, _publicKey);
            var archive = Path.Combine(_work.Download, $"patch-{archives.Count}.zip");
            var before = done;
            var size = step.Patch.Size;
            var stepProgress = progress is null ? null : new Progress<double>(fraction => progress.Report((before + (fraction * size)) / total));
            await DownloadAsync(step.Patch.Url, archive, size, stepProgress, ct).ConfigureAwait(false);
            ReleaseVerifier.VerifyPackage(archive, step.Patch.Name, entries);
            archives.Add(archive);
            done += size;
        }

        UpdateWork.DeleteFolder(_work.Staging);
        Directory.CreateDirectory(_work.Staging);
        CopyInstalled(wanted.Select(file => ReleaseFileList.TopFolder(file.Path)).Distinct(StringComparer.Ordinal));
        for (var index = 0; index < steps.Count; index++)
        {
            ApplyPatch(archives[index], Path.Combine(_work.Download, $"patch-{index}"), steps[index], target.Rid);
        }

        Prune(wanted);
        VerifyTree(wanted);
        RequireProgram(_work.Staging);
        UpdateWork.DeleteFolder(_work.Download);
        _work.Log($"Staged {offer.Version} from {steps.Count} changed-files update(s) instead of the full package.");
        return new StagedUpdate(offer.Version.ToString(), _work.Staging, true, MigrationCheck.Changed(_work.Paths, _work.Staging));
    }

    private void CopyInstalled(IEnumerable<string> names)
    {
        foreach (var name in names)
        {
            var source = Path.Combine(_work.Paths.Root, name);
            var target = Path.Combine(_work.Staging, name);
            if (Directory.Exists(source))
            {
                CopyFolder(source, target);
            }
            else if (File.Exists(source))
            {
                File.Copy(source, target, overwrite: true);
            }
        }
    }

    private static void CopyFolder(string source, string target)
    {
        Directory.CreateDirectory(target);
        foreach (var file in Directory.EnumerateFiles(source))
        {
            File.Copy(file, Path.Combine(target, Path.GetFileName(file)), overwrite: true);
        }

        foreach (var folder in Directory.EnumerateDirectories(source))
        {
            CopyFolder(folder, Path.Combine(target, Path.GetFileName(folder)));
        }
    }

    private void ApplyPatch(string archive, string folder, PatchStep step, string rid)
    {
        Directory.CreateDirectory(folder);
        Extract(archive, folder);
        var description = Path.Combine(folder, PatchInfo.FileName);
        if (!File.Exists(description))
        {
            throw new InvalidDataException($"{step.Patch.Name} has no {PatchInfo.FileName}.");
        }

        var info = PatchInfo.Parse(File.ReadAllBytes(description));
        File.Delete(description);
        if (info.From != step.From.ToString() || info.To != step.To.ToString() || info.Rid != rid)
        {
            throw new InvalidDataException($"{step.Patch.Name} describes {info.From} to {info.To} for {info.Rid}, not what was asked for.");
        }

        foreach (var removed in info.Removed)
        {
            if (PackageSwap.IsKept(ReleaseFileList.TopFolder(removed)))
            {
                throw new InvalidDataException($"{step.Patch.Name} removes a file that is not part of the program ({removed}).");
            }

            var path = Path.Combine(_work.Staging, removed.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(path))
            {
                File.SetAttributes(path, FileAttributes.Normal);
                File.Delete(path);
            }
        }

        ApplyDeltas(info, folder, step);
        UpdateWork.DeleteFolder(Path.Combine(folder, PatchInfo.DeltaFolder));
        foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(folder, file);
            var destination = Path.Combine(_work.Staging, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            if (File.Exists(destination))
            {
                File.SetAttributes(destination, FileAttributes.Normal);
            }

            File.Move(file, destination, overwrite: true);
        }
    }

    private void ApplyDeltas(PatchInfo info, string folder, PatchStep step)
    {
        var targets = info.Changed.ToDictionary(file => file.Path, StringComparer.Ordinal);
        foreach (var delta in info.DeltaList)
        {
            var target = targets[delta.Path];
            if (PackageSwap.IsKept(ReleaseFileList.TopFolder(delta.Path)))
            {
                throw new InvalidDataException($"{step.Patch.Name} changes a file that is not part of the program ({delta.Path}).");
            }

            var deltaFile = Path.Combine(folder, PatchInfo.DeltaEntry(delta.Path).Replace('/', Path.DirectorySeparatorChar));
            var basisFile = Path.Combine(_work.Staging, delta.Path.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(deltaFile) || new FileInfo(deltaFile).Length != delta.DeltaBytes)
            {
                throw new InvalidDataException($"{step.Patch.Name} lacks the delta of {delta.Path}.");
            }

            if (!File.Exists(basisFile) || new FileInfo(basisFile).Length != delta.BaseBytes || !string.Equals(ReleaseChecksums.HashOf(basisFile), delta.BaseSha256, StringComparison.Ordinal))
            {
                throw new InvalidDataException($"The installed {delta.Path} is not the version {step.Patch.Name} was made from.");
            }

            var rebuilt = FileDelta.Apply(File.ReadAllBytes(basisFile), File.ReadAllBytes(deltaFile), target.Bytes);
            if (!string.Equals(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(rebuilt)).ToLowerInvariant(), target.Sha256, StringComparison.Ordinal))
            {
                throw new InvalidDataException($"The delta of {delta.Path} does not rebuild the signed file.");
            }

            File.SetAttributes(basisFile, FileAttributes.Normal);
            File.WriteAllBytes(basisFile, rebuilt);
        }
    }

    private void Prune(IReadOnlyList<ReleaseFile> wanted)
    {
        var known = wanted.Select(file => file.Path).ToHashSet(StringComparer.Ordinal);
        foreach (var file in Directory.EnumerateFiles(_work.Staging, "*", SearchOption.AllDirectories).ToList())
        {
            var relative = Path.GetRelativePath(_work.Staging, file).Replace('\\', '/');
            if (!known.Contains(relative))
            {
                File.SetAttributes(file, FileAttributes.Normal);
                File.Delete(file);
            }
        }

        foreach (var folder in Directory.EnumerateDirectories(_work.Staging, "*", SearchOption.AllDirectories).OrderByDescending(path => path.Length).ToList())
        {
            if (!Directory.EnumerateFileSystemEntries(folder).Any())
            {
                Directory.Delete(folder);
            }
        }
    }

    private void VerifyTree(IReadOnlyList<ReleaseFile> wanted)
    {
        var problems = new ConcurrentQueue<string>();
        Parallel.ForEach(wanted, file =>
        {
            var path = Path.Combine(_work.Staging, file.Path.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(path) || new FileInfo(path).Length != file.Bytes || !string.Equals(ReleaseChecksums.HashOf(path), file.Sha256, StringComparison.Ordinal))
            {
                problems.Enqueue(file.Path);
            }
        });
        if (!problems.IsEmpty)
        {
            throw new InvalidDataException($"{problems.Count} file(s) do not match the signed file list (for example {problems.Order(StringComparer.Ordinal).First()}).");
        }
    }
}
