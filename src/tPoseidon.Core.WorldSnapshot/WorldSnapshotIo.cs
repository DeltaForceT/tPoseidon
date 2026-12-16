using System.Security.Cryptography;
using System.Text.Json;

namespace tPoseidon.Core.WorldSnapshot;

public static class WorldSnapshotIo
{
    public static void Save(string path, WorldSnapshotDto snapshot)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentNullException.ThrowIfNull(snapshot);
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }
        var tmp = path + ".tmp";
        var bytes = JsonSerializer.SerializeToUtf8Bytes(snapshot, WorldSnapshotJsonContext.Default.WorldSnapshotDto);
        File.WriteAllBytes(tmp, bytes);
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                if (File.Exists(path))
                {
                    File.Replace(tmp, path, destinationBackupFileName: null);
                }
                else
                {
                    File.Move(tmp, path);
                }

                return;
            }
            catch (Exception ex) when ((ex is IOException or UnauthorizedAccessException) && attempt < ReplaceAttempts)
            {
                Thread.Sleep(ReplaceRetryDelay);
            }
        }
    }

    public const int ReplaceAttempts = 20;

    public static readonly TimeSpan ReplaceRetryDelay = TimeSpan.FromMilliseconds(250);

    public static WorldSnapshotDto? Load(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        if (!File.Exists(path)) return null;
        var bytes = File.ReadAllBytes(path);
        var snapshot = JsonSerializer.Deserialize(bytes, WorldSnapshotJsonContext.Default.WorldSnapshotDto);
        if (snapshot is null) return null;
        if (snapshot.FormatVersion != WorldSnapshotDto.CurrentFormatVersion)
        {
            throw new InvalidDataException(
                $"Snapshot at {path} has FormatVersion={snapshot.FormatVersion}; current is {WorldSnapshotDto.CurrentFormatVersion}. Rebuild via ControlPanel.");
        }
        return snapshot;
    }

        public static string HashFile(string path)
    {
        if (!File.Exists(path)) return string.Empty;
        using var sha = SHA256.Create();
        using var stream = File.OpenRead(path);
        var hash = sha.ComputeHash(stream);
        return Convert.ToHexString(hash);
    }
}
