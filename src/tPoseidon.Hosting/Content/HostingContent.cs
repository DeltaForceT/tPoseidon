using tPoseidon.Core.Content;
using tPoseidon.Core.DataCatalog;

namespace tPoseidon.Hosting.Content;

public static class HostingContent
{
    public static bool BuiltInSupplements { get; set; } = true;

    public static ServerContentSettings SettingsFor(string libConfigPath, InstallPaths? paths = null, HostSettings? settings = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(libConfigPath);
        paths ??= InstallPaths.Resolve(null);
        settings ??= HostSettings.Load(paths);
        var mapFolder = settings is null ? null : ClientFolder.MapFolder(settings.ClientFolder);
        return ServerContentSettings.Create(libConfigPath, paths.ServerData, mapFolder) with { BuiltInSupplements = BuiltInSupplements };
    }

    public static ServerContent Open(string libConfigPath, InstallPaths? paths = null, HostSettings? settings = null) =>
        ServerContent.OpenCurrent(SettingsFor(libConfigPath, paths, settings));

    public static StoreCatalog Catalog(string libConfigPath, InstallPaths? paths = null, HostSettings? settings = null)
    {
        var current = SettingsFor(libConfigPath, paths, settings);
        ServerContent.OpenCurrent(current);
        return ServerContent.Catalog(current);
    }
}
