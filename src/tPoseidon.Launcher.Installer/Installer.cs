using tPoseidon.Hosting;
using tPoseidon.LauncherKit;

namespace tPoseidon.Launcher.Installer;

public sealed class InstallerException : Exception
{
    public InstallerException(string message)
        : base(message)
    {
    }

    public InstallerException(string message, Exception inner)
        : base(message, inner)
    {
    }
}

public interface IInstallFiles
{
    bool FolderExists(string folder);

    void Extract(Stream zip, string folder, IProgress<double>? progress);

    void Replace(Stream zip, string prefix, string folder, IProgress<double>? progress);

    void WriteUninstaller(string target);

    void WriteText(string path, string text);

    void DeleteProgram(string folder);

    void DeleteFolder(string folder);
}

public sealed record InstallerServices(IInstallFiles Files, IRunningCheck Running, IShortcutWriter Shortcuts, IUninstallRegistry Registry);

public static class Installer
{
    public static void Install(InstallPlan plan, Stream payload, InstallerServices services, IProgress<double>? progress)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(payload);
        ArgumentNullException.ThrowIfNull(services);
        RefuseWhenRunning(plan, services, InstallerStr.InstallerRunningInstall);
        var existed = services.Files.FolderExists(plan.Folder);
        var created = new List<ShortcutPlan>();
        var registered = false;
        try
        {
            if (plan.IsServer)
            {
                services.Files.Replace(payload, plan.PackageRoot, plan.Folder, progress);
            }
            else
            {
                services.Files.Extract(payload, plan.Folder, progress);
            }

            services.Files.WriteUninstaller(plan.UninstallerPath);
            services.Files.WriteText(plan.RecordPath, plan.ToJson());
            foreach (var shortcut in plan.Shortcuts)
            {
                services.Shortcuts.Create(shortcut);
                created.Add(shortcut);
            }

            services.Registry.Write(plan.Uninstall);
            registered = true;
        }
        catch (InstallerException)
        {
            Undo(plan, services, created, registered, deleteFolder: !existed);
            throw;
        }
        catch (Exception ex) when (ex is HostingException or IOException or UnauthorizedAccessException or InvalidDataException)
        {
            Undo(plan, services, created, registered, deleteFolder: !existed);
            throw new InstallerException(Loc.F(InstallerStr.InstallerInstallerTheInstallationCouldNotBe, ex.Message), ex);
        }
    }

    public static string ErrorText(Exception? error) => error switch
    {
        InstallerException or HostingException or IOException or UnauthorizedAccessException => error.Message,
        null => Loc.T(InstallerStr.InstallerInstallerTheInstallerStoppedWithoutSaying),
        _ => Loc.F(InstallerStr.InstallerInstallerTheInstallerHitAnUnexpected, error.Message),
    };

    public static void Uninstall(InstallPlan plan, InstallerServices services, bool withServerData = false)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(services);
        RefuseWhenRunning(plan, services, InstallerStr.InstallerRunningRemove);
        try
        {
            foreach (var shortcut in plan.Shortcuts)
            {
                services.Shortcuts.Delete(shortcut.Path);
            }

            services.Registry.Delete(plan.Uninstall.KeyPath);
            if (plan.IsServer && !withServerData)
            {
                services.Files.DeleteProgram(plan.Folder);
            }
            else
            {
                services.Files.DeleteFolder(plan.Folder);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new InstallerException(Loc.F(InstallerStr.InstallerInstallerTheLauncherCouldNotBe, ex.Message), ex);
        }
    }

    private static void RefuseWhenRunning(InstallPlan plan, InstallerServices services, InstallerStr message)
    {
        if (plan.IsServer ? services.Running.IsRunningIn(plan.Folder) : services.Running.IsRunning(plan.ExecutablePath))
        {
            throw new InstallerException(Loc.F(message, plan.Uninstall.DisplayName));
        }
    }

    private static void Undo(InstallPlan plan, InstallerServices services, List<ShortcutPlan> created, bool registered, bool deleteFolder)
    {
        foreach (var shortcut in created)
        {
            services.Shortcuts.Delete(shortcut.Path);
        }

        if (registered)
        {
            services.Registry.Delete(plan.Uninstall.KeyPath);
        }

        if (deleteFolder)
        {
            services.Files.DeleteFolder(plan.Folder);
        }
    }
}
