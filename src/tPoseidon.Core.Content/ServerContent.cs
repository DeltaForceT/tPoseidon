using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using tPoseidon.Core.Common;
using tPoseidon.Core.DataCatalog;
using tPoseidon.Core.DataCatalog.Store;
using tPoseidon.Core.LibConfig;

namespace tPoseidon.Core.Content;

public sealed record PackStatus(string File, string Id, string Name, int Version, bool Accepted, int Tables, int Rows, IReadOnlyList<PackIssue> Issues);

public sealed class ServerContent
{
    public const int SchemaVersion = 1;
    public const string StatusFile = "content-status.json";

    private static readonly object Gate = new();
    private static readonly Dictionary<string, ServerContent> Opened = new(StringComparer.OrdinalIgnoreCase);
    private static readonly JsonSerializerOptions StatusJson = new() { WriteIndented = true };

    private ServerContent(ServerContentSettings settings, CatalogSupplement supplement, IReadOnlyList<PackStatus> packs, IReadOnlyList<ContentPack> accepted, PackGeometryOverlay? geometry, string fingerprint)
    {
        Settings = settings;
        Supplement = supplement;
        Packs = packs;
        AcceptedPacks = accepted;
        Geometry = geometry;
        Fingerprint = fingerprint;
    }

    public ServerContentSettings Settings { get; }

    public CatalogSupplement Supplement { get; }

    public IReadOnlyList<PackStatus> Packs { get; }

    public IReadOnlyList<ContentPack> AcceptedPacks { get; }

    public PackGeometryOverlay? Geometry { get; }

    public string Fingerprint { get; }

    public static ServerContent Open(ServerContentSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var key = settings.DataDirectory + "|" + settings.LibConfigPath;
        lock (Gate)
        {
            if (Opened.TryGetValue(key, out var existing)) return existing;
            var content = Load(settings);
            Opened[key] = content;
            Md3MapOverlays.Current = content.Geometry;
            return content;
        }
    }

    public static ServerContent OpenCurrent(ServerContentSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        lock (Gate)
        {
            var key = settings.DataDirectory + "|" + settings.LibConfigPath;
            if (Opened.TryGetValue(key, out var existing))
            {
                var files = Directory.Exists(settings.ContentFolder) ? ContentChecker.FindPackFiles(settings.ContentFolder) : [];
                if (!string.Equals(existing.Fingerprint, files.Count == 0 ? string.Empty : HashFiles(files), StringComparison.Ordinal)) Opened.Remove(key);
            }

            return Open(settings);
        }
    }

    public static ServerContent Probe(ServerContentSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        lock (Gate) return Load(settings);
    }

    public static void Adopt(ServerContent content)
    {
        ArgumentNullException.ThrowIfNull(content);
        var settings = content.Settings;
        lock (Gate)
        {
            Opened[settings.DataDirectory + "|" + settings.LibConfigPath] = content;
            Md3MapOverlays.Current = content.Geometry;
        }
    }

    public static StoreCatalog Catalog(ServerContentSettings settings)
    {
        var content = Open(settings);
        return SharedCatalog.For(settings.LibConfigPath, SharedCatalog.DefaultCacheDirectory(), content.Supplement);
    }

    public static StoreCatalog CatalogForEnvironment(string libConfigPath, Action<string>? log = null) => Catalog(ServerContentSettings.FromEnvironment(libConfigPath, log));

    public static string FingerprintOf(string dataDirectory)
    {
        ArgumentException.ThrowIfNullOrEmpty(dataDirectory);
        var folder = Path.Combine(dataDirectory, ServerContentSettings.FolderName);
        return Directory.Exists(folder) ? HashFiles(ContentChecker.FindPackFiles(folder)) : string.Empty;
    }

    public static string StampOf(string dataDirectory)
    {
        ArgumentException.ThrowIfNullOrEmpty(dataDirectory);
        using var rates = new ServerRatesProvider(Path.Combine(dataDirectory, ServerContentSettings.RatesFile), watchForChanges: false);
        return FingerprintOf(dataDirectory) + (rates.Current.Features.AbyssDungeon ? "|abyss" : "|plain") + (rates.Current.Features.ShadowSanctuary ? string.Empty : "|no-shadow") + (rates.Current.Features.RosemaryExchange ? string.Empty : "|no-rosemary");
    }

    public static void Reset()
    {
        lock (Gate)
        {
            Opened.Clear();
            Md3MapOverlays.Current = null;
        }
    }

    private static ServerContent Load(ServerContentSettings settings)
    {
        var log = settings.Log ?? (_ => { });
        var abyss = settings.AbyssEnabled ? OpenAbyss(settings) : null;
        log(settings.AbyssEnabled
            ? ContentMessages.Text(abyss is null ? ContentMessages.LogAbyssMissing : ContentMessages.LogAbyssOn, [LibConfigExtFile.FileName])
            : ContentMessages.Text(ContentMessages.LogAbyssOff));
        var baseSupplement = settings.BuiltInSupplements ? KrDataSupplement.Create(abyss, log, settings.ShadowSanctuaryEnabled, settings.RosemaryExchangeEnabled) : new CatalogSupplement("no-built-in-rows", xml => xml);
        var folder = settings.ContentFolder;
        var files = Directory.Exists(folder) ? ContentChecker.FindPackFiles(folder) : [];
        if (files.Count == 0)
        {
            log(ContentMessages.Text(ContentMessages.LogNone, [folder]));
            return new ServerContent(settings, baseSupplement, [], [], null, string.Empty);
        }

        var fingerprint = HashFiles(files);
        IReadOnlyList<PackStatus> statuses;
        try
        {
            statuses = Check(settings, baseSupplement, files, fingerprint, log);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or FormatException or InvalidOperationException)
        {
            log(ContentMessages.Text(ContentMessages.LogFailed, [ex.GetType().Name + ": " + ex.Message]));
            return new ServerContent(settings, baseSupplement, [], [], null, string.Empty);
        }

        var accepted = new List<ContentPack>();
        foreach (var status in statuses.Where(status => status.Accepted))
        {
            if (PackReader.ReadFile(status.File).Pack is { } pack) accepted.Add(pack);
        }

        if (accepted.Count > 0) NewMapFiles.RegisterAliases(accepted, folder);
        var loaded = statuses.Count(status => status.Accepted);
        foreach (var status in statuses)
        {
            if (status.Accepted)
            {
                log(ContentMessages.Text(ContentMessages.LogLoaded, [status.Id, Number(status.Version), Number(status.Rows), Number(status.Tables)]));
                foreach (var issue in status.Issues) log(issue.Describe());
            }
            else
            {
                log(ContentMessages.Text(ContentMessages.LogRefused, [status.Id, Number(status.Issues.Count(issue => issue.Severity == IssueSeverity.Error))]));
                foreach (var issue in status.Issues) log(issue.Describe());
            }
        }

        log(ContentMessages.Text(ContentMessages.LogSummary, [Number(loaded), Number(statuses.Count - loaded), fingerprint[..12]]));
        PackGeometryOverlay? geometry = null;
        if (accepted.Any(pack => pack.Geometry.Count > 0))
        {
            geometry = new PackGeometryOverlay(accepted);
            log(ContentMessages.Text(ContentMessages.LogGeometry, [Number(geometry.PointCount), Number(geometry.RegionCount), Number(geometry.MapIds.Count)]));
        }

        var supplement = loaded == 0
            ? baseSupplement
            : new CatalogSupplement(baseSupplement.Name + "-packs-" + fingerprint[..16], xml => ApplyPacks(baseSupplement.Apply(xml), accepted, settings));
        return new ServerContent(settings, supplement, statuses, accepted, geometry, fingerprint);
    }

    private static AbyssDungeonSource? OpenAbyss(ServerContentSettings settings)
    {
        var mapFolder = settings.MapFolder;
        return AbyssDungeonSource.Open(settings.LibConfigPath, mapFile => mapFolder is not null && PatchedClient.Locate(ClientFiles.Combine(mapFolder, mapFile)) is not null);
    }

    private static List<PackStatus> Check(ServerContentSettings settings, CatalogSupplement baseSupplement, IReadOnlyList<string> files, string fingerprint, Action<string> log)
    {
        var info = new FileInfo(settings.LibConfigPath);
        var key = string.Join("|", SchemaVersion.ToString(CultureInfo.InvariantCulture), fingerprint, info.Length.ToString(CultureInfo.InvariantCulture), info.LastWriteTimeUtc.Ticks.ToString(CultureInfo.InvariantCulture), SharedCatalog.PackStampOf(settings.LibConfigPath), baseSupplement.Name, settings.MapFolder is not null && Directory.Exists(settings.MapFolder) ? "maps" : "nomaps");
        var statusPath = Path.Combine(settings.DataDirectory, StatusFile);
        if (ReadStatus(statusPath, key) is { } cached)
        {
            log(ContentMessages.Text(ContentMessages.LogCached));
            return cached;
        }

        log(ContentMessages.Text(ContentMessages.LogChecking, [Number(files.Count)]));
        var xml = GamePackRows.Merge(baseSupplement.Apply(LibConfigXmlReader.DecodeFile(settings.LibConfigPath)), settings.LibConfigPath);
        var result = ContentChecker.Check(files, ContentBase.FromXml(xml), OptionsFor(settings, true));
        var statuses = new List<PackStatus>();
        for (var index = 0; index < files.Count; index++)
        {
            var validation = result.Packs[index];
            var read = validation.Accepted ? PackReader.ReadFile(files[index]).Pack : null;
            statuses.Add(new PackStatus(files[index], validation.PackId, read?.Name ?? validation.PackId, read?.Version ?? 0, validation.Accepted, validation.TablesAdded, validation.RowsAdded, validation.Issues));
        }

        WriteStatus(statusPath, key, statuses);
        return statuses;
    }

    public static ContentBase BaseData(ServerContentSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var abyss = settings.AbyssEnabled ? OpenAbyss(settings) : null;
        var supplement = settings.BuiltInSupplements ? KrDataSupplement.Create(abyss, _ => { }) : new CatalogSupplement("no-built-in-rows", xml => xml);
        return ContentBase.FromXml(GamePackRows.Merge(supplement.Apply(LibConfigXmlReader.DecodeFile(settings.LibConfigPath)), settings.LibConfigPath));
    }

    public static ContentOptions CheckOptions(ServerContentSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return OptionsFor(settings, true);
    }

    internal static ContentOptions OptionsFor(ServerContentSettings settings, bool references)
    {
        var mapFolder = settings.MapFolder;
        var maps = mapFolder is not null && Directory.Exists(mapFolder);
        return new ContentOptions
        {
            MapFileExists = maps ? name => PatchedClient.Locate(ClientFiles.Combine(mapFolder!, name)) is not null : null,
            MapFolder = maps ? mapFolder : null,
            PackFolder = settings.ContentFolder,
            CheckReferences = references,
        };
    }

    private static byte[] ApplyPacks(byte[] xml, IReadOnlyList<ContentPack> packs, ServerContentSettings settings)
    {
        var validator = new PackValidator(OptionsFor(settings, false));
        var ledger = new ContentLedger();
        var current = ContentBase.FromXml(xml);
        foreach (var pack in packs)
        {
            var (result, merged) = validator.Validate(pack, current, ledger);
            if (result.Accepted && merged is not null) current = merged;
        }

        return current.Xml;
    }

    private static string HashFiles(IReadOnlyList<string> files)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(Encoding.UTF8.GetBytes("tposeidon-content-" + SchemaVersion.ToString(CultureInfo.InvariantCulture)));
        foreach (var file in files)
        {
            hash.AppendData(Encoding.UTF8.GetBytes("\n" + Path.GetFileName(file) + "\n"));
            hash.AppendData(File.ReadAllBytes(file));
        }

        return Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
    }

    private static List<PackStatus>? ReadStatus(string path, string key)
    {
        if (!File.Exists(path)) return null;
        try
        {
            var stored = JsonSerializer.Deserialize<StoredStatus>(File.ReadAllText(path));
            if (stored is null || !string.Equals(stored.Key, key, StringComparison.Ordinal)) return null;
            return stored.Packs.Select(pack => new PackStatus(
                pack.File,
                pack.Id,
                pack.Name,
                pack.Version,
                pack.Accepted,
                pack.Tables,
                pack.Rows,
                pack.Issues.Select(issue => new PackIssue(issue.Error ? IssueSeverity.Error : IssueSeverity.Warning, issue.Key, issue.Args, pack.Id, issue.Table, issue.RowKey, issue.Column, issue.Line, issue.Position)).ToList())).ToList();
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            return null;
        }
    }

    private static void WriteStatus(string path, string key, IReadOnlyList<PackStatus> statuses)
    {
        var stored = new StoredStatus
        {
            Key = key,
            Packs = statuses.Select(status => new StoredPack
            {
                File = status.File,
                Id = status.Id,
                Name = status.Name,
                Version = status.Version,
                Accepted = status.Accepted,
                Tables = status.Tables,
                Rows = status.Rows,
                Issues = status.Issues.Select(issue => new StoredIssue
                {
                    Error = issue.Severity == IssueSeverity.Error,
                    Key = issue.Key,
                    Args = [.. issue.Args],
                    Table = issue.Table,
                    RowKey = issue.RowKey,
                    Column = issue.ColumnName,
                    Line = issue.Line,
                    Position = issue.Column,
                }).ToList(),
            }).ToList(),
        };
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + "." + Environment.ProcessId.ToString(CultureInfo.InvariantCulture) + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(stored, StatusJson));
        File.Move(temporary, path, true);
    }

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

    private sealed class StoredStatus
    {
        public string Key { get; set; } = string.Empty;

        public List<StoredPack> Packs { get; set; } = [];
    }

    private sealed class StoredPack
    {
        public string File { get; set; } = string.Empty;

        public string Id { get; set; } = string.Empty;

        public string Name { get; set; } = string.Empty;

        public int Version { get; set; }

        public bool Accepted { get; set; }

        public int Tables { get; set; }

        public int Rows { get; set; }

        public List<StoredIssue> Issues { get; set; } = [];
    }

    private sealed class StoredIssue
    {
        public bool Error { get; set; }

        public string Key { get; set; } = string.Empty;

        public string[] Args { get; set; } = [];

        public string? Table { get; set; }

        public string? RowKey { get; set; }

        public string? Column { get; set; }

        public int Line { get; set; }

        public int Position { get; set; }
    }
}
