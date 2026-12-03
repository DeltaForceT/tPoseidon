using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace tPoseidon.Tools.ReleasePack;

internal static partial class LauncherCache
{
    private const string Folder = "launcher";
    private const int KeyLength = 16;

    public static string Key(string repoRoot, IEnumerable<string> projects, string rid, string kind, IEnumerable<string> settings)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Add(hash, "kind", kind);
        Add(hash, "rid", rid);
        Add(hash, "runtime", System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription);
        foreach (var setting in settings.Order(StringComparer.Ordinal))
        {
            Add(hash, "setting", setting);
        }

        var props = File.ReadAllText(Path.Combine(repoRoot, "Directory.Build.props"));
        Add(hash, "props", VersionLine().Replace(props, ""));
        foreach (var directory in ProjectFolders(repoRoot, projects).Order(StringComparer.Ordinal))
        {
            foreach (var file in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories).Where(path => !IsBuildOutput(directory, path)).Order(StringComparer.Ordinal))
            {
                Add(hash, Path.GetRelativePath(repoRoot, file).Replace('\\', '/'), Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file))));
            }
        }

        return $"{kind}-{rid}-{Convert.ToHexString(hash.GetHashAndReset())[..KeyLength].ToLowerInvariant()}";
    }

    public static bool TryRestore(string cache, string key, string target)
    {
        var source = Path.Combine(cache, Folder, key);
        if (!Directory.Exists(source))
        {
            return false;
        }

        CopyFolder(source, target);
        return true;
    }

    public static void Store(string cache, string key, string source)
    {
        var destination = Path.Combine(cache, Folder, key);
        if (Directory.Exists(destination))
        {
            return;
        }

        Directory.CreateDirectory(Path.Combine(cache, Folder));
        var temporary = destination + ".tmp-" + Guid.NewGuid().ToString("N");
        CopyFolder(source, temporary);
        try
        {
            Directory.Move(temporary, destination);
        }
        catch (IOException) when (Directory.Exists(destination))
        {
            Directory.Delete(temporary, recursive: true);
        }
    }

    private static void Add(IncrementalHash hash, string name, string value)
    {
        hash.AppendData(Encoding.UTF8.GetBytes(name + "\0" + value + "\0"));
    }

    private static bool IsBuildOutput(string projectFolder, string path)
    {
        var first = Path.GetRelativePath(projectFolder, path).Split(Path.DirectorySeparatorChar, 2)[0];
        return first is "bin" or "obj";
    }

    private static HashSet<string> ProjectFolders(string repoRoot, IEnumerable<string> projects)
    {
        var folders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var pending = new Stack<string>();
        foreach (var project in projects)
        {
            pending.Push(Path.GetFullPath(Path.Combine(repoRoot, project)));
        }

        while (pending.Count > 0)
        {
            var file = pending.Pop();
            var directory = Path.GetDirectoryName(file)!;
            if (!folders.Add(directory))
            {
                continue;
            }

            foreach (var reference in XDocument.Load(file).Descendants("ProjectReference").Select(element => element.Attribute("Include")?.Value).OfType<string>())
            {
                pending.Push(Path.GetFullPath(Path.Combine(directory, reference.Replace('\\', Path.DirectorySeparatorChar))));
            }
        }

        return folders;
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

    [GeneratedRegex(@"<Version>[^<]*</Version>", RegexOptions.CultureInvariant)]
    private static partial Regex VersionLine();
}
