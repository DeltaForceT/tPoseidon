using System.Text.Json;
using System.Text.RegularExpressions;

namespace tPoseidon.Core.Common.Launcher;

public sealed record ContentPackEntry(string Id, int Version);

public sealed partial record ContentRelease(int Schema, string Hash, IReadOnlyList<ContentPackEntry> Packs, ManifestFile File)
{
    public const string Folder = "content";
    public const string FileName = "content-client.tpack";
    public const string Format = "tposeidon-content-client";
    public const int CurrentSchema = 1;
    public const int MaxPacks = 200;
    public const long MaxFileBytes = 32L << 20;

    [GeneratedRegex("^[a-z0-9-]{1,40}$", RegexOptions.CultureInvariant)]
    private static partial Regex IdPattern();

    public static ContentRelease? Read(string updatesFolder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(updatesFolder);
        var path = Path.Combine(updatesFolder, Folder, FileName);
        var info = new FileInfo(path);
        if (!info.Exists)
        {
            return null;
        }

        if (info.Length > MaxFileBytes)
        {
            throw new InvalidDataException($"{FileName} is larger than the {MaxFileBytes >> 20} MB limit.");
        }

        var bytes = System.IO.File.ReadAllBytes(path);
        var header = ReadHeader(bytes);
        var release = new ContentRelease(header.Schema, header.Hash, header.Packs, new ManifestFile(FileName, bytes.LongLength, ManifestBuilder.Hash(bytes)));
        release.Validate();
        return release;
    }

    public static (int Schema, string Hash, IReadOnlyList<ContentPackEntry> Packs) ReadHeader(ReadOnlySpan<byte> bytes)
    {
        try
        {
            using var document = JsonDocument.Parse(bytes.ToArray());
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("format", out var format) || format.GetString() != Format)
            {
                throw new InvalidDataException($"{FileName} is not a client rows file.");
            }

            var schema = root.GetProperty("schema").GetInt32();
            var hash = root.GetProperty("hash").GetString() ?? string.Empty;
            var packs = root.GetProperty("packs").EnumerateArray()
                .Select(pack => new ContentPackEntry(pack.GetProperty("id").GetString() ?? string.Empty, pack.GetProperty("version").GetInt32()))
                .ToList();
            return (schema, hash, packs);
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            throw new InvalidDataException($"{FileName} is not valid: {ex.Message}", ex);
        }
    }

    public void Validate()
    {
        if (Schema != CurrentSchema)
        {
            throw new InvalidDataException($"The client rows file has schema {Schema}; this server writes schema {CurrentSchema}.");
        }

        if (!LauncherManifest.IsSha256(Hash))
        {
            throw new InvalidDataException("The client rows file has no valid hash.");
        }

        if (Packs.Count is 0 or > MaxPacks || Packs.Any(pack => !IdPattern().IsMatch(pack.Id) || pack.Version < 1) || Packs.Select(pack => pack.Id).Distinct(StringComparer.Ordinal).Count() != Packs.Count)
        {
            throw new InvalidDataException("The client rows file lists no usable pack ids and versions.");
        }

        if (!string.Equals(File.Path, FileName, StringComparison.Ordinal) || File.Size is < 1 or > MaxFileBytes || !LauncherManifest.IsSha256(File.Sha256))
        {
            throw new InvalidDataException("The client rows file entry has no valid name, size and SHA-256.");
        }
    }
}
