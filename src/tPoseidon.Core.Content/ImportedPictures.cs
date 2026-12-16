using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using tPoseidon.Core.ClientArt.Import;

namespace tPoseidon.Core.Content;

public sealed record ImportedPicture(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("label")] string Label,
    [property: JsonPropertyName("kind")] string Kind,
    [property: JsonPropertyName("width")] int Width,
    [property: JsonPropertyName("height")] int Height,
    [property: JsonPropertyName("bits")] int Bits,
    [property: JsonPropertyName("hash")] string Hash,
    [property: JsonPropertyName("createdUtc")] DateTime CreatedUtc)
{
    [JsonIgnore]
    public string File => ImportedPictureCatalog.ClientPath(Id);

    [JsonIgnore]
    public PictureKind? PictureKind => PictureKinds.Parse(Kind);
}

public sealed record PictureDeployResult(IReadOnlyList<string> Written, IReadOnlyList<string> Kept, IReadOnlyList<string> BackedUp, IReadOnlyList<string> Missing)
{
    public static PictureDeployResult Empty { get; } = new([], [], [], []);
}

public sealed class ImportedPictureCatalog
{
    public const string FileName = "imported-pictures.json";
    public const string FolderName = "pictures";
    public const string ClientFolder = "data\\custom\\pics";
    public const string BackupFolder = ".tposeidon-game\\picture-backups";
    public const int Bundle = 0;
    public const int MaxLabel = 40;
    private const int SlugLength = 7;
    private const int HashLength = 8;

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    private readonly string _folder;
    private readonly List<ImportedPicture> _pictures;

    private ImportedPictureCatalog(string folder, List<ImportedPicture> pictures)
    {
        _folder = folder;
        _pictures = pictures;
    }

    public IReadOnlyList<ImportedPicture> Pictures => _pictures;

    public string Path => System.IO.Path.Combine(_folder, FileName);

    public string StoredPath(string id) => System.IO.Path.Combine(_folder, FolderName, id + ".nri");

    public static string ClientPath(string id) => ClientFolder + "\\" + id + ".nri";

    public static bool IsImported(string? file) => file is not null && file.Trim().Replace('/', '\\').StartsWith(ClientFolder + "\\", StringComparison.OrdinalIgnoreCase);

    public static ImportedPictureCatalog Load(string folder)
    {
        ArgumentException.ThrowIfNullOrEmpty(folder);
        var path = System.IO.Path.Combine(folder, FileName);
        if (!File.Exists(path))
        {
            return new ImportedPictureCatalog(folder, []);
        }

        try
        {
            var read = JsonSerializer.Deserialize<List<ImportedPicture>>(File.ReadAllBytes(path), Options) ?? [];
            return new ImportedPictureCatalog(folder, [.. read.Where(item => item is not null && IsId(item.Id))]);
        }
        catch (JsonException)
        {
            return new ImportedPictureCatalog(folder, []);
        }
    }

    public static string Hash(byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        return Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    }

    public static bool IsId(string? id) => !string.IsNullOrEmpty(id) && id.Length <= SlugLength + 1 + HashLength && id.All(ch => ch is >= 'a' and <= 'z' or >= '0' and <= '9' or '-' or '_');

    public ImportedPicture? Find(string id) => _pictures.FirstOrDefault(item => string.Equals(item.Id, id, StringComparison.Ordinal));

    public ImportedPicture? FindByFile(string? file) =>
        IsImported(file) ? Find(System.IO.Path.GetFileNameWithoutExtension(file!.Trim().Replace('\\', '/'))) : null;

    public IEnumerable<ImportedPicture> Of(PictureKind kind) => _pictures.Where(item => item.PictureKind == kind);

    public ImportedPicture Add(PictureKind kind, string label, byte[] picture, int width, int height, int bits)
    {
        ArgumentNullException.ThrowIfNull(label);
        ArgumentNullException.ThrowIfNull(picture);
        var hash = Hash(picture);
        var kindId = PictureKinds.Id(kind);
        var seed = Hash([.. Encoding.UTF8.GetBytes(kindId), 0, .. picture])[..HashLength];
        var known = _pictures.FirstOrDefault(item => item.Hash == hash && item.Kind == kindId);
        if (known is not null)
        {
            EnsureStored(known, picture);
            return known;
        }

        var text = label.Trim();
        if (text.Length > MaxLabel)
        {
            text = text[..MaxLabel];
        }

        var slug = new string([.. text.ToLowerInvariant().Where(ch => ch is >= 'a' and <= 'z' or >= '0' and <= '9')]);
        slug = slug.Length > SlugLength ? slug[..SlugLength] : slug;
        var id = (slug.Length == 0 ? "pic" : slug) + "-" + seed;
        var added = new ImportedPicture(id, text.Length == 0 ? id : text, kindId, width, height, bits, hash, DateTime.UtcNow);
        EnsureStored(added, picture);
        _pictures.Add(added);
        Save();
        return added;
    }

    public bool Remove(string id)
    {
        var found = Find(id);
        if (found is null)
        {
            return false;
        }

        _pictures.Remove(found);
        Save();
        if (File.Exists(StoredPath(id)))
        {
            File.Delete(StoredPath(id));
        }

        return true;
    }

    public PictureDeployResult Deploy(string clientFolder)
    {
        ArgumentException.ThrowIfNullOrEmpty(clientFolder);
        var written = new List<string>();
        var kept = new List<string>();
        var backedUp = new List<string>();
        var missing = new List<string>();
        var stamp = DateTime.UtcNow.ToString("yyyyMMddHHmmssfff", CultureInfo.InvariantCulture);
        foreach (var picture in _pictures)
        {
            var source = StoredPath(picture.Id);
            if (!File.Exists(source))
            {
                missing.Add(picture.Id);
                continue;
            }

            var bytes = File.ReadAllBytes(source);
            var target = System.IO.Path.Combine(clientFolder, ClientFolder, picture.Id + ".nri");
            if (File.Exists(target))
            {
                if (Hash(File.ReadAllBytes(target)) == Hash(bytes))
                {
                    kept.Add(picture.Id);
                    continue;
                }

                var saved = System.IO.Path.Combine(clientFolder, BackupFolder, stamp, picture.Id + ".nri");
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(saved)!);
                File.Copy(target, saved, overwrite: true);
                backedUp.Add(picture.Id);
            }

            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(target)!);
            File.WriteAllBytes(target, bytes);
            written.Add(picture.Id);
        }

        return new PictureDeployResult(written, kept, backedUp, missing);
    }

    private void EnsureStored(ImportedPicture picture, byte[] bytes)
    {
        var path = StoredPath(picture.Id);
        if (File.Exists(path) && Hash(File.ReadAllBytes(path)) == picture.Hash)
        {
            return;
        }

        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, bytes);
    }

    private void Save()
    {
        Directory.CreateDirectory(_folder);
        var temp = Path + ".tmp";
        File.WriteAllBytes(temp, Encoding.UTF8.GetBytes(JsonSerializer.Serialize(_pictures, Options)));
        File.Move(temp, Path, overwrite: true);
    }
}
