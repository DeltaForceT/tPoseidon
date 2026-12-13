using System.IO.Compression;
using tPoseidon.Hosting;
using tPoseidon.Hosting.Updates;
using tPoseidon.LauncherKit;

namespace tPoseidon.Launcher.Installer;

public enum FolderState
{
    Fresh,
    Update,
    Running,
    Occupied,
    NotUsable,
    NoRoom,
}

public sealed record ServerSetupChoice(string Folder, bool StartMenu, bool Desktop);

public static class ServerSetup
{
    public const string ProductFolder = "tPoseidon";

    private const double RoomFactor = 1.3;

    public static string DefaultFolder(InstallLocations locations, IUninstallRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(locations);
        ArgumentNullException.ThrowIfNull(registry);
        var known = registry.Read(InstallPlan.ServerKeyPath)?.InstallLocation;
        return !string.IsNullOrWhiteSpace(known) && IsInstalled(known) ? known : Path.Combine(locations.ProgramsRoot, ProductFolder);
    }

    public static bool IsInstalled(string folder) =>
        Directory.Exists(Path.Combine(folder, InstallPaths.AppFolderName)) && File.Exists(Path.Combine(folder, InstallPlan.ServerExecutable));

    public static string Picked(string folder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        return IsInstalled(folder) || !Directory.Exists(folder) || !Directory.EnumerateFileSystemEntries(folder).Any()
            ? folder
            : Path.Combine(folder, ProductFolder);
    }

    public static FolderState Check(string folder, long bytes, IRunningCheck running, Func<string, long?>? freeSpace = null)
    {
        ArgumentNullException.ThrowIfNull(running);
        if (string.IsNullOrWhiteSpace(folder) || !Path.IsPathFullyQualified(folder) || folder.IndexOfAny(Path.GetInvalidPathChars()) >= 0)
        {
            return FolderState.NotUsable;
        }

        var installed = IsInstalled(folder);
        if (installed && running.IsRunningIn(folder))
        {
            return FolderState.Running;
        }

        if (File.Exists(folder) || (!installed && Directory.Exists(folder) && Directory.EnumerateFileSystemEntries(folder).Any(entry => !PackageSwap.IsKept(Path.GetFileName(entry)))))
        {
            return FolderState.Occupied;
        }

        return (freeSpace ?? FreeSpace)(folder) is { } free && free < bytes * RoomFactor ? FolderState.NoRoom
            : installed ? FolderState.Update
            : FolderState.Fresh;
    }

    public static long PackageBytes(InstallerPayload payload)
    {
        ArgumentNullException.ThrowIfNull(payload);
        using var zip = new ZipArchive(payload.OpenZip(), ZipArchiveMode.Read);
        return zip.Entries.Sum(entry => entry.Length);
    }

    public static void Swap(Stream package, string prefix, string folder, IProgress<double>? progress)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(prefix);
        var work = new UpdateWork(new InstallPaths(folder));
        UpdateWork.DeleteFolder(work.Staging);
        Directory.CreateDirectory(work.Staging);
        try
        {
            PackageExtraction.Extract(package, work.Staging, prefix, progress);
            var plan = PackageSwap.Plan(folder, work.Staging);
            try
            {
                PackageSwap.Apply(folder, work.Staging, work.Previous, plan);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                PackageSwap.Undo(folder, work.Staging, work.Previous, plan);
                throw;
            }
        }
        finally
        {
            UpdateWork.DeleteFolder(work.Staging);
        }

        try
        {
            UpdateWork.DeleteFolder(work.Previous);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            work.Log(ex.Message);
        }
    }

    private static long? FreeSpace(string folder)
    {
        try
        {
            var root = Path.GetPathRoot(Path.GetFullPath(folder));
            return string.IsNullOrEmpty(root) ? null : new DriveInfo(root).AvailableFreeSpace;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }
}

public static class PackageExtraction
{
    public static void Extract(Stream zip, string folder, string prefix, IProgress<double>? progress)
    {
        using var archive = new ZipArchive(zip, ZipArchiveMode.Read);
        var root = Path.GetFullPath(folder) + Path.DirectorySeparatorChar;
        var files = archive.Entries.Where(entry => entry.Name.Length > 0).ToList();
        if (files.Find(entry => !entry.FullName.StartsWith(prefix, StringComparison.Ordinal)) is { } stray)
        {
            throw new InvalidDataException($"The installer holds a file outside its package: {stray.FullName}.");
        }

        var total = Math.Max(1, files.Sum(entry => entry.Length));
        var done = 0L;
        foreach (var entry in files)
        {
            var target = Path.GetFullPath(Path.Combine(folder, entry.FullName[prefix.Length..]));
            if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException($"The installer holds a file outside its folder: {entry.FullName}.");
            }

            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            entry.ExtractToFile(target, overwrite: true);
            done += entry.Length;
            progress?.Report((double)done / total);
        }
    }
}
