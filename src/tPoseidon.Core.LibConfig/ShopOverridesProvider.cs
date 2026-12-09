namespace tPoseidon.Core.LibConfig;

public sealed class ShopOverridesProvider : IDisposable
{
    private static readonly TimeSpan ReloadDebounce = TimeSpan.FromMilliseconds(500);

    private readonly string _path;
    private readonly FileSystemWatcher? _watcher;
    private readonly object _gate = new();
    private DateTime _lastReload = DateTime.MinValue;
    private ShopOverrides _current;

    public ShopOverridesProvider(string path, bool watchForChanges = true)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        _path = path;
        _current = LoadOrEmpty();
        if (!watchForChanges) return;
        var directory = Path.GetDirectoryName(Path.GetFullPath(path));
        if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory)) return;
        _watcher = new FileSystemWatcher(directory, Path.GetFileName(path))
        {
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.CreationTime | NotifyFilters.FileName,
            EnableRaisingEvents = true,
        };
        _watcher.Changed += OnFileChanged;
        _watcher.Created += OnFileChanged;
        _watcher.Deleted += OnFileChanged;
        _watcher.Renamed += OnFileChanged;
    }

    public event Action<ShopOverrides>? OverridesReloaded;

    public event Action<string>? LoadFailed;

    public string FilePath => _path;

    public ShopOverrides Current
    {
        get
        {
            lock (_gate) return _current;
        }
    }

    public void Reload()
    {
        ShopOverrides fresh;
        try
        {
            fresh = File.Exists(_path) ? ShopOverrides.Load(_path) : new ShopOverrides();
        }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or IOException)
        {
            LoadFailed?.Invoke(ex.Message);
            return;
        }
        lock (_gate) _current = fresh;
        OverridesReloaded?.Invoke(fresh);
    }

    public void Dispose() => _watcher?.Dispose();

    private ShopOverrides LoadOrEmpty()
    {
        try
        {
            return File.Exists(_path) ? ShopOverrides.Load(_path) : new ShopOverrides();
        }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or IOException)
        {
            LoadFailed?.Invoke(ex.Message);
            return new ShopOverrides();
        }
    }

    private void OnFileChanged(object sender, FileSystemEventArgs e)
    {
        var now = DateTime.UtcNow;
        lock (_gate)
        {
            if (now - _lastReload < ReloadDebounce) return;
            _lastReload = now;
        }
        Reload();
    }
}
