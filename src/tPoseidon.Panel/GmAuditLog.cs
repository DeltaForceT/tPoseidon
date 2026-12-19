using System.Globalization;
using tPoseidon.Hosting;

namespace tPoseidon.Panel;

public static class GmAuditLog
{
    private static readonly object Gate = new();

    public static string FileFor(InstallPaths paths) => paths.LogFile("gm-inspector");

    public static void Append(InstallPaths paths, string line)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(line);
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(paths.Logs);
                File.AppendAllText(FileFor(paths), string.Create(CultureInfo.InvariantCulture, $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz} {line}{Environment.NewLine}"));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LogHub.Post(LogHub.PanelSource, LogLevel.Warn, $"The GM audit line could not be written to {FileFor(paths)}: {ex.Message}");
        }
    }
}
