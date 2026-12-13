using System.Text.Json;

namespace tPoseidon.Core.Common;

public sealed class LiveFile<T> : IDisposable
    where T : class
{
    private static readonly TimeSpan ReloadDelay = TimeSpan.FromMilliseconds(300);

    private readonly string _path;
    private readonly Func<string, T> _load;
    private readonly Func<T, string> _describe;
    private readonly Action<string>? _log;
    private readonly FileSystemWatcher? _watcher;
    private readonly Timer _settled;
    private volatile T _current;

    public LiveFile(string path, T empty, Func<string, T> load, Func<T, string> describe, bool watchForChanges = true, Action<string>? log = null)
    {
        _path = path ?? throw new ArgumentNullException(nameof(path));
        _load = load ?? throw new ArgumentNullException(nameof(load));
        _describe = describe ?? throw new ArgumentNullException(nameof(describe));
        _current = empty ?? throw new ArgumentNullException(nameof(empty));
        _log = log;
        _settled = new Timer(_ => Reload(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        Reload();
        if (!watchForChanges || Path.GetDirectoryName(Path.GetFullPath(path)) is not { } folder || !Directory.Exists(folder)) return;
        _watcher = new FileSystemWatcher(folder, Path.GetFileName(path)) { NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName };
        _watcher.Changed += (_, _) => Settle();
        _watcher.Created += (_, _) => Settle();
        _watcher.Deleted += (_, _) => Settle();
        _watcher.Renamed += (_, _) => Settle();
        _watcher.EnableRaisingEvents = true;
    }

    public T Current => _current;

    public void Reload()
    {
        try
        {
            _current = _load(_path);
            _log?.Invoke($"{_describe(_current)} (source: {Path.GetFileName(_path)})");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            _log?.Invoke($"{_path} could not be read: {ex.Message}; what was in use stays");
        }
    }

    public void Dispose()
    {
        _watcher?.Dispose();
        _settled.Dispose();
    }

    private void Settle()
    {
        try
        {
            _settled.Change(ReloadDelay, Timeout.InfiniteTimeSpan);
        }
        catch (ObjectDisposedException)
        {
            return;
        }
    }
}
