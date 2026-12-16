using System.Security.Cryptography;
using tPoseidon.Core.Common;
using tPoseidon.Core.LibConfig;

namespace tPoseidon.Core.Translator;

public sealed record KrSource(string DatPath, string IdxPath, string ReadPath, string DatSha256, string DataFolder);

public static class KrSourceCheck
{
    public const string DatSha256 = "97bb4c4b536239f081905a622aae3b9a048878639153a8c65c0c9c9a310907c7";
    public const string IdxSha256 = "bdff4aead2a33689cf335d99de940c42efc7b7030648c8e77039363d1fc025b8";
    public const string ExeSha256 = "035606D1E5E4CBF083547F0A67E7816D556DB1A76A37E0E97718AFBD1E8DA947";
    public const string DataFolder = "data";
    public const string DatName = "libconfig.dat";
    public const string IdxName = "libconfig.idx";

    public static string DataPath(string clientFolder) => Path.Combine(clientFolder, DataFolder);

    public static KrSource Verify(string clientFolder, string datHash = DatSha256, string idxHash = IdxSha256)
    {
        ArgumentException.ThrowIfNullOrEmpty(clientFolder);
        var data = DataPath(clientFolder);
        var current = ClientFiles.Locate(Path.Combine(data, DatName));
        var currentIdx = ClientFiles.Locate(Path.Combine(data, IdxName));
        if (current is null && currentIdx is null)
        {
            throw new TranslatorException(TranslatorMessages.ClientMissing, clientFolder);
        }

        var sets = new List<(string? Dat, string? Idx)>();
        string? gameBase = null;
        if (current is not null)
        {
            sets.Add((current, currentIdx));
            sets.Add((PatchedClient.Original(current), currentIdx is null ? null : PatchedClient.Original(currentIdx)));
            sets.Add((current + TranslatorStateFile.BackupSuffix, currentIdx is null ? null : currentIdx + TranslatorStateFile.BackupSuffix));
            var gameDat = PatchedClient.GameOriginal(current);
            var gameIdx = currentIdx is null ? null : PatchedClient.GameOriginal(currentIdx);
            if (gameDat is not null)
            {
                sets.Add((gameDat, gameIdx));
                sets.Add((PatchedClient.OriginalAs(gameDat, current), gameIdx is null || currentIdx is null ? null : PatchedClient.OriginalAs(gameIdx, currentIdx)));
                gameBase = gameDat;
            }
        }

        var hashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (dat, idx) in sets.Distinct())
        {
            if (dat is null || idx is null || !File.Exists(dat) || !File.Exists(idx))
            {
                continue;
            }

            if (Matches(dat, datHash, hashes) && Matches(idx, idxHash, hashes))
            {
                var read = gameBase ?? (current is not null && LooksLikeLibConfig(current) ? current : dat);
                var folder = Path.GetDirectoryName(current ?? currentIdx) ?? data;
                return new KrSource(dat, idx, read, hashes[dat], folder);
            }
        }

        throw new TranslatorException(TranslatorMessages.NotOriginal, datHash);
    }

    public static bool LooksLikeLibConfig(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            var head = new byte[1 + 4096];
            var read = stream.Read(head, 0, head.Length);
            if (read < 64)
            {
                return false;
            }

            var text = LibConfigDatDecryptor.Decrypt(head.AsSpan(0, read - (read - 1) % 8));
            return text.AsSpan().StartsWith("<?xml"u8) || text.AsSpan().StartsWith("<INI"u8);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return false;
        }
    }

    public static string Hash(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }

    private static bool Matches(string path, string expected, Dictionary<string, string> hashes)
    {
        if (!hashes.TryGetValue(path, out var hash))
        {
            hash = Hash(path);
            hashes[path] = hash;
        }

        return string.Equals(hash, expected, StringComparison.OrdinalIgnoreCase);
    }
}
