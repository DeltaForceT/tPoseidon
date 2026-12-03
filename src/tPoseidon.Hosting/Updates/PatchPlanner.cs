using tPoseidon.Core.Common.Updates;

namespace tPoseidon.Hosting.Updates;

public sealed record PatchStep(ReleaseVersion From, ReleaseVersion To, ReleaseAsset Patch, ReleaseAsset Checksums, ReleaseAsset Signature);

public static class PatchPlanner
{
    public static IReadOnlyList<PatchStep>? Plan(IReadOnlyList<ReleaseInfo> releases, ReleaseVersion installed, ReleaseVersion target, string rid, long fullPackageBytes)
    {
        ArgumentNullException.ThrowIfNull(releases);
        ArgumentNullException.ThrowIfNull(installed);
        ArgumentNullException.ThrowIfNull(target);
        var steps = new List<PatchStep>();
        var current = installed;
        long total = 0;
        while (current < target)
        {
            PatchStep? best = null;
            foreach (var release in releases.Where(each => each.Version > current && each.Version <= target))
            {
                var patch = release.Asset(PatchNames.Patch(current.ToString(), release.Version.ToString(), rid));
                var sums = release.Asset(ReleaseAssets.ChecksumFile);
                var signature = release.Asset(ReleaseAssets.SignatureFile);
                if (patch is not null && sums is not null && signature is not null && (best is null || release.Version > best.To))
                {
                    best = new PatchStep(current, release.Version, patch, sums, signature);
                }
            }

            if (best is null)
            {
                return null;
            }

            steps.Add(best);
            total += best.Patch.Size;
            current = best.To;
        }

        return steps.Count > 0 && total < fullPackageBytes ? steps : null;
    }
}

public static class MigrationCheck
{
    public static bool Changed(InstallPaths paths, string staging)
    {
        ArgumentNullException.ThrowIfNull(paths);
        var staged = Fingerprint(Path.Combine(staging, InstallPaths.AppFolderName, "migrations"));
        return staged.Count == 0 || !Fingerprint(paths.Migrations).SequenceEqual(staged);
    }

    private static List<KeyValuePair<string, string>> Fingerprint(string folder) =>
        !Directory.Exists(folder)
            ? []
            : [.. Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
                .Select(file => new KeyValuePair<string, string>(Path.GetRelativePath(folder, file).Replace(Path.DirectorySeparatorChar, '/'), ReleaseChecksums.HashOf(file)))
                .OrderBy(pair => pair.Key, StringComparer.Ordinal)];
}
