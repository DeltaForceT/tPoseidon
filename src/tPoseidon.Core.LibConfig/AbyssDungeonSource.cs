namespace tPoseidon.Core.LibConfig;

public sealed class AbyssDungeonSource
{
    private readonly string _path;
    private readonly Func<string, bool> _mapFileExists;

    private AbyssDungeonSource(string path, Func<string, bool> mapFileExists, string tag)
    {
        _path = path;
        _mapFileExists = mapFileExists;
        Tag = tag;
    }

    public string Tag { get; }

    public string Path => _path;

    public static AbyssDungeonSource? Open(string libconfigPath, Func<string, bool> mapFileExists)
    {
        ArgumentNullException.ThrowIfNull(mapFileExists);
        var path = LibConfigExtFile.LocateBeside(libconfigPath);
        if (path is null) return null;
        var info = new FileInfo(path);
        return new AbyssDungeonSource(path, mapFileExists, AbyssDungeonRows.Tag(info.Length, info.LastWriteTimeUtc.Ticks, mapFileExists));
    }

    public byte[] Merge(byte[] xml, Action<string> log)
    {
        ArgumentNullException.ThrowIfNull(xml);
        ArgumentNullException.ThrowIfNull(log);
        var (merged, report) = AbyssDungeonRows.Merge(xml, File.ReadAllBytes(_path), _mapFileExists);
        log($"Abyss Dungeon: added {report.TablesAdded} tables and {report.RowsAdded} rows from {System.IO.Path.GetFileName(_path)}, {report.MapsSkipped} maps skipped");
        foreach (var note in report.Notes) log($"Abyss Dungeon: {note}");
        return merged;
    }
}
