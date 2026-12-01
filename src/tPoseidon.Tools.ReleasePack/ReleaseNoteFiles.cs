namespace tPoseidon.Tools.ReleasePack;

internal static class ReleaseNoteFiles
{
    public const string SourceFolder = "release-notes";
    public const string PackageFolder = "whats-new";

    public static IReadOnlyList<(string Source, string Entry)> Collect(string repoRoot)
    {
        var folder = Path.Combine(repoRoot, SourceFolder);
        if (!Directory.Exists(folder))
        {
            return [];
        }

        return Directory.EnumerateFiles(folder, "*.md")
            .Order(StringComparer.Ordinal)
            .Select(file => (file, PackageFolder + "/" + Path.GetFileName(file)))
            .ToList();
    }
}
