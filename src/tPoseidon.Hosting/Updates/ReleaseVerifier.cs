using tPoseidon.Core.Common.Launcher;
using tPoseidon.Core.Common.Updates;

namespace tPoseidon.Hosting.Updates;

public static class ReleaseVerifier
{
    public static IReadOnlyList<ChecksumEntry> VerifyChecksumList(byte[] checksums, byte[] signature, string publicKey)
    {
        ArgumentNullException.ThrowIfNull(checksums);
        ArgumentNullException.ThrowIfNull(signature);
        var verdict = ManifestSignature.Verify(checksums, signature, publicKey);
        if (verdict != SignatureVerdict.Valid)
        {
            throw new HostingException(
                Loc.F(HostStr.HostReleaseVerifierTheUpdateWasNotInstalled, Reason(verdict)),
                Loc.T(HostStr.HostReleaseVerifierNothingWasChangedOnlyAn),
                null);
        }

        try
        {
            return ReleaseChecksums.Parse(checksums);
        }
        catch (InvalidDataException ex)
        {
            throw new HostingException(Loc.F(HostStr.HostReleaseVerifierTheUpdateWasNotInstalled, ex.Message), Loc.T(HostStr.HostReleaseVerifierNothingWasChanged), ex);
        }
    }

    public static void VerifyPackage(string packagePath, string fileName, IReadOnlyList<ChecksumEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var expected = entries.FirstOrDefault(entry => string.Equals(entry.FileName, fileName, StringComparison.Ordinal))
            ?? throw new HostingException(Loc.F(HostStr.HostReleaseVerifierTheUpdateWasNotInstalled2, fileName), Loc.T(HostStr.HostReleaseVerifierNothingWasChanged), null);
        var actual = ReleaseChecksums.HashOf(packagePath);
        if (!string.Equals(actual, expected.Sha256, StringComparison.Ordinal))
        {
            throw new HostingException(Loc.F(HostStr.HostReleaseVerifierTheUpdateWasNotInstalled3, fileName), Loc.T(HostStr.HostReleaseVerifierTheDownloadIsDamagedOr), null);
        }
    }

    public static void VerifyBytes(byte[] content, string fileName, IReadOnlyList<ChecksumEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(entries);
        var expected = entries.FirstOrDefault(entry => string.Equals(entry.FileName, fileName, StringComparison.Ordinal))
            ?? throw new HostingException(Loc.F(HostStr.HostReleaseVerifierTheUpdateWasNotInstalled2, fileName), Loc.T(HostStr.HostReleaseVerifierNothingWasChanged), null);
        var actual = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(content)).ToLowerInvariant();
        if (!string.Equals(actual, expected.Sha256, StringComparison.Ordinal))
        {
            throw new HostingException(Loc.F(HostStr.HostReleaseVerifierTheUpdateWasNotInstalled3, fileName), Loc.T(HostStr.HostReleaseVerifierTheDownloadIsDamagedOr), null);
        }
    }

    private static string Reason(SignatureVerdict verdict) => verdict switch
    {
        SignatureVerdict.Missing => Loc.T(HostStr.HostReleaseVerifierTheReleaseHasNoSignature),
        SignatureVerdict.Malformed => Loc.T(HostStr.HostReleaseVerifierTheSignatureIsDamaged),
        SignatureVerdict.Forged => Loc.T(HostStr.HostReleaseVerifierTheSignatureDoesNotMatch),
        SignatureVerdict.UnknownSigner => Loc.T(HostStr.HostReleaseVerifierTheReleaseIsSignedWith),
        _ => Loc.T(HostStr.HostReleaseVerifierTheSignatureIsNotValid),
    };
}
