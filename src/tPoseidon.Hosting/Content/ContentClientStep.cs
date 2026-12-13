using tPoseidon.Core.Common.Launcher;
using tPoseidon.Core.Content;

namespace tPoseidon.Hosting.Content;

public static class ContentClientStep
{
    public static string TargetPath(InstallPaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        return Path.Combine(paths.Updates, ContentRelease.Folder, ContentRelease.FileName);
    }

    public static ClientRowsFile? Refresh(InstallPaths paths, HostSettings settings)
    {
        var file = Build(paths, settings);
        Write(TargetPath(paths), file);
        return file;
    }

    public static ClientRowsFile? Build(InstallPaths paths, HostSettings settings)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(settings);
        var libconfig = ServerClientData.LibConfigOrClient(paths, settings);
        var packFolder = Path.Combine(paths.ServerData, ServerContentSettings.FolderName);
        return File.Exists(libconfig) && Directory.Exists(packFolder)
            ? ClientRowsBuilder.Build(HostingContent.Open(libconfig, paths, settings).AcceptedPacks, new ClientRowsOptions(packFolder, MapFileReader(settings), null))
            : null;
    }

    private static Func<string, byte[]?> MapFileReader(HostSettings settings)
    {
        var folder = ClientFolder.MapFolder(settings.ClientFolder);
        return name => tPoseidon.Core.Common.PatchedClient.Locate(Path.Combine(folder, name)) is { } found ? File.ReadAllBytes(found) : null;
    }

    public static void Write(string target, ClientRowsFile? file)
    {
        ArgumentException.ThrowIfNullOrEmpty(target);
        if (file is null)
        {
            if (File.Exists(target)) File.Delete(target);
            return;
        }

        var bytes = file.ToBytes();
        if (File.Exists(target) && File.ReadAllBytes(target).AsSpan().SequenceEqual(bytes)) return;
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        var temporary = target + ".tmp";
        File.WriteAllBytes(temporary, bytes);
        File.Move(temporary, target, overwrite: true);
    }
}
