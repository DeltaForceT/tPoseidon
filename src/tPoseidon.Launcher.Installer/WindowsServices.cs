using tPoseidon.Hosting.Updates;
using tPoseidon.LauncherKit;

namespace tPoseidon.Launcher.Installer;

public sealed class DiskInstallFiles : IInstallFiles
{
    private readonly InstallerPayload? _payload;

    public DiskInstallFiles(InstallerPayload? payload)
    {
        _payload = payload;
    }

    public bool FolderExists(string folder) => Directory.Exists(folder);

    public void Extract(Stream zip, string folder, IProgress<double>? progress) =>
        PackageExtraction.Extract(zip, folder, string.Empty, progress);

    public void Replace(Stream zip, string prefix, string folder, IProgress<double>? progress) =>
        ServerSetup.Swap(zip, prefix, folder, progress);

    public void WriteUninstaller(string target)
    {
        var payload = _payload ?? throw new InvalidOperationException("There is no installer to copy.");
        payload.CopyStubTo(target);
    }

    public void WriteText(string path, string text) => File.WriteAllText(path, text);

    public void DeleteProgram(string folder)
    {
        if (!Directory.Exists(folder))
        {
            return;
        }

        foreach (var entry in Directory.EnumerateFileSystemEntries(folder).Where(entry => !PackageSwap.IsKept(Path.GetFileName(entry))).ToList())
        {
            if (Directory.Exists(entry))
            {
                Directory.Delete(entry, recursive: true);
            }
            else
            {
                File.Delete(entry);
            }
        }

        if (!Directory.EnumerateFileSystemEntries(folder).Any())
        {
            Directory.Delete(folder);
        }
    }

    public void DeleteFolder(string folder)
    {
        if (Directory.Exists(folder))
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
