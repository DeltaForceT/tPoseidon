using System.Collections.Concurrent;
using System.Security.Cryptography;
using tPoseidon.Core.Common;

namespace tPoseidon.Hosting;

public enum ClientFileState
{
    Original,
    OriginalBackup,
    Modified,
    Missing,
}

public sealed record ClientReferenceFile(string Name, string RelativePath, string Sha256, bool AnyOfGroup);

public sealed record ClientFileVerdict(string Name, string Path, ClientFileState State, string? BackupPath, string Message)
{
    public bool IsOriginal => State is ClientFileState.Original or ClientFileState.OriginalBackup;
}

public sealed record ClientIntegrityResult(bool Unmodified, IReadOnlyList<ClientFileVerdict> Files, string Message, string? Advice);

public static class ClientIntegrity
{
    public const string ExecutableHash = "035606D1E5E4CBF083547F0A67E7816D556DB1A76A37E0E97718AFBD1E8DA947";
    public const string LibConfigHash = "97BB4C4B536239F081905A622AAE3B9A048878639153A8C65C0C9C9A310907C7";
    public const string LibConfigIndexHash = "BDFF4AEAD2A33689CF335D99DE940C42EFC7B7030648C8E77039363D1FC025B8";

    private static readonly ConcurrentDictionary<string, (long Length, long Ticks, string Hash)> Hashes = new(StringComparer.OrdinalIgnoreCase);

    public static IReadOnlyList<ClientReferenceFile> Reference { get; } =
    [
        new("Trickster.bin", "Trickster.bin", ExecutableHash, true),
        new("Trickster.exe", "Trickster.exe", ExecutableHash, true),
        new("data/libconfig.dat", "data/libconfig.dat", LibConfigHash, false),
        new("data/libconfig.idx", "data/libconfig.idx", LibConfigIndexHash, false),
    ];

    public static ClientIntegrityResult Check(string clientFolder) => Check(clientFolder, Reference);

    public static ClientIntegrityResult Check(string clientFolder, IReadOnlyList<ClientReferenceFile> reference)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(clientFolder);
        ArgumentNullException.ThrowIfNull(reference);
        var verdicts = new List<ClientFileVerdict>();
        var executables = reference.Where(file => file.AnyOfGroup).ToList();
        var foundExecutables = executables
            .Select(file => (File: file, Path: ClientFiles.Locate(ClientFiles.Combine(clientFolder, file.RelativePath))))
            .Where(item => item.Path is not null)
            .ToList();
        if (foundExecutables.Count == 0)
        {
            verdicts.Add(Missing(executables[0].Name, ClientFiles.Combine(clientFolder, executables[0].RelativePath)));
        }

        foreach (var (file, path) in foundExecutables)
        {
            verdicts.Add(Judge(file, path!));
        }

        foreach (var file in reference.Where(file => !file.AnyOfGroup))
        {
            var path = ClientFiles.Locate(ClientFiles.Combine(clientFolder, file.RelativePath));
            verdicts.Add(path is null ? Missing(file.Name, ClientFiles.Combine(clientFolder, file.RelativePath)) : Judge(file, path));
        }

        var failing = verdicts.Where(verdict => !verdict.IsOriginal).Select(verdict => verdict.Name).ToList();
        return failing.Count == 0
            ? new ClientIntegrityResult(true, verdicts, Loc.T(HostStr.HostClientIntegrityAllOriginal), null)
            : new ClientIntegrityResult(false, verdicts, Loc.F(HostStr.HostClientIntegrityNotUnmodified, clientFolder, string.Join(", ", failing)), Loc.T(HostStr.HostClientIntegrityAdvice));
    }

    public static void EnsureUnmodified(string clientFolder)
    {
        var result = Check(clientFolder);
        if (!result.Unmodified)
        {
            throw new HostingException(result.Message, result.Advice, null);
        }
    }

    public static string HashOf(string path)
    {
        var info = new FileInfo(path);
        if (Hashes.TryGetValue(path, out var known) && known.Length == info.Length && known.Ticks == info.LastWriteTimeUtc.Ticks)
        {
            return known.Hash;
        }

        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16);
        var hash = Convert.ToHexString(SHA256.HashData(stream));
        Hashes[path] = (info.Length, info.LastWriteTimeUtc.Ticks, hash);
        return hash;
    }

    private static ClientFileVerdict Judge(ClientReferenceFile file, string path)
    {
        if (Matches(path, file.Sha256))
        {
            return new ClientFileVerdict(file.Name, path, ClientFileState.Original, null, Loc.F(HostStr.HostClientIntegrityOriginal, file.Name));
        }

        foreach (var backup in Backups(path))
        {
            if (Matches(backup, file.Sha256))
            {
                return new ClientFileVerdict(file.Name, path, ClientFileState.OriginalBackup, backup, Loc.F(HostStr.HostClientIntegrityOriginalBackup, file.Name, Path.GetFileName(backup)));
            }
        }

        return new ClientFileVerdict(file.Name, path, ClientFileState.Modified, null, Loc.F(HostStr.HostClientIntegrityModified, file.Name));
    }

    private static ClientFileVerdict Missing(string name, string path) =>
        new(name, path, ClientFileState.Missing, null, Loc.F(HostStr.HostClientIntegrityMissing, name));

    private static IEnumerable<string> Backups(string path)
    {
        yield return path + ClientAddressPatch.BackupSuffix;
        if (PatchedClient.Original(path) is { } original && !string.Equals(original, path, StringComparison.OrdinalIgnoreCase))
        {
            yield return original;
        }

        if (PatchedClient.GameOriginal(path) is { } game)
        {
            yield return game;
        }
    }

    private static bool Matches(string path, string hash)
    {
        try
        {
            return File.Exists(path) && string.Equals(HashOf(path), hash, StringComparison.OrdinalIgnoreCase);
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }
}
