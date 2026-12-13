using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using System.Runtime.Versioning;
using Microsoft.Win32;
using tPoseidon.Hosting;
using tPoseidon.Localization;

namespace tPoseidon.LauncherKit;

public interface IRunningCheck
{
    bool IsRunning(string executablePath);

    bool IsRunningIn(string folder);
}

public interface IShortcutWriter
{
    void Create(ShortcutPlan shortcut);

    void Delete(string path);
}

public interface IUninstallRegistry
{
    UninstallEntry? Read(string keyPath);

    void Write(UninstallEntry entry);

    void Delete(string keyPath);
}

public sealed class ProcessRunningCheck : IRunningCheck
{
    public bool IsRunning(string executablePath)
    {
        var full = Path.GetFullPath(executablePath);
        return Any(Process.GetProcessesByName(Path.GetFileNameWithoutExtension(full)), image => string.Equals(image, full, StringComparison.OrdinalIgnoreCase));
    }

    public bool IsRunningIn(string folder)
    {
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)) + Path.DirectorySeparatorChar;
        return Any(Process.GetProcesses().Where(process => process.Id != Environment.ProcessId), image => image.StartsWith(root, StringComparison.OrdinalIgnoreCase));
    }

    private static bool Any(IEnumerable<Process> processes, Func<string, bool> matches)
    {
        var found = false;
        foreach (var process in processes)
        {
            using (process)
            {
                found = found || (ImagePath(process) is { } image && matches(image));
            }
        }

        return found;
    }

    private static string? ImagePath(Process process)
    {
        try
        {
            return process.MainModule?.FileName;
        }
        catch (Win32Exception)
        {
            return null;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }
}

public static class ShortcutRules
{
    private const string FirstIcon = ",0";

    public static (string Path, int Index) IconLocation(string iconPath)
    {
        ArgumentNullException.ThrowIfNull(iconPath);
        return iconPath.EndsWith(FirstIcon, StringComparison.Ordinal) ? (iconPath[..^FirstIcon.Length], 0) : (iconPath, 0);
    }

    public static HostingException Failure(string shortcutPath, Exception error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return new HostingException(Loc.F(HostStr.HostWindowsInstallShortcutFailed, shortcutPath, error.Message), error);
    }
}

[SupportedOSPlatform("windows")]
public sealed partial class WindowsShortcutWriter : IShortcutWriter
{
    private const int InProcess = 1;
    private static readonly Guid ShellLink = new("00021401-0000-0000-C000-000000000046");
    private static readonly Guid LinkInterface = new("000214F9-0000-0000-C000-000000000046");

    public void Create(ShortcutPlan shortcut)
    {
        ArgumentNullException.ThrowIfNull(shortcut);
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                Write(shortcut);
            }
            catch (Exception ex) when (ex is COMException or InvalidCastException or IOException or UnauthorizedAccessException or ArgumentException)
            {
                failure = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure is not null)
        {
            throw ShortcutRules.Failure(shortcut.Path, failure);
        }
    }

    public void Delete(string path)
    {
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }

    private static void Write(ShortcutPlan shortcut)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(shortcut.Path)!);
        Marshal.ThrowExceptionForHR(CoCreateInstance(ShellLink, 0, InProcess, LinkInterface, out var link));
        var (icon, index) = ShortcutRules.IconLocation(shortcut.IconPath);
        link.SetPath(shortcut.Target);
        link.SetWorkingDirectory(shortcut.WorkingDirectory);
        link.SetIconLocation(icon, index);
        link.SetDescription(shortcut.Description);
        ((IPersistFile)link).Save(shortcut.Path, true);
    }

    [LibraryImport("ole32.dll")]
    private static partial int CoCreateInstance(in Guid kind, nint outer, int context, in Guid wanted, out IShellLink link);

    [GeneratedComInterface(StringMarshalling = StringMarshalling.Utf16)]
    [Guid("000214F9-0000-0000-C000-000000000046")]
    internal partial interface IShellLink
    {
        void GetPath(nint file, int length, nint data, uint flags);

        void GetIDList(out nint list);

        void SetIDList(nint list);

        void GetDescription(nint name, int length);

        void SetDescription(string name);

        void GetWorkingDirectory(nint folder, int length);

        void SetWorkingDirectory(string folder);

        void GetArguments(nint arguments, int length);

        void SetArguments(string arguments);

        void GetHotkey(out ushort hotkey);

        void SetHotkey(ushort hotkey);

        void GetShowCmd(out int show);

        void SetShowCmd(int show);

        void GetIconLocation(nint path, int length, out int index);

        void SetIconLocation(string path, int index);

        void SetRelativePath(string path, uint reserved);

        void Resolve(nint window, uint flags);

        void SetPath(string file);
    }

    [GeneratedComInterface(StringMarshalling = StringMarshalling.Utf16)]
    [Guid("0000010B-0000-0000-C000-000000000046")]
    internal partial interface IPersistFile
    {
        void GetClassID(out Guid id);

        [PreserveSig]
        int IsDirty();

        void Load(string file, uint mode);

        void Save(string file, [MarshalAs(UnmanagedType.Bool)] bool remember);

        void SaveCompleted(string file);

        void GetCurFile(out nint file);
    }
}

[SupportedOSPlatform("windows")]
public sealed class WindowsUninstallRegistry : IUninstallRegistry
{
    public UninstallEntry? Read(string keyPath)
    {
        using var key = Registry.CurrentUser.OpenSubKey(keyPath);
        return key is null ? null : new UninstallEntry(keyPath, Text(key, "DisplayName"), Text(key, "DisplayVersion"), Text(key, "Publisher"), Text(key, "InstallLocation"), Text(key, "DisplayIcon"), Text(key, "UninstallString"));
    }

    public void Write(UninstallEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        using var key = Registry.CurrentUser.CreateSubKey(entry.KeyPath, writable: true);
        key.SetValue("DisplayName", entry.DisplayName, RegistryValueKind.String);
        key.SetValue("DisplayVersion", entry.DisplayVersion, RegistryValueKind.String);
        key.SetValue("Publisher", entry.Publisher, RegistryValueKind.String);
        key.SetValue("InstallLocation", entry.InstallLocation, RegistryValueKind.String);
        key.SetValue("DisplayIcon", entry.DisplayIcon, RegistryValueKind.String);
        key.SetValue("UninstallString", entry.UninstallString, RegistryValueKind.String);
        key.SetValue("NoModify", 1, RegistryValueKind.DWord);
        key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
    }

    public void Delete(string keyPath) => Registry.CurrentUser.DeleteSubKeyTree(keyPath, throwOnMissingSubKey: false);

    private static string Text(RegistryKey key, string name) => key.GetValue(name) as string ?? "";
}
