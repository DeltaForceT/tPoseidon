using System.Text.Json;

namespace tPoseidon.LauncherKit;

public sealed class NoticeAcceptance
{
    public const int CurrentVersion = 1;
    public const string FileName = "client-notice.json";
    public const string DefaultFolderName = "tPoseidon";

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    private sealed record Record(int Version, DateTime AcceptedAt);

    public NoticeAcceptance(string folder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        Folder = folder;
    }

    public string Folder { get; }

    public string Path => System.IO.Path.Combine(Folder, FileName);

    public static NoticeAcceptance ForSettingsFolder(string? settingsFolderName) =>
        new(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), string.IsNullOrWhiteSpace(settingsFolderName) ? DefaultFolderName : settingsFolderName));

    public int AcceptedVersion
    {
        get
        {
            try
            {
                return File.Exists(Path) && JsonSerializer.Deserialize<Record>(File.ReadAllText(Path), JsonOptions) is { } record ? record.Version : 0;
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
            {
                return 0;
            }
        }
    }

    public bool IsCurrent => AcceptedVersion >= CurrentVersion;

    public void Accept()
    {
        Directory.CreateDirectory(Folder);
        var temporary = Path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(new Record(CurrentVersion, DateTime.UtcNow), JsonOptions));
        File.Move(temporary, Path, overwrite: true);
    }
}
