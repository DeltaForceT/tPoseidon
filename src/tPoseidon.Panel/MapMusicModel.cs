using System.Globalization;
using tPoseidon.Core.Content;
using tPoseidon.Core.LibConfig;
using tPoseidon.Core.Translator;
using tPoseidon.Hosting;

namespace tPoseidon.Panel;

public enum MapMusicMode
{
    AllDay,
    DayNight,
    PerTime,
}

public sealed record MapMusicSlot(Str Name, IReadOnlyList<int> Times);

public sealed class MapMusicModel
{
    private static readonly MapMusicSlot[] AllDaySlots = [new(Str.MapMusicSlotAll, [0, 1, 2, 3])];

    private static readonly MapMusicSlot[] DayNightSlots = [new(Str.MapMusicSlotDay, [0, 1, 3]), new(Str.MapMusicSlotNight, [2])];

    private static readonly MapMusicSlot[] PerTimeSlots = [new(Str.MapMusicSlotNoon, [0]), new(Str.MapMusicSlotEvening, [1]), new(Str.MapMusicSlotNight, [2]), new(Str.MapMusicSlotDawn, [3])];

    private static readonly string[] Extensions = [".mp3", ".wav", ".ogg"];

    private readonly IGameDataBackend _data;
    private readonly IMusicPlayer _player;
    private MapMusicSession? _session;
    private string _filter = string.Empty;
    private IReadOnlyList<string> _files = [];

    public MapMusicModel(IGameDataBackend data, IMusicPlayer? player = null)
    {
        _data = data ?? throw new ArgumentNullException(nameof(data));
        _player = player ?? new UnsupportedMusicPlayer();
    }

    public event Action? Changed;

    public Func<int, string> MapName { get; set; } = static _ => string.Empty;

    public int MapId { get; private set; }

    public string MapTitle { get; private set; } = string.Empty;

    public bool Loaded => _session is not null;

    public bool Busy { get; private set; }

    public string LoadError { get; private set; } = string.Empty;

    public string ResultText { get; private set; } = string.Empty;

    public string ErrorText { get; private set; } = string.Empty;

    public string PreviewText { get; private set; } = string.Empty;

    public string? Selected { get; private set; }

    public IReadOnlyList<string> Files => _files;

    public IReadOnlyList<string> Shown => [.. _files.Where(file => _filter.Length == 0 || file.Contains(_filter, StringComparison.OrdinalIgnoreCase))];

    public string MusicFolder => _data.ClientFolder.Length == 0 ? string.Empty : Path.Combine(_data.ClientFolder, "data", MapMusicNames.FolderName);

    public bool FolderMissing => Loaded && _files.Count == 0;

    public bool HasMap => MapId > 0;

    public bool IsChanged => HasMap && _session?.IsChanged(MapId) == true;

    public MapMusicMode Mode { get; private set; }

    public int ActiveSlot { get; private set; }

    public IReadOnlyList<MapMusicSlot> Slots => Mode switch
    {
        MapMusicMode.DayNight => DayNightSlots,
        MapMusicMode.PerTime => PerTimeSlots,
        _ => AllDaySlots,
    };

    public MapMusicSlot Active => Slots[ActiveSlot];

    public IReadOnlyList<string> SlotLines
    {
        get
        {
            if (!HasMap || _session is not { } session)
            {
                return [];
            }

            var times = session.CurrentTimes(MapId);
            return [.. Slots.Select(slot => Loc.F(Str.MapMusicSlotLine, Loc.T(slot.Name), Describe([.. slot.Times.Select(time => times[time]).OfType<string>().Distinct(StringComparer.Ordinal)])))];
        }
    }

    public bool CanSilence => HasMap && _session is { } session && (session.CanSilence(MapId) || session.CurrentTimes(MapId).Where((file, time) => file is not null && !Active.Times.Contains(time)).Any());

    public bool PackOff => _session is { Pack.Enabled: false };

    public bool CanUse => !Busy && HasMap && Loaded && Selected is not null;

    public bool CanReset => !Busy && IsChanged;

    public bool CanPreview => Selected is { } file && _player.CanPlay(file) && File.Exists(PathOf(file));

    public string CurrentText => Describe(HasMap && _session is { } session ? session.CurrentMusic(MapId) : []);

    public string OriginalText => Describe(HasMap && _session is { } session ? session.OriginalMusic(MapId) : []);

    public IReadOnlyList<string> ChangeLines => _session is null ? [] : [.. _session.Changes.Select(change => Loc.F(Str.MapMusicChangeLine, ChangeName(change.Map), Describe(change.Original), Describe(change.Current)))];

    public string PathOf(string file) => Path.Combine(MusicFolder, file);

    public async Task LoadAsync()
    {
        LoadError = string.Empty;
        Busy = true;
        Raise();
        try
        {
            var pack = await Task.Run(_data.LoadPack).ConfigureAwait(true);
            _session = await _data.LoadMusicAsync(pack).ConfigureAwait(true);
            if (_session is null)
            {
                LoadError = Loc.T(Str.MapMusicNoData);
            }

            _files = await Task.Run(ListFiles).ConfigureAwait(true);
        }
        catch (Exception ex) when (PackFlow.IsLoadFailure(ex))
        {
            LoadError = PackFlow.LoadFailureText(ex);
        }
        finally
        {
            Busy = false;
        }

        Raise();
    }

    public void ShowMap(int id, string name)
    {
        MapId = id;
        MapTitle = id > 0 ? Loc.F(Str.MapMusicTitle, name, id) : string.Empty;
        ResultText = string.Empty;
        ErrorText = string.Empty;
        DetectMode();
        Raise();
    }

    public void SetMode(MapMusicMode mode)
    {
        Mode = mode;
        ActiveSlot = 0;
        Raise();
    }

    public void SelectSlot(int index)
    {
        ActiveSlot = Math.Clamp(index, 0, Slots.Count - 1);
        Raise();
    }

    public void SetFilter(string text)
    {
        _filter = (text ?? string.Empty).Trim();
        Raise();
    }

    public void Select(string? file)
    {
        Selected = file;
        PreviewText = string.Empty;
        Raise();
    }

    public bool Preview()
    {
        if (Selected is not { } file)
        {
            return false;
        }

        if (!_player.CanPlay(file))
        {
            PreviewText = Loc.T(Str.MapMusicNoPreview);
            Raise();
            return false;
        }

        var started = _player.Play(PathOf(file));
        PreviewText = started ? Loc.F(Str.MapMusicPreviewing, file) : Loc.T(Str.MapMusicPreviewFailed);
        Raise();
        return started;
    }

    public void StopPreview()
    {
        _player.Halt();
        PreviewText = string.Empty;
        Raise();
    }

    public Task<bool> UseAsync() => Selected is { } file ? ApplySlotAsync(file) : Task.FromResult(false);

    public Task<bool> SilenceAsync() => ApplySlotAsync(null);

    public Task<bool> ApplyAsync(int map, string? file) => ChangeAsync(map, _ => [file, file, file, file]);

    private Task<bool> ApplySlotAsync(string? file)
    {
        var times = Active.Times;
        return ChangeAsync(MapId, current =>
        {
            foreach (var time in times)
            {
                current[time] = file;
            }

            return current;
        });
    }

    private async Task<bool> ChangeAsync(int map, Func<string?[], IReadOnlyList<string?>> change)
    {
        if (_session is not { } session || Busy)
        {
            return false;
        }

        Busy = true;
        ResultText = string.Empty;
        ErrorText = string.Empty;
        Raise();
        try
        {
            session.ReplacePack(await Task.Run(_data.LoadPack).ConfigureAwait(true));
            var result = session.SetTimes(map, change([.. session.CurrentTimes(map)]));
            if (!result.Done)
            {
                ErrorText = IssueText(result.Issue);
                return false;
            }

            return await WriteAsync(session).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or HostingException or TranslatorException)
        {
            ErrorText = Loc.F(Str.MapMusicFailed, ex is TranslatorException translated ? translated.Text() : ex.Message);
            return false;
        }
        finally
        {
            Busy = false;
            Raise();
        }
    }

    public async Task<bool> ResetAsync()
    {
        if (_session is not { } session || Busy || !HasMap)
        {
            return false;
        }

        Busy = true;
        ResultText = string.Empty;
        ErrorText = string.Empty;
        Raise();
        try
        {
            session.ReplacePack(await Task.Run(_data.LoadPack).ConfigureAwait(true));
            session.Reset(MapId);
            DetectMode();
            return await WriteAsync(session).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or HostingException or TranslatorException)
        {
            ErrorText = Loc.F(Str.MapMusicFailed, ex is TranslatorException translated ? translated.Text() : ex.Message);
            return false;
        }
        finally
        {
            Busy = false;
            Raise();
        }
    }

    private async Task<bool> WriteAsync(MapMusicSession session)
    {
        var pack = session.Pack;
        var result = await Task.Run(() => _data.Save(pack)).ConfigureAwait(true);
        ResultText = Loc.F(Str.MapMusicDone, result.Summary);
        if (result.Notes.Count > 0)
        {
            ResultText += "\n" + string.Join('\n', result.Notes);
        }

        CatalogHub.Notify(CatalogSources.GameData);
        return true;
    }

    private void DetectMode()
    {
        ActiveSlot = 0;
        if (!HasMap || _session is not { } session)
        {
            Mode = MapMusicMode.AllDay;
            return;
        }

        var times = session.CurrentTimes(MapId);
        var same = (int a, int b) => string.Equals(times[a], times[b], StringComparison.Ordinal);
        Mode = same(0, 1) && same(1, 2) && same(2, 3) ? MapMusicMode.AllDay : same(0, 1) && same(1, 3) ? MapMusicMode.DayNight : MapMusicMode.PerTime;
    }

    private string ChangeName(int map) => MapName(map) is { Length: > 0 } name ? Loc.F(Str.MapMusicChangeMap, map, name) : map.ToString(CultureInfo.InvariantCulture);

    private static string Describe(IReadOnlyList<string> files) => files.Count == 0 ? Loc.T(Str.MapMusicNothing) : string.Join(", ", files);

    private static string IssueText(MapMusicIssue issue) => issue switch
    {
        MapMusicIssue.NothingLeft => Loc.T(Str.MapMusicIssueNothingLeft),
        MapMusicIssue.NoTemplate => Loc.T(Str.MapMusicIssueNoTemplate),
        _ => Loc.T(Str.MapMusicIssueNoMap),
    };

    private IReadOnlyList<string> ListFiles()
    {
        var folder = MusicFolder;
        if (folder.Length == 0 || !Directory.Exists(folder))
        {
            return [];
        }

        return [.. Directory.EnumerateFiles(folder).Select(Path.GetFileName).OfType<string>().Where(name => Extensions.Contains(Path.GetExtension(name), StringComparer.OrdinalIgnoreCase)).Order(StringComparer.OrdinalIgnoreCase)];
    }

    private void Raise() => Changed?.Invoke();
}
