using System.Globalization;
using tPoseidon.Core.Common;
using tPoseidon.Core.LibConfig;
using tPoseidon.Core.Translator;
using tPoseidon.Hosting;

namespace tPoseidon.Panel;

public interface IClientLanguageBackend
{
    string ClientFolder { get; }

    ClientLanguage? SavedLanguage { get; }

    ClientIntegrityResult Integrity(string clientFolder);

    TranslatorStatus Status(string clientFolder);

    TranslatorResult Apply(ClientLanguage language, string clientFolder, IProgress<TranslatorProgress> progress);

    TranslatorRestoreResult Restore(string clientFolder, IProgress<TranslatorProgress> progress);

    void SaveLanguage(ClientLanguage language);
}

public sealed class ClientTranslatorBackend(PanelHost host) : IClientLanguageBackend
{
    public string ClientFolder => host.Settings?.ClientFolder ?? "";

    public ClientLanguage? SavedLanguage => host.Settings is { } settings ? ClientLanguage.Find(settings.Launch.ClientLanguage) : null;

    public ClientIntegrityResult Integrity(string clientFolder) => ClientIntegrity.Check(clientFolder);

    public TranslatorStatus Status(string clientFolder) => ClientTranslator.Status(clientFolder);

    public TranslatorResult Apply(ClientLanguage language, string clientFolder, IProgress<TranslatorProgress> progress) =>
        ClientTranslator.Apply(language, clientFolder, SettingsFor(clientFolder, progress));

    public TranslatorRestoreResult Restore(string clientFolder, IProgress<TranslatorProgress> progress) =>
        ClientTranslator.Restore(clientFolder, SettingsFor(clientFolder, progress));

    public void SaveLanguage(ClientLanguage language)
    {
        var settings = host.Settings ?? throw new HostingException(Loc.T(Str.ContentPageTheServerIsNotSetUp), Loc.T(Str.ContentPageRunTheFirstTimeSetup), null);
        settings.Launch.ClientLanguage = language.Id;
        settings.Save(host.Paths);
    }

    private TranslatorSettings SettingsFor(string clientFolder, IProgress<TranslatorProgress> progress)
    {
        var executable = tPoseidon.Hosting.ClientScan.ClientScanContext.ForFolder(clientFolder).ExecutablePath;
        return new TranslatorSettings
        {
            TranslationsFolder = host.Paths.Translations,
            Progress = progress,
            ClientRunning = () => executable is not null && RunningClient.IsRunning(executable),
            GamePack = new GamePackLink(Path.Combine(ServerClientData.Folder(host.Paths), OverridePack.FileName), ServerClientData.Folder(host.Paths)),
        };
    }
}

public sealed class ClientLanguageModel
{
    private readonly IClientLanguageBackend _backend;
    private ClientLanguage _selected;

    public ClientLanguageModel(IClientLanguageBackend backend)
    {
        _backend = backend ?? throw new ArgumentNullException(nameof(backend));
        _selected = backend.SavedLanguage ?? ClientLanguage.Korean;
        Refresh();
    }

    public event Action? Changed;

    public static IReadOnlyList<ClientLanguage> Languages => ClientLanguage.All;

    public ClientLanguage Selected
    {
        get => _selected;
        set
        {
            if (Busy || ReferenceEquals(_selected, value))
            {
                return;
            }

            _selected = value ?? throw new ArgumentNullException(nameof(value));
            Raise();
        }
    }

    public string ClientFolder { get; private set; } = "";

    public bool Busy { get; private set; }

    public double Progress { get; private set; }

    public string ProgressText { get; private set; } = "";

    public string StatusText { get; private set; } = "";

    public string LaunchText { get; private set; } = "";

    public string IntegrityText { get; private set; } = "";

    public string IntegrityAdvice { get; private set; } = "";

    public bool IntegrityOk { get; private set; }

    public string ErrorText { get; private set; } = "";

    public string ResultText { get; private set; } = "";

    public TranslatorStatus? Status { get; private set; }

    public bool HasClient => ClientFolder.Length > 0 && Directory.Exists(ClientFolder);

    public bool CanApply => !Busy && HasClient && IntegrityOk;

    public bool CanRestore => !Busy && HasClient && Status is { State: not TranslatorState.NotTranslated };

    public bool CanChoose => !Busy;

    public void Refresh()
    {
        ClientFolder = _backend.ClientFolder;
        ErrorText = "";
        Status = null;
        IntegrityOk = false;
        IntegrityText = "";
        IntegrityAdvice = "";
        StatusText = "";
        if (!HasClient)
        {
            IntegrityText = Loc.T(Str.ClientLanguageNoClient);
        }
        else
        {
            var integrity = _backend.Integrity(ClientFolder);
            IntegrityOk = integrity.Unmodified;
            IntegrityText = integrity.Unmodified ? Loc.T(Str.ClientLanguageClientOk) : integrity.Message;
            IntegrityAdvice = integrity.Unmodified ? "" : integrity.Advice ?? "";
            Status = _backend.Status(ClientFolder);
            StatusText = StatusLine(Status);
        }

        LaunchText = _backend.SavedLanguage is { } saved
            ? Loc.F(Str.ClientLanguageGameStarts, saved.EnglishName)
            : Loc.T(Str.ClientLanguageNotChosen);
        Raise();
    }

    public Task ApplyAsync() => RunAsync(applying: true);

    public Task RestoreAsync() => RunAsync(applying: false);

    private static string StatusLine(TranslatorStatus status)
    {
        if (status.State is TranslatorState.NotTranslated || status.KoreanCells <= 0)
        {
            return status.Summary;
        }

        var percent = (status.TranslatedCells * 100.0 / status.KoreanCells).ToString("F1", CultureInfo.InvariantCulture);
        return status.Summary + " " + Loc.F(Str.ClientLanguageCoverage, status.TranslatedCells, status.KoreanCells, percent, status.UntranslatedCells);
    }

    private async Task RunAsync(bool applying)
    {
        if (Busy || (applying ? !CanApply : !CanRestore))
        {
            return;
        }

        var language = _selected;
        var folder = ClientFolder;
        Busy = true;
        Progress = 0;
        ProgressText = Loc.T(Str.ClientLanguageWorking);
        ErrorText = "";
        ResultText = "";
        Raise();
        var report = new Reporter(this);
        try
        {
            var summary = await Task.Run(() => applying ? ApplyNow(language, folder, report) : RestoreNow(folder, report)).ConfigureAwait(true);
            ResultText = summary;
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
            ProgressText = "";
        }

        var failure = ErrorText;
        var result = ResultText;
        Refresh();
        ErrorText = failure;
        ResultText = result;
        Raise();
    }

    private string ApplyNow(ClientLanguage language, string folder, IProgress<TranslatorProgress> report)
    {
        if (language.IsKorean)
        {
            var restored = _backend.Restore(folder, report);
            _backend.SaveLanguage(language);
            return restored.Summary;
        }

        var result = _backend.Apply(language, folder, report);
        _backend.SaveLanguage(language);
        return result.Summary;
    }

    private string RestoreNow(string folder, IProgress<TranslatorProgress> report)
    {
        var restored = _backend.Restore(folder, report);
        _backend.SaveLanguage(ClientLanguage.Korean);
        return restored.Summary;
    }

    private void Raise() => Changed?.Invoke();

    private sealed class Reporter(ClientLanguageModel model) : IProgress<TranslatorProgress>
    {
        public void Report(TranslatorProgress value)
        {
            model.Progress = Math.Clamp(value.Fraction, 0, 1);
            model.ProgressText = Loc.F(Str.ClientLanguageProgress, value.Message, (model.Progress * 100).ToString("F0", CultureInfo.InvariantCulture));
            model.Raise();
        }
    }
}
