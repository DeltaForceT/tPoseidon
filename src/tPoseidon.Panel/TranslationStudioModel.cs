using System.Globalization;
using tPoseidon.Core.Common;
using tPoseidon.Core.Translator;
using tPoseidon.Hosting;

namespace tPoseidon.Panel;

public interface IStudioBackend
{
    string ClientFolder { get; }

    string TranslationsFolder { get; }

    ClientLanguage? SavedLanguage { get; }

    StudioCatalog LoadCatalog(string clientFolder, Action<double> progress);

    ClientIntegrityResult Integrity(string clientFolder);

    TranslatorResult Apply(ClientLanguage language, string clientFolder, IProgress<TranslatorProgress> progress);

    void SaveLanguage(ClientLanguage language);
}

public sealed class StudioBackend(PanelHost host) : IStudioBackend
{
    private readonly ClientTranslatorBackend _translator = new(host);

    public string ClientFolder => _translator.ClientFolder;

    public string TranslationsFolder => host.Paths.Translations;

    public ClientLanguage? SavedLanguage => _translator.SavedLanguage;

    public StudioCatalog LoadCatalog(string clientFolder, Action<double> progress) => StudioCatalog.Load(clientFolder, progress);

    public ClientIntegrityResult Integrity(string clientFolder) => _translator.Integrity(clientFolder);

    public TranslatorResult Apply(ClientLanguage language, string clientFolder, IProgress<TranslatorProgress> progress) => _translator.Apply(language, clientFolder, progress);

    public void SaveLanguage(ClientLanguage language) => _translator.SaveLanguage(language);
}

public sealed class TranslationStudioModel
{
    private readonly IStudioBackend _backend;
    private ClientLanguage _selected;
    private StudioCatalog _catalog = StudioCatalog.Empty;
    private StudioSession? _session;
    private string _loadedClient = string.Empty;
    private bool _loaded;
    private string _query = string.Empty;
    private StudioFilter _filter = StudioFilter.All;
    private StudioKind? _kind;
    private IReadOnlyDictionary<StudioKind, int> _kindCounts = new Dictionary<StudioKind, int>();
    private StudioRow? _row;
    private string _draft = string.Empty;

    public TranslationStudioModel(IStudioBackend backend)
    {
        _backend = backend ?? throw new ArgumentNullException(nameof(backend));
        _selected = backend.SavedLanguage is { IsKorean: false } saved ? saved : ClientLanguage.English;
    }

    public event Action? Changed;

    public static IReadOnlyList<StudioWindow> Windows { get; } = StudioWindow.Shipped();

    public StudioWindow Window { get; private set; } = Windows[0];

    public WindowScene? Scene => _session?.Scene(Window);

    public string LoadedClient => _loadedClient;

    public int LayoutCount => _session?.LayoutCount ?? 0;

    public SceneText? SelectedText { get; private set; }

    public ClientFont? Font => _session?.Font;

    public void SelectWindow(StudioWindow window)
    {
        Window = window ?? throw new ArgumentNullException(nameof(window));
        SelectedText = null;
        Raise();
    }

    public int SelectedPart { get; private set; }

    public string TextOf(SceneText text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var parts = text.All.Select(PartText).ToArray();
        return text.Parts is null ? parts[0] : string.Format(System.Globalization.CultureInfo.InvariantCulture, text.Format, [.. parts.Cast<object>()]);
    }

    public int Measure(SceneText text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return _session?.Font is { } font ? font.Measure(TextOf(text), Selected.CodePage) : 0;
    }

    public void SelectText(SceneText? text)
    {
        var same = text is not null && SelectedText is { } before && before.Table == text.Table && before.Key == text.Key;
        SelectedPart = text is null ? 0 : same ? (SelectedPart + 1) % text.All.Count : 0;
        SelectedText = text;
        Select(text is null ? null : _session?.Find(text.All[SelectedPart].Korean));
    }

    private string PartText(ScenePart part)
    {
        if (_row is not null && _draft.Length > 0 && string.Equals(_row.Korean, part.Korean, StringComparison.Ordinal))
        {
            return _draft;
        }

        return _session?.Find(part.Korean)?.Current ?? part.Korean;
    }

    public void Place(SceneText text, int x, int y, int width)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (_session is null)
        {
            return;
        }

        if (text.Movable)
        {
            _session.SetLayout(text.Ucf, text.XKey!, Math.Max(0, x));
            _session.SetLayout(text.Ucf, text.YKey!, Math.Max(0, y));
        }

        if (text.Resizable)
        {
            if (text.WidthSite is not null)
            {
                _session.SetSite(text.WidthSite, width);
            }
            else
            {
                _session.SetLayout(text.Ucf, text.WidthKey!, Math.Max(1, width));
            }
        }

        SelectedText = _session.Scene(Window)?.Texts.FirstOrDefault(item => item.Table == text.Table && item.Key == text.Key);
        Evaluate();
        Raise();
    }

    public bool ResetLayout()
    {
        if (_session is null || !_session.ResetLayout(Window))
        {
            return false;
        }

        SelectedText = null;
        Evaluate();
        Raise();
        return true;
    }

    public static IReadOnlyList<ClientLanguage> Languages { get; } = [.. ClientLanguage.All.Where(language => !language.IsKorean)];

    public ClientLanguage Selected
    {
        get => _selected;
        set
        {
            if (Busy || ReferenceEquals(_selected, value) || value is null || value.IsKorean)
            {
                return;
            }

            _selected = value;
            Rebuild();
        }
    }

    public bool Busy { get; private set; }

    public double Progress { get; private set; }

    public string ProgressText { get; private set; } = string.Empty;

    public string NoteText { get; private set; } = string.Empty;

    public string ErrorText { get; private set; } = string.Empty;

    public string ResultText { get; private set; } = string.Empty;

    public bool HasClientText => _catalog.Count > 0;

    public bool IsLoaded => _loaded;

    public StudioSession? Session => _session;

    public IReadOnlyList<StudioRow> Matches { get; private set; } = [];

    public int Total => _session?.Rows.Count ?? 0;

    public int OwnCount => _session?.OwnCount ?? 0;

    public IReadOnlyList<StudioRow> Shown => Matches;

    public IReadOnlyDictionary<StudioKind, int> KindCounts => _kindCounts;

    public int KindTotal => _kindCounts.Values.Sum();

    public string Query
    {
        get => _query;
        set
        {
            _query = value ?? string.Empty;
            Search();
            Raise();
        }
    }

    public StudioFilter Filter
    {
        get => _filter;
        set
        {
            _filter = value;
            Search();
            Raise();
        }
    }

    public StudioKind? Kind
    {
        get => _kind;
        set
        {
            _kind = value;
            Search();
            Raise();
        }
    }

    public StudioRow? Row => _row;

    public string Draft => _draft;

    public IReadOnlyList<string> DraftProblems { get; private set; } = [];

    public IReadOnlyList<string> DraftWarnings { get; private set; } = [];

    public bool CanEdit => !Busy && _row is not null;

    public bool DraftChanged => _row is not null && !string.Equals(_draft, _row.Current ?? string.Empty, StringComparison.Ordinal);

    public bool CanSave => CanEdit && DraftChanged && DraftProblems.Count == 0 && _draft.Length > 0;

    public bool CanRevert => CanEdit && _row!.HasOwn;

    public bool CanApply => !Busy && _backend.ClientFolder.Length > 0 && Directory.Exists(_backend.ClientFolder);

    public bool CanShare => !Busy && _session is not null;

    public bool CanImport => !Busy && _session is not null;

    public bool CanExport => !Busy && _session is not null && _session.OwnCount > 0;

    public string OwnPath => _session?.OwnPath ?? string.Empty;

    public async Task ShownAsync()
    {
        var folder = _backend.ClientFolder;
        if (!_loaded || !string.Equals(folder, _loadedClient, StringComparison.OrdinalIgnoreCase))
        {
            await LoadAsync(folder).ConfigureAwait(true);
        }
    }

    public void Select(StudioRow? row)
    {
        _row = row;
        if (SelectedText is not null && (row is null || !string.Equals(SelectedText.Korean, row.Korean, StringComparison.Ordinal)))
        {
            SelectedText = null;
        }

        _draft = row is null ? string.Empty : row.Current ?? string.Empty;
        ResultText = string.Empty;
        ErrorText = string.Empty;
        Evaluate();
        Raise();
    }

    public void Edit(string text)
    {
        _draft = text ?? string.Empty;
        Evaluate();
        Raise();
    }

    public bool Save()
    {
        if (_session is null || _row is null || !CanSave)
        {
            return false;
        }

        ErrorText = string.Empty;
        try
        {
            var result = _session.Save(_row.Korean, _draft);
            if (!result.Saved)
            {
                Evaluate();
                Raise();
                return false;
            }

            ResultText = TranslatorMessages.Text(TranslatorMessages.StudioSavedLine);
            Evaluate();
            Search();
        }
        catch (TranslatorException ex)
        {
            ErrorText = ex.Text();
        }

        Raise();
        return ErrorText.Length == 0;
    }

    public bool Revert()
    {
        if (_session is null || _row is null || !CanRevert)
        {
            return false;
        }

        ErrorText = string.Empty;
        try
        {
            _session.Revert(_row.Korean);
            _draft = _row.Current ?? string.Empty;
            ResultText = TranslatorMessages.Text(TranslatorMessages.StudioRevertedLine);
            Evaluate();
            Search();
        }
        catch (TranslatorException ex)
        {
            ErrorText = ex.Text();
        }

        Raise();
        return ErrorText.Length == 0;
    }

    public void Export(string path)
    {
        if (_session is null)
        {
            return;
        }

        ErrorText = string.Empty;
        try
        {
            _session.Export(path);
            ResultText = TranslatorMessages.Text(TranslatorMessages.StudioExported, _session.OwnCount, path);
        }
        catch (TranslatorException ex)
        {
            ErrorText = ex.Text();
        }

        Raise();
    }

    public void Import(string path)
    {
        if (_session is null)
        {
            return;
        }

        ErrorText = string.Empty;
        try
        {
            var result = _session.Import(path);
            ResultText = TranslatorMessages.Text(TranslatorMessages.StudioImported, result.Imported, result.Same, result.Rejected.Count);
            if (result.Rejected.Count > 0)
            {
                ErrorText = string.Join('\n', result.Rejected.Take(5).Select(item => Shorten(item.Korean) + ": " + string.Join(' ', item.Problems.Select(problem => problem.Text()))));
            }

            Search();
            if (_row is not null)
            {
                _draft = _row.Current ?? string.Empty;
                Evaluate();
            }
        }
        catch (TranslatorException ex)
        {
            ErrorText = ex.Text();
        }

        Raise();
    }

    public async Task ApplyAsync()
    {
        if (!CanApply)
        {
            return;
        }

        var language = _selected;
        var folder = _backend.ClientFolder;
        Busy = true;
        Progress = 0;
        ProgressText = TranslatorMessages.Text(TranslatorMessages.StudioWorking);
        ErrorText = string.Empty;
        ResultText = string.Empty;
        Raise();
        var report = new Reporter(this);
        try
        {
            var result = await Task.Run(() =>
            {
                var applied = _backend.Apply(language, folder, report);
                _backend.SaveLanguage(language);
                return applied;
            }).ConfigureAwait(true);
            ResultText = result.Summary + "\n" + TranslatorMessages.Text(TranslatorMessages.StudioRestartClient);
        }
        catch (TranslatorException ex)
        {
            ErrorText = ex.Text();
        }
        catch (HostingException ex)
        {
            ErrorText = ex.Message;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ErrorText = ex.Message;
        }
        finally
        {
            Busy = false;
            Progress = 0;
            ProgressText = string.Empty;
        }

        Raise();
    }

    private static string Shorten(string text) => text.Length <= 30 ? text : text[..30] + "...";

    private async Task LoadAsync(string folder)
    {
        Busy = true;
        Progress = 0;
        ProgressText = TranslatorMessages.Text(TranslatorMessages.StudioReading);
        NoteText = string.Empty;
        ErrorText = string.Empty;
        Raise();
        var catalog = StudioCatalog.Empty;
        try
        {
            if (folder.Length == 0 || !Directory.Exists(folder))
            {
                NoteText = TranslatorMessages.Text(TranslatorMessages.StudioNoClient);
            }
            else
            {
                catalog = await Task.Run(() => _backend.LoadCatalog(folder, fraction =>
                {
                    Progress = Math.Clamp(fraction, 0, 1);
                    ProgressText = TranslatorMessages.Text(TranslatorMessages.StudioReadingPercent, (Progress * 100).ToString("F0", CultureInfo.InvariantCulture));
                    Raise();
                })).ConfigureAwait(true);
            }
        }
        catch (TranslatorException ex)
        {
            NoteText = ex.Text() + " " + TranslatorMessages.Text(TranslatorMessages.StudioNoClient);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            NoteText = ex.Message + " " + TranslatorMessages.Text(TranslatorMessages.StudioNoClient);
        }
        finally
        {
            Busy = false;
            Progress = 0;
            ProgressText = string.Empty;
        }

        _catalog = catalog;
        _loadedClient = folder;
        _loaded = true;
        Rebuild();
    }

    private void Rebuild()
    {
        _row = null;
        _draft = string.Empty;
        try
        {
            _session = new StudioSession(_selected, _backend.TranslationsFolder, _catalog, _loadedClient.Length > 0 && _catalog.Count > 0 ? _loadedClient : null);
            ErrorText = string.Empty;
        }
        catch (TranslatorException ex)
        {
            _session = null;
            ErrorText = ex.Text();
        }

        Search();
        Evaluate();
        Raise();
    }

    private void Search()
    {
        IReadOnlyList<StudioRow> found = _session is null ? [] : _session.Search(_query, _filter);
        var counts = new Dictionary<StudioKind, int>();
        foreach (var row in found)
        {
            counts[row.Kind] = counts.GetValueOrDefault(row.Kind) + 1;
        }

        _kindCounts = counts;
        Matches = _kind is { } wanted ? [.. found.Where(row => row.Kind == wanted)] : found;
    }

    private void Evaluate()
    {
        if (_session is null || _row is null)
        {
            DraftProblems = [];
            DraftWarnings = [];
            return;
        }

        DraftProblems = _draft.Length == 0 ? [] : [.. _session.Check(_row.Korean, _draft).Select(problem => problem.Text())];
        DraftWarnings = DraftProblems.Count > 0 || _draft.Length == 0
            ? []
            : [.. _session.TooLong(_row, _draft).Select(item => TranslatorMessages.Text(TranslatorMessages.StudioTooLong, item.Text, item.Box, item.Ucf, item.Key))];
    }

    private void Raise() => Changed?.Invoke();

    private sealed class Reporter(TranslationStudioModel model) : IProgress<TranslatorProgress>
    {
        public void Report(TranslatorProgress value)
        {
            model.Progress = Math.Clamp(value.Fraction, 0, 1);
            model.ProgressText = value.Message + " (" + (model.Progress * 100).ToString("F0", CultureInfo.InvariantCulture) + " %)";
            model.Raise();
        }
    }
}
