using System.Security.Cryptography;
using System.Text.Json;
using tPoseidon.Core.Common.Launcher;

namespace tPoseidon.Hosting;

public sealed record SigningKey(string PrivateKey, string PublicKey, IReadOnlyList<KeyLink> Rotations)
{
    public const int FingerprintLength = 16;

    public SigningKeyPair Pair => new(PrivateKey, PublicKey);

    public string Fingerprint => Convert.ToHexString(SHA256.HashData(Convert.FromBase64String(PublicKey)))[..FingerprintLength].ToLowerInvariant();
}

public static class SigningKeyStore
{
    public const string BackupSuffix = ".launcher-signing-key.json";

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public static bool Exists(InstallPaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        return File.Exists(paths.SigningKey);
    }

    public static SigningKey? Load(InstallPaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        if (!File.Exists(paths.SigningKey))
        {
            return null;
        }

        try
        {
            var key = JsonSerializer.Deserialize<SigningKey>(File.ReadAllText(paths.SigningKey), Options);
            if (key is null || key.Rotations is null || !ManifestSignature.IsKeyPair(key.Pair) || key.Rotations.Count > ManifestSignature.MaxLinks)
            {
                throw Damaged(paths, null);
            }

            return key;
        }
        catch (JsonException ex)
        {
            throw Damaged(paths, ex);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new HostingException(Loc.F(HostStr.HostSigningKeyStoreTheLauncherSigningKeyCould, paths.SigningKey, ex.Message), ex);
        }
    }

    public static SigningKey EnsureCreated(InstallPaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        if (Load(paths) is { } existing)
        {
            return existing;
        }

        var pair = CreatePair();
        var created = new SigningKey(pair.PrivateKey, pair.PublicKey, []);
        Save(paths, created);
        return created;
    }

    public static SigningKey Rotate(InstallPaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        var current = Load(paths)
            ?? throw new HostingException(Loc.T(HostStr.HostSigningKeyStoreThereIsNoLauncherSigning), Loc.T(HostStr.HostSigningKeyStorePublishOnceOrBuildA), null);
        if (current.Rotations.Count >= ManifestSignature.MaxLinks)
        {
            throw new HostingException(Loc.F(HostStr.HostSigningKeyStoreTheKeyHasBeenChanged, ManifestSignature.MaxLinks), Loc.T(HostStr.HostSigningKeyStoreBuildAndHandOutNew), null);
        }

        var next = CreatePair();
        var link = Endorsed(current.Pair, next.PublicKey);
        var rotated = new SigningKey(next.PrivateKey, next.PublicKey, [.. current.Rotations, link]);
        Save(paths, rotated);
        return rotated;
    }

    public static string? BackupTo(InstallPaths paths, string databaseBackup)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseBackup);
        if (!File.Exists(paths.SigningKey))
        {
            return null;
        }

        var target = Path.ChangeExtension(databaseBackup, null) + BackupSuffix;
        try
        {
            File.Copy(paths.SigningKey, target, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new HostingException(Loc.F(HostStr.HostSigningKeyStoreTheLauncherSigningKeyCould2, target, ex.Message), ex);
        }

        return target;
    }

    private static SigningKeyPair CreatePair()
    {
        try
        {
            return ManifestSignature.CreateKeyPair();
        }
        catch (Exception ex) when (ex is CryptographicException or PlatformNotSupportedException or DllNotFoundException)
        {
            throw CryptoUnavailable(HostStr.HostSigningKeyStoreCouldNotBeCreated, ex);
        }
    }

    private static KeyLink Endorsed(SigningKeyPair current, string newPublicKey)
    {
        try
        {
            return ManifestSignature.Endorse(current, newPublicKey);
        }
        catch (Exception ex) when (ex is CryptographicException or PlatformNotSupportedException or DllNotFoundException)
        {
            throw CryptoUnavailable(HostStr.HostSigningKeyStoreCouldNotBeChanged, ex);
        }
    }

    private static HostingException CryptoUnavailable(HostStr action, Exception inner) =>
        new(Loc.F(action, inner.Message), Loc.T(HostStr.HostSigningKeyStoreReportThisMessageWithYour), inner);

    private static void Save(InstallPaths paths, SigningKey key)
    {
        try
        {
            Directory.CreateDirectory(paths.Root);
            var temporary = paths.SigningKey + ".tmp";
            File.WriteAllBytes(temporary, JsonSerializer.SerializeToUtf8Bytes(key, Options));
            File.Move(temporary, paths.SigningKey, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new HostingException(Loc.F(HostStr.HostSigningKeyStoreTheLauncherSigningKeyCould4, paths.SigningKey, ex.Message), ex);
        }
    }

    private static HostingException Damaged(InstallPaths paths, Exception? inner) =>
        new(Loc.F(HostStr.HostSigningKeyStoreTheLauncherSigningKeyIs, paths.SigningKey), Loc.T(HostStr.HostSigningKeyStoreRestoreItFromYourBackup), inner);
}
