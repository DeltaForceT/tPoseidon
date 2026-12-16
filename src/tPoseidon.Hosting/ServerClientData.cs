using System.Globalization;
using tPoseidon.Core.Common;
using tPoseidon.Core.LibConfig;

namespace tPoseidon.Hosting;

public static class ServerClientData
{
    public const string FolderName = "client-data";
    public const string StampFile = "source.txt";
    public const string TranslatorStateFolder = ".tposeidon-translator";
    public const string TranslatorStateFile = "state.json";

    private static readonly string[] LibConfigNames = ClientLanguage.All.Select(language => language.TextFile).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

    private static readonly HashSet<string> OwnedNames = ClientLanguage.All
        .SelectMany(language => new[] { language.TextFile, language.IndexFile })
        .SelectMany(name => new[] { name, name + ClientAddressPatch.BackupSuffix })
        .ToHashSet(StringComparer.OrdinalIgnoreCase);

    public static string Folder(InstallPaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        return Path.Combine(paths.ServerData, FolderName);
    }

    public static string LibConfig(InstallPaths paths, HostSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return Path.Combine(Folder(paths), Path.GetFileName(ClientFolder.LibConfigFor(settings)));
    }

    public static string LibConfigOrClient(HostSettings settings) => LibConfigOrClient(InstallPaths.Resolve(null), settings);

    public static string LibConfigOrClient(InstallPaths paths, HostSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var copy = LibConfig(paths, settings);
        var client = ClientFolder.LibConfigFor(settings);
        return File.Exists(copy) ? copy : PatchedClient.Original(client) ?? client;
    }

    public static string Ensure(InstallPaths paths, HostSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var source = ClientFolder.LibConfigFor(settings);
        var target = LibConfig(paths, settings);
        if (!File.Exists(source))
        {
            return target;
        }

        var folder = Folder(paths);
        Directory.CreateDirectory(folder);
        var stampPath = Path.Combine(folder, StampFile);
        var stamp = Stamp(source);
        var created = ReadCreated(stampPath);
        if (File.Exists(target) && string.Equals(ReadStamp(stampPath), stamp, StringComparison.Ordinal))
        {
            if (CopyExtension(source, folder, created))
            {
                WriteStamp(stampPath, stamp, created);
            }

            return target;
        }

        foreach (var stale in Directory.EnumerateFiles(folder).Where(file => IsOwned(Path.GetFileName(file), created)))
        {
            File.Delete(stale);
        }

        created.Clear();
        foreach (var file in Companions(source))
        {
            var name = Path.GetFileName(file);
            File.Copy(PatchedClient.Original(file) ?? file, Path.Combine(folder, name), overwrite: true);
            created.Add(name);
        }

        CopyExtension(source, folder, created);
        WriteStamp(stampPath, stamp, created);
        return target;
    }

    public static bool ClientChanged(HostSettings settings) => ChangedLibConfigs(settings).Any();

    public static ClientDataOutcome RestoreClient(HostSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var executable = Path.Combine(settings.ClientFolder, settings.ClientExecutable);
        var outcomes = ChangedLibConfigs(settings).Select(libconfig => ShadowSanctuaryClientData.Restore(libconfig, executable)).ToList();
        return outcomes.Count == 0
            ? new ClientDataOutcome(false, Loc.T(HostStr.HostServerClientDataTheClientSLibconfigFiles))
            : new ClientDataOutcome(outcomes.Any(outcome => outcome.Changed), string.Join(" ", outcomes.Select(outcome => outcome.Message)));
    }

    private static IEnumerable<string> ChangedLibConfigs(HostSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var data = ClientFolder.DataFolder(settings.ClientFolder);
        return LibConfigNames
            .Select(name => Path.Combine(data, name))
            .Where(ShadowSanctuaryClientData.CanRestore);
    }

    private static bool IsOwned(string name, HashSet<string> created) =>
        !string.Equals(name, StampFile, StringComparison.OrdinalIgnoreCase)
        && (created.Contains(name) || OwnedNames.Contains(name));

    private static bool CopyExtension(string libconfig, string folder, HashSet<string> created)
    {
        var client = new FileInfo(Path.Combine(Path.GetDirectoryName(libconfig) ?? "", LibConfigExtFile.FileName));
        if (!client.Exists)
        {
            return false;
        }

        var copy = new FileInfo(Path.Combine(folder, LibConfigExtFile.FileName));
        if (copy.Exists && !created.Contains(copy.Name))
        {
            return false;
        }

        if (copy.Exists && copy.Length == client.Length && copy.LastWriteTimeUtc == client.LastWriteTimeUtc)
        {
            return false;
        }

        File.Copy(client.FullName, copy.FullName, overwrite: true);
        created.Add(copy.Name);
        return true;
    }

    private static string? ReadStamp(string stampPath) =>
        File.Exists(stampPath) ? File.ReadLines(stampPath).FirstOrDefault() : null;

    private static HashSet<string> ReadCreated(string stampPath) =>
        File.Exists(stampPath)
            ? File.ReadLines(stampPath).Skip(1).Select(line => Path.GetFileName(line.Trim())).Where(name => name.Length > 0).ToHashSet(StringComparer.OrdinalIgnoreCase)
            : new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    private static void WriteStamp(string stampPath, string stamp, IEnumerable<string> created) =>
        File.WriteAllLines(stampPath, new[] { stamp }.Concat(created.OrderBy(name => name, StringComparer.OrdinalIgnoreCase)));

    private static IEnumerable<string> Companions(string libconfig)
    {
        var index = ShadowSanctuaryClientData.IndexPath(libconfig);
        return new[]
        {
            libconfig,
            index,
            libconfig + ClientAddressPatch.BackupSuffix,
            index + ClientAddressPatch.BackupSuffix,
        }.Where(File.Exists);
    }

    private static string Stamp(string libconfig)
    {
        var backup = libconfig + ClientAddressPatch.BackupSuffix;
        var origin = new FileInfo(File.Exists(backup) ? backup : PatchedClient.Original(libconfig) ?? libconfig);
        var stamp = string.Create(CultureInfo.InvariantCulture, $"{Path.GetFileName(libconfig)}|{origin.Length}|{origin.LastWriteTimeUtc.Ticks}");
        var translation = TranslatorState(libconfig);
        return translation is { Exists: true }
            ? stamp + string.Create(CultureInfo.InvariantCulture, $"|{translation.Length}|{translation.LastWriteTimeUtc.Ticks}")
            : stamp;
    }

    private static FileInfo? TranslatorState(string libconfig)
    {
        var data = Path.GetDirectoryName(Path.GetFullPath(libconfig));
        var client = data is null ? null : Path.GetDirectoryName(data);
        return client is null ? null : new FileInfo(Path.Combine(client, TranslatorStateFolder, TranslatorStateFile));
    }
}
