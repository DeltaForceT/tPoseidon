using System.Globalization;
using tPoseidon.Core.Common.Launcher;
using tPoseidon.Hosting;
using tPoseidon.LauncherKit;
using tPoseidon.Ui;

namespace tPoseidon.Launcher;

public sealed record LanguageChoice(string Service, LauncherStr Key)
{
    public string Label => Loc.T(Key);
}

public enum ChannelStatus
{
    Unknown,
    Checking,
    Online,
    Maintenance,
    Offline,
}

public enum LauncherUpdateState
{
    None,
    Downloading,
    Ready,
    Failed,
}

public enum SessionState
{
    SignedOut,
    Working,
    UpdateFailed,
    Ready,
}

public sealed class LauncherModel
{
    public static readonly IReadOnlyList<LanguageChoice> Languages =
    [
        new(ClientFolder.AutomaticService, LauncherStr.LauncherLauncherModelAutomaticFromTheGameData),
        new(ClientFolder.KoreanService, LauncherStr.LauncherLauncherModelKorean),
        new(ClientFolder.EnglishService, LauncherStr.LauncherLauncherModelEnglish),
    ];

    private readonly LauncherSettings _settings;
    private readonly string _settingsPath;
    private readonly ITicketService _tickets;
    private static readonly int ShopPort = new PortSettings().Shop;

    private readonly IClientHost _client;
    private readonly ClientUpdater _updater;
    private readonly Branding? _branding;
    private readonly IClientSetupStore? _setupStore;
    private readonly ManifestTrust _trust;
    private Task _lastRefresh = Task.CompletedTask;
    private readonly LauncherSelfUpdater? _selfUpdater;
    private LauncherStage? _pendingLauncher;
    private string? _password;
    private string? _serverService;

    public LauncherModel(LauncherSettings settings, string settingsPath, ITicketService tickets, IClientHost client, ClientUpdater updater, Branding? branding = null, IClientSetupStore? setupStore = null, LauncherSelfUpdater? selfUpdater = null)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _settingsPath = settingsPath ?? throw new ArgumentNullException(nameof(settingsPath));
        _tickets = tickets ?? throw new ArgumentNullException(nameof(tickets));
        _client = client ?? throw new ArgumentNullException(nameof(client));
        _updater = updater ?? throw new ArgumentNullException(nameof(updater));
        _branding = branding;
        _setupStore = setupStore;
        _trust = new ManifestTrust(branding?.Spec.PublicKey);
        _selfUpdater = selfUpdater;
        if (selfUpdater?.TakeUnseenFailure() is { } failure)
        {
            Notice = new LauncherNotice(BannerKind.Warning, Loc.F(LauncherStr.LauncherLauncherModelTheLauncherWasNotUpdated, failure.Version), Loc.F(LauncherStr.LauncherLauncherModelYouCanKeepPlayingWith, failure.Reason));
        }

        if (_branding is not null)
        {
            _settings.Language = _branding.Spec.Language;
        }

        if (!Languages.Any(choice => choice.Service == _settings.Language))
        {
            _settings.Language = ClientFolder.AutomaticService;
        }

        ClientCheck = CheckClient(_settings.ClientFolder);
        ClientIntegrity = CheckIntegrity(_settings.ClientFolder, ClientCheck);
        if (_branding is null && SelectedServer is null && _settings.Servers.Count > 0)
        {
            _settings.SelectedServer = _settings.Servers[0].Address;
        }
    }

    public event Action? Changed;

    public string ClientFolderPath => _settings.ClientFolder;

    public ClientCheck ClientCheck { get; private set; }

    public ClientIntegrityResult? ClientIntegrity { get; private set; }

    public bool Locked => _branding is not null;

    public Branding? Branding => _branding;

    public bool OptionsAvailable => _setupStore is not null;

    public SessionState Session { get; private set; }

    public IReadOnlyList<ServerFile> Servers => _branding is null ? _settings.Servers : [_branding.Server];

    public ServerFile? SelectedServer => _branding is null
        ? _settings.Servers.FirstOrDefault(server => SameAddress(server.Address, _settings.SelectedServer))
        : _branding.Server;

    public string Account => _settings.Account;

    public string Language => _settings.Language;

    public bool Busy { get; private set; }

    public ChannelStatus Status { get; private set; }

    public string StatusDetail { get; private set; } = "";

    public LauncherManifest? Manifest { get; private set; }

    public ChannelTrust Trust { get; private set; }

    public LauncherUpdateState LauncherUpdate { get; private set; }

    public string? LauncherUpdateVersion => _pendingLauncher?.Version;

    public bool CanGoBackToEarlierLauncher => _selfUpdater?.CanGoBack == true;

    public byte[]? BannerImage { get; private set; }

    public IReadOnlyDictionary<string, byte[]> NewsPictures { get; private set; } = new Dictionary<string, byte[]>();

    public UpdatePlan Plan { get; private set; } = UpdatePlan.Empty;

    public double ProgressFraction { get; private set; }

    public string ProgressText { get; private set; } = "";

    public string ContentSummary { get; private set; } = "";

    public string DisplayName => _branding?.Spec.ServerName ?? Manifest?.Name ?? SelectedServer?.Name ?? "tPoseidon";

    public string? AccentColor => _branding?.Spec.AccentColor ?? Manifest?.Color ?? SelectedServer?.Color;

    public string? Note => SelectedServer?.Note;

    public LauncherNotice? Notice { get; private set; }

    public bool NeedsSetup => !ClientCheck.Ok || Servers.Count == 0;

    public void ReportProblem(string problem)
    {
        Notice = new LauncherNotice(BannerKind.Warning, problem, null);
        Changed?.Invoke();
    }

    public void SetClientFolder(string folder)
    {
        var trimmed = (folder ?? "").Trim().Trim('"');
        _settings.ClientFolder = Normalized(trimmed);
        ClientCheck = CheckClient(_settings.ClientFolder);
        ClientIntegrity = CheckIntegrity(_settings.ClientFolder, ClientCheck);
        ForgetSession();
        Notice = null;
        Save();
        Changed?.Invoke();
    }

    public bool AddServer(string name, string address, string? webUrl, string? note)
    {
        if (RefuseWhenLocked())
        {
            return false;
        }

        ServerFile server;
        try
        {
            var trimmedAddress = (address ?? "").Trim();
            server = new ServerFile(string.IsNullOrWhiteSpace(name) ? trimmedAddress : name, trimmedAddress, webUrl, note).Validated();
        }
        catch (HostingException ex)
        {
            Notice = LauncherNotice.From(ex);
            Changed?.Invoke();
            return false;
        }

        Store(server);
        return true;
    }

    public bool ImportServerFile(string path)
    {
        if (RefuseWhenLocked())
        {
            return false;
        }

        ServerFile server;
        try
        {
            server = ServerFile.Read(path);
        }
        catch (HostingException ex)
        {
            Notice = LauncherNotice.From(ex);
            Changed?.Invoke();
            return false;
        }

        Store(server);
        return true;
    }

    public void SelectServer(string address)
    {
        if (_branding is not null || !_settings.Servers.Any(server => SameAddress(server.Address, address)))
        {
            return;
        }

        _settings.SelectedServer = address;
        ForgetSession();
        Notice = null;
        Save();
        Changed?.Invoke();
    }

    public void RemoveSelectedServer()
    {
        if (_branding is not null || SelectedServer is not { } selected)
        {
            return;
        }

        _settings.Servers.Remove(selected);
        _settings.SelectedServer = _settings.Servers.Count > 0 ? _settings.Servers[0].Address : "";
        ForgetSession();
        Notice = null;
        Save();
        Changed?.Invoke();
    }

    public void SetAccount(string account)
    {
        _settings.Account = (account ?? "").Trim();
        Save();
    }

    public void SetLanguage(string service)
    {
        if (_branding is null && Languages.Any(choice => choice.Service == service))
        {
            _settings.Language = service;
            Save();
        }
    }

    public static TimeSpan StatusInterval { get; } = TimeSpan.FromSeconds(30);

    public async Task<bool> PollStatusAsync(CancellationToken ct)
    {
        if (Busy || Status == ChannelStatus.Checking || SelectedServer is not { } server)
        {
            return false;
        }

        var seen = await ProbeAsync(server, ct).ConfigureAwait(true);
        if (seen is not { } now || Busy || Status == ChannelStatus.Checking || !ReferenceEquals(SelectedServer, server))
        {
            return false;
        }

        if (now.Status == Status && (now.Status != ChannelStatus.Maintenance || now.Detail == StatusDetail))
        {
            return false;
        }

        await RefreshChannelAsync(ct).ConfigureAwait(true);
        return true;
    }

    private async Task<(ChannelStatus Status, string Detail)?> ProbeAsync(ServerFile server, CancellationToken ct)
    {
        try
        {
            var fetched = await FetchManifestAsync(server, ct).ConfigureAwait(true);
            var maintenance = fetched?.Manifest.Maintenance;
            return string.IsNullOrWhiteSpace(maintenance) ? (ChannelStatus.Online, "") : (ChannelStatus.Maintenance, maintenance);
        }
        catch (PlayFailure failure)
        {
            return (failure.Reason is PlayFailureReason.UpdateFailed or PlayFailureReason.UpdatesNotTrusted ? ChannelStatus.Online : ChannelStatus.Offline, failure.Summary);
        }
        catch (OperationCanceledException)
        {
            return null;
        }
    }

    private void MarkReachable()
    {
        if (Status is ChannelStatus.Offline or ChannelStatus.Unknown)
        {
            Status = ChannelStatus.Online;
            StatusDetail = "";
        }
    }

    public Task RefreshChannelAsync(CancellationToken ct)
    {
        var next = RefreshAfterAsync(_lastRefresh, ct);
        _lastRefresh = next;
        return next;
    }

    private async Task RefreshAfterAsync(Task previous, CancellationToken ct)
    {
        await Task.WhenAny(previous).ConfigureAwait(true);
        await RefreshChannelCoreAsync(ct).ConfigureAwait(true);
    }

    private async Task RefreshChannelCoreAsync(CancellationToken ct)
    {
        if (SelectedServer is not { } server)
        {
            ClearChannel(ChannelStatus.Unknown, "");
            Changed?.Invoke();
            return;
        }

        ClearChannel(ChannelStatus.Checking, "");
        Changed?.Invoke();
        try
        {
            var fetched = await FetchManifestAsync(server, ct).ConfigureAwait(true);
            if (!ReferenceEquals(SelectedServer, server))
            {
                return;
            }

            if (fetched is not { } channel)
            {
                ClearChannel(ChannelStatus.Online, "");
            }
            else
            {
                var (manifest, trust) = channel;
                var banner = manifest.Banner is null ? null : await _updater.Source.GetImageAsync(server.WebAddress(ShopPort, UpdateChannelPaths.Banner), ct).ConfigureAwait(true);
                var pictures = await LoadNewsPicturesAsync(server, manifest, ct).ConfigureAwait(true);
                var plan = ClientCheck.Ok ? await Task.Run(() => ClientUpdater.Plan(_settings.ClientFolder, manifest), ct).ConfigureAwait(true) : UpdatePlan.Empty;
                if (!ReferenceEquals(SelectedServer, server))
                {
                    return;
                }

                ClearChannel(string.IsNullOrWhiteSpace(manifest.Maintenance) ? ChannelStatus.Online : ChannelStatus.Maintenance, manifest.Maintenance ?? "");
                Manifest = manifest;
                Trust = trust;
                BannerImage = banner;
                NewsPictures = pictures;
                Plan = plan;
                if (manifest.Launcher is { } release && _trust.Required && trust == ChannelTrust.Verified)
                {
                    await PrepareLauncherUpdateAsync(server, release, ct).ConfigureAwait(true);
                }
            }
        }
        catch (PlayFailure failure)
        {
            ClearChannel(failure.Reason is PlayFailureReason.UpdateFailed or PlayFailureReason.UpdatesNotTrusted ? ChannelStatus.Online : ChannelStatus.Offline, failure.Summary);
            Notice = LauncherNotice.From(failure);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ClearChannel(ChannelStatus.Online, "");
            Notice = LauncherNotice.Error(Loc.T(LauncherStr.LauncherLauncherModelYourClientFilesCouldNot), ex.Message);
        }
        catch (OperationCanceledException)
        {
            ClearChannel(ChannelStatus.Unknown, "");
        }

        Changed?.Invoke();
    }

    public bool RestoreGameData()
    {
        if (!ClientCheck.Ok)
        {
            Notice = ClientNotice();
            Changed?.Invoke();
            return false;
        }

        var result = ClientContentStep.Restore(_settings.ClientFolder, ClientIsRunning);
        ContentSummary = result.Summary;
        Notice = result.Notice;
        Changed?.Invoke();
        return result.Kind == tPoseidon.Core.Content.ContentOutcomeKind.Restored;
    }

    public bool UndoLastUpdate()
    {
        if (!ClientCheck.Ok)
        {
            Notice = ClientNotice();
            Changed?.Invoke();
            return false;
        }

        try
        {
            var undone = ClientUpdater.Undo(_settings.ClientFolder);
            Notice = undone
                ? new LauncherNotice(BannerKind.Success, Loc.T(LauncherStr.LauncherLauncherModelTheLastUpdateWasUndone), Loc.T(LauncherStr.LauncherLauncherModelYourClientFilesAreBack))
                : new LauncherNotice(BannerKind.Info, Loc.T(LauncherStr.LauncherLauncherModelThereIsNoUpdateTo), null);
            return undone;
        }
        catch (Exception ex) when (ex is HostingException or IOException or UnauthorizedAccessException)
        {
            Notice = LauncherNotice.Error(Loc.T(LauncherStr.LauncherLauncherModelTheUpdateCouldNotBe), ex.Message);
            return false;
        }
        finally
        {
            Changed?.Invoke();
        }
    }

    public async Task SignInAsync(string account, string password, CancellationToken ct)
    {
        if (Busy || Session is SessionState.Ready or SessionState.UpdateFailed)
        {
            return;
        }

        if (LauncherUpdate == LauncherUpdateState.Ready)
        {
            Notice = new LauncherNotice(BannerKind.Info, Loc.T(LauncherStr.LauncherLauncherModelRestartTheLauncherFirst), Loc.T(LauncherStr.LauncherLauncherModelANewLauncherVersionIs));
            Changed?.Invoke();
            return;
        }

        SetAccount(account);
        if (Problem(password) is { } problem)
        {
            Notice = problem;
            Changed?.Invoke();
            return;
        }

        var server = SelectedServer!;
        if (ClientIsRunning())
        {
            Notice = LauncherNotice.From(new PlayFailure(PlayFailureReason.ClientRunning, Loc.T(LauncherStr.LauncherLauncherModelTheGameClientIsAlready)));
            Changed?.Invoke();
            return;
        }

        if (Status == ChannelStatus.Maintenance)
        {
            Notice = new LauncherNotice(BannerKind.Warning, Loc.T(LauncherStr.LauncherLauncherModelTheServerIsInMaintenance), StatusDetail);
            Changed?.Invoke();
            return;
        }

        Begin(Loc.T(LauncherStr.LauncherLauncherModelLoggingIn));
        try
        {
            _serverService = await _tickets.RequestAsync(server.TicketEndpoint(ShopPort), _settings.Account, password, ct).ConfigureAwait(true);
            MarkReachable();
            _password = password;
            await UpdateAsync(server, ct).ConfigureAwait(true);
        }
        catch (HostingException ex)
        {
            Notice = LauncherNotice.From(ex);
            ForgetSession();
        }
        catch (OperationCanceledException)
        {
            Notice = new LauncherNotice(BannerKind.Warning, Loc.T(LauncherStr.LauncherLauncherModelCancelled), null);
            ForgetSession();
        }
        finally
        {
            End();
        }

        Changed?.Invoke();
    }

    public async Task RetryUpdateAsync(CancellationToken ct)
    {
        if (Busy || Session != SessionState.UpdateFailed || SelectedServer is not { } server)
        {
            return;
        }

        Begin(Loc.T(LauncherStr.LauncherLauncherModelCheckingForUpdates));
        try
        {
            await UpdateAsync(server, ct).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            Notice = new LauncherNotice(BannerKind.Warning, Loc.T(LauncherStr.LauncherLauncherModelCancelled), null);
            Session = SessionState.UpdateFailed;
        }
        finally
        {
            End();
        }

        Changed?.Invoke();
    }

    public async Task PlayAsync(CancellationToken ct)
    {
        if (Busy || Session != SessionState.Ready || _password is null || SelectedServer is not { } server)
        {
            return;
        }

        if (ClientIsRunning())
        {
            Notice = LauncherNotice.From(new PlayFailure(PlayFailureReason.ClientRunning, Loc.T(LauncherStr.LauncherLauncherModelTheGameClientIsAlready)));
            Changed?.Invoke();
            return;
        }

        Begin(Loc.T(LauncherStr.LauncherLauncherModelLoggingIn));
        var started = false;
        try
        {
            _serverService = await _tickets.RequestAsync(server.TicketEndpoint(ShopPort), _settings.Account, _password, ct).ConfigureAwait(true);
            MarkReachable();
            ApplyDisplay();
            var target = _client.Start(Launch(server));
            Notice = new LauncherNotice(BannerKind.Success, Loc.T(LauncherStr.LauncherLauncherModelStarted), Loc.F(LauncherStr.LauncherLauncherModelTheGameClientIsStarting, target));
            started = true;
        }
        catch (PlayFailure failure) when (failure.Reason is PlayFailureReason.WrongPassword or PlayFailureReason.TooManyAttempts)
        {
            Notice = LauncherNotice.From(failure);
            ForgetSession();
        }
        catch (HostingException ex)
        {
            Notice = LauncherNotice.From(ex);
            Session = SessionState.Ready;
        }
        catch (OperationCanceledException)
        {
            Notice = new LauncherNotice(BannerKind.Warning, Loc.T(LauncherStr.LauncherLauncherModelCancelled), null);
            Session = SessionState.Ready;
        }
        finally
        {
            if (started)
            {
                ForgetSession();
            }

            End();
        }

        Changed?.Invoke();
    }

    public void SignOut()
    {
        ForgetSession();
        Notice = null;
        Changed?.Invoke();
    }

    public ClientSetup LoadClientSetup()
    {
        var store = _setupStore ?? throw new InvalidOperationException("The client settings are not available on this computer.");
        try
        {
            return store.Load(SetupProfile());
        }
        catch (HostingException ex)
        {
            Notice = LauncherNotice.From(ex);
            Changed?.Invoke();
            return ClientSetup.Defaults;
        }
    }

    public bool SaveClientSetup(ClientSetup setup)
    {
        var store = _setupStore ?? throw new InvalidOperationException("The client settings are not available on this computer.");
        if (ClientIsRunning())
        {
            Notice = new LauncherNotice(BannerKind.Warning, Loc.T(LauncherStr.LauncherLauncherModelCloseTheGameClientFirst), Loc.T(LauncherStr.LauncherLauncherModelTheClientOnlyReadsIts));
            Changed?.Invoke();
            return false;
        }

        try
        {
            store.Save(SetupProfile(), setup);
            _settings.Display = new ClientDisplay(setup.Width, setup.Height, setup.FullScreen);
            Save();
            Notice = new LauncherNotice(BannerKind.Success, Loc.T(LauncherStr.LauncherLauncherModelOptionsSaved), Loc.T(LauncherStr.LauncherLauncherModelTheyApplyTheNextTime));
            return true;
        }
        catch (HostingException ex)
        {
            Notice = LauncherNotice.From(ex);
            return false;
        }
        finally
        {
            Changed?.Invoke();
        }
    }

    public bool DisplayAvailable => _setupStore is not null && ClientCheck.Ok;

    public ClientDisplay CurrentDisplay()
    {
        if (_settings.Display is { } chosen)
        {
            return chosen;
        }

        if (_setupStore is null || !ClientCheck.Ok)
        {
            return ClientDisplay.Default;
        }

        try
        {
            return _setupStore.ReadDisplay(SetupProfile());
        }
        catch (HostingException ex)
        {
            Notice = LauncherNotice.From(ex);
            return ClientDisplay.Default;
        }
    }

    public void ChooseDisplay(ClientDisplay display)
    {
        ArgumentNullException.ThrowIfNull(display);
        _settings.Display = ClientDisplay.Validated(display);
        Save();
    }

    private void ApplyDisplay()
    {
        if (_setupStore is { } store && _settings.Display is { } display)
        {
            store.SaveDisplay(SetupProfile(), display);
        }
    }

    public string SetupProfileName() =>
        ClientSetupProfile.NameFor(ClientCheck.Ok ? ClientFolder.ServiceFor(_settings.ClientFolder, LaunchService(_settings.Language, _serverService)) : LaunchService(_settings.Language, _serverService));

    public ClientSetupProfile SetupProfile()
    {
        if (!ClientCheck.Ok)
        {
            throw new HostingException(Loc.T(LauncherStr.LauncherLauncherModelPickYourGameClientFolder), Loc.T(LauncherStr.LauncherLauncherModelTheClientSettingsBelongTo), null);
        }

        byte[] executable;
        try
        {
            executable = File.ReadAllBytes(Path.Combine(_settings.ClientFolder, ClientCheck.Executable));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new HostingException(Loc.F(LauncherStr.LauncherLauncherModelTheClientCouldNotBe, ex.Message), Loc.T(LauncherStr.LauncherLauncherModelCloseTheGameClientThen), ex);
        }

        var company = ClientSetupProfile.CompanyIn(executable)
            ?? throw new HostingException(Loc.T(LauncherStr.LauncherLauncherModelThisClientDoesNotSay), Loc.T(LauncherStr.LauncherLauncherModelUseTheKrClient), null);
        return new ClientSetupProfile(company, SetupProfileName());
    }

    public LauncherNotice? Problem(string password)
    {
        if (!ClientCheck.Ok)
        {
            return ClientNotice();
        }

        if (SelectedServer is null)
        {
            return LauncherNotice.Error(Loc.T(LauncherStr.LauncherLauncherModelPickAServer), Loc.T(LauncherStr.LauncherLauncherModelAddAServerByIts));
        }

        if (_settings.Account.Length == 0)
        {
            return LauncherNotice.Error(Loc.T(LauncherStr.LauncherLauncherModelEnterYourAccountName));
        }

        return string.IsNullOrEmpty(password) ? LauncherNotice.Error(Loc.T(LauncherStr.LauncherLauncherModelEnterYourPassword)) : null;
    }

    public LauncherNotice ClientNotice() =>
        _settings.ClientFolder.Length == 0
            ? LauncherNotice.Error(Loc.T(LauncherStr.LauncherLauncherModelPickYourGameClientFolder2), Loc.T(LauncherStr.LauncherLauncherModelChooseTheFolderThatHolds))
            : LauncherNotice.Error(Loc.T(LauncherStr.LauncherLauncherModelThisClientFolderIsNot), string.Join("; ", ClientCheck.Problems) + ".");

    private static string Megabytes(long bytes) =>
        Loc.F(LauncherStr.LauncherLauncherModelMb, (bytes / 1048576.0).ToString("0.#", CultureInfo.InvariantCulture));

    private async Task UpdateAsync(ServerFile server, CancellationToken ct)
    {
        ProgressText = Loc.T(LauncherStr.LauncherLauncherModelCheckingForUpdates);
        Changed?.Invoke();
        try
        {
            var fetched = await FetchManifestAsync(server, ct).ConfigureAwait(true);
            if (fetched is { } channel)
            {
                var (manifest, trust) = channel;
                Trust = trust;
                if (!string.IsNullOrWhiteSpace(manifest.Maintenance))
                {
                    Status = ChannelStatus.Maintenance;
                    StatusDetail = manifest.Maintenance;
                    Notice = new LauncherNotice(BannerKind.Warning, Loc.T(LauncherStr.LauncherLauncherModelTheServerIsInMaintenance), manifest.Maintenance);
                    ForgetSession();
                    return;
                }

                Status = ChannelStatus.Online;
                StatusDetail = "";
                Manifest = manifest;
                await InstallAsync(server, manifest, ct).ConfigureAwait(true);
                await PrepareGameDataAsync(server, manifest.Packs is not null, ct).ConfigureAwait(true);
                var content = await new ClientContentStep(_updater.Source).RunAsync(
                    clientFolder: _settings.ClientFolder,
                    release: manifest.Packs,
                    fileUrl: name => server.WebAddress(ShopPort, UpdateChannelPaths.ContentFile(name)),
                    clientRunning: ClientIsRunning,
                    progress: text =>
                    {
                        ProgressText = text;
                        Changed?.Invoke();
                    },
                    ct).ConfigureAwait(true);
                ContentSummary = content.Summary;
                Session = SessionState.Ready;
                Notice = content.Notice;
                return;
            }

            Session = SessionState.Ready;
            Notice = null;
        }
        catch (HostingException ex)
        {
            Notice = LauncherNotice.From(ex);
            Session = SessionState.UpdateFailed;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Notice = LauncherNotice.Error(Loc.T(LauncherStr.LauncherLauncherModelYourClientFilesCouldNot), ex.Message);
            Session = SessionState.UpdateFailed;
        }
    }

    public bool RestartForLauncherUpdate()
    {
        if (LauncherUpdate != LauncherUpdateState.Ready || _selfUpdater is null || _pendingLauncher is null)
        {
            return false;
        }

        try
        {
            _selfUpdater.Restart(_pendingLauncher);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LauncherUpdate = LauncherUpdateState.Failed;
            Notice = LauncherNotice.Error(Loc.T(LauncherStr.LauncherLauncherModelTheLauncherCouldNotRestart), ex.Message);
            Changed?.Invoke();
            return false;
        }
    }

    public bool GoBackToEarlierLauncher()
    {
        if (_selfUpdater is null || !_selfUpdater.CanGoBack)
        {
            return false;
        }

        try
        {
            _selfUpdater.GoBack();
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Notice = LauncherNotice.Error(Loc.T(LauncherStr.LauncherLauncherModelTheLauncherCouldNotGo), ex.Message);
            Changed?.Invoke();
            return false;
        }
    }

    private async Task PrepareLauncherUpdateAsync(ServerFile server, LauncherRelease release, CancellationToken ct)
    {
        if (_selfUpdater is null || !_selfUpdater.Wants(release))
        {
            LauncherUpdate = LauncherUpdateState.None;
            _pendingLauncher = null;
            return;
        }

        Busy = true;
        LauncherUpdate = LauncherUpdateState.Downloading;
        ProgressFraction = 0;
        ProgressText = Loc.T(LauncherStr.LauncherLauncherModelDownloadingTheNewLauncher);
        Changed?.Invoke();
        try
        {
            var progress = new Progress<UpdateProgress>(update =>
            {
                ProgressFraction = update.TotalBytes == 0 ? 1 : (double)update.DoneBytes / update.TotalBytes;
                ProgressText = Loc.F(LauncherStr.LauncherLauncherModelDownloadingTheNewLauncher2, update.FileNumber, update.FileCount, update.Current);
                Changed?.Invoke();
            });
            _pendingLauncher = await _selfUpdater.StageAsync(release, path => server.WebAddress(ShopPort, UpdateChannelPaths.LauncherFile(path)), progress, ct).ConfigureAwait(true);
            LauncherUpdate = _pendingLauncher is null ? LauncherUpdateState.None : LauncherUpdateState.Ready;
            if (_pendingLauncher is not null)
            {
                Notice = new LauncherNotice(BannerKind.Info, Loc.T(LauncherStr.LauncherLauncherModelANewLauncherVersionIs2), Loc.T(LauncherStr.LauncherLauncherModelPressRestartToUpdateThe));
            }
        }
        catch (HostingException ex)
        {
            LauncherUpdate = LauncherUpdateState.Failed;
            Notice = new LauncherNotice(BannerKind.Warning, Loc.T(LauncherStr.LauncherLauncherModelTheLauncherCouldNotBe), Loc.F(LauncherStr.LauncherLauncherModelYouCanKeepPlayingWith, ex.Summary));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LauncherUpdate = LauncherUpdateState.Failed;
            Notice = new LauncherNotice(BannerKind.Warning, Loc.T(LauncherStr.LauncherLauncherModelTheLauncherCouldNotBe), Loc.F(LauncherStr.LauncherLauncherModelYouCanKeepPlayingWith, ex.Message));
        }
        finally
        {
            Busy = false;
            ProgressFraction = 0;
            ProgressText = "";
        }
    }

    private async Task<(LauncherManifest Manifest, ChannelTrust Trust)?> FetchManifestAsync(ServerFile server, CancellationToken ct)
    {
        var fetched = await _updater.Source.GetManifestAsync(server.WebAddress(ShopPort, UpdateChannelPaths.Manifest), server.WebAddress(ShopPort, UpdateChannelPaths.Signature), ct).ConfigureAwait(true);
        return fetched is null ? null : (fetched.Manifest, _trust.Check(fetched));
    }

    private async Task InstallAsync(ServerFile server, LauncherManifest manifest, CancellationToken ct)
    {
        var folder = _settings.ClientFolder;
        var plan = await Task.Run(() => ClientUpdater.Plan(folder, manifest), ct).ConfigureAwait(true);
        Plan = plan;
        if (!plan.IsEmpty)
        {
            var progress = new Progress<UpdateProgress>(update =>
            {
                ProgressFraction = update.TotalBytes == 0 ? 1 : (double)update.DoneBytes / update.TotalBytes;
                ProgressText = Loc.F(LauncherStr.LauncherLauncherModelUpdatingOf, update.FileNumber, update.FileCount, update.Current, Megabytes(update.DoneBytes), Megabytes(update.TotalBytes));
                Changed?.Invoke();
            });
            await _updater.ApplyAsync(folder, plan, path => server.WebAddress(ShopPort, UpdateChannelPaths.File(path)), progress, ct).ConfigureAwait(true);
        }

        ProgressText = Loc.T(LauncherStr.LauncherLauncherModelVerifyingYourFiles);
        Changed?.Invoke();
        var remaining = await Task.Run(() => ClientUpdater.Plan(folder, manifest), ct).ConfigureAwait(true);
        if (!remaining.IsEmpty)
        {
            throw new PlayFailure(PlayFailureReason.UpdateFailed, Loc.F(LauncherStr.LauncherLauncherModelFilesDidNotMatchThe, remaining.Changes.Count), Loc.T(LauncherStr.LauncherLauncherModelPressRetryIfItKeeps), null);
        }

        Plan = UpdatePlan.Empty;
        ProgressFraction = 1;
    }

    private void Begin(string text)
    {
        Busy = true;
        Session = SessionState.Working;
        Notice = null;
        ProgressFraction = 0;
        ProgressText = text;
        Changed?.Invoke();
    }

    private void End()
    {
        Busy = false;
        ProgressText = "";
        if (Session == SessionState.Working)
        {
            Session = SessionState.SignedOut;
        }
    }

    private void ForgetSession()
    {
        _password = null;
        Session = SessionState.SignedOut;
    }

    private async Task PrepareGameDataAsync(ServerFile server, bool hasPacks, CancellationToken ct)
    {
        if (!hasPacks || !ClientCheck.Ok || ClientIsRunning())
        {
            return;
        }

        var settings = Launch(server);
        var executable = Path.Combine(_settings.ClientFolder, ClientCheck.Executable);
        await Task.Run(() => tPoseidon.Hosting.Content.ContentPlayStep.PrepareClient(settings, executable, ClientIsRunning), ct).ConfigureAwait(true);
    }

    private bool ClientIsRunning() =>
        ClientCheck.Ok && _client.IsRunning(Path.Combine(_settings.ClientFolder, ClientCheck.Executable));

    private bool RefuseWhenLocked()
    {
        if (_branding is null)
        {
            return false;
        }

        Notice = LauncherNotice.Error(Loc.F(LauncherStr.LauncherLauncherModelThisLauncherIsForOnly, _branding.Spec.ServerName));
        Changed?.Invoke();
        return true;
    }

    private async Task<IReadOnlyDictionary<string, byte[]>> LoadNewsPicturesAsync(ServerFile server, LauncherManifest manifest, CancellationToken ct)
    {
        var pictures = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var name in manifest.News.Select(item => item.Picture).OfType<string>().Distinct(StringComparer.Ordinal))
        {
            if (await _updater.Source.GetImageAsync(server.WebAddress(ShopPort, UpdateChannelPaths.NewsPicture(name)), ct).ConfigureAwait(true) is { } bytes)
            {
                pictures[name] = bytes;
            }
        }

        return pictures;
    }

    private void ClearChannel(ChannelStatus status, string detail)
    {
        Status = status;
        StatusDetail = detail;
        Manifest = null;
        Trust = ChannelTrust.Unknown;
        BannerImage = null;
        NewsPictures = new Dictionary<string, byte[]>();
        Plan = UpdatePlan.Empty;
        ProgressFraction = 0;
        ProgressText = "";
    }

    private ClientIntegrityResult? CheckIntegrity(string folder, ClientCheck check) =>
        check.Ok && _branding is null ? tPoseidon.Hosting.ClientIntegrity.Check(folder) : null;

    private static ClientCheck CheckClient(string folder) =>
        folder.Length == 0 ? new ClientCheck(false, "", []) : ClientFolder.Check(folder);

    private static bool SameAddress(string left, string right) =>
        string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    public static string LaunchService(string language, string? serverService) =>
        serverService is not null && string.Equals(language, ClientFolder.AutomaticService, StringComparison.OrdinalIgnoreCase)
            ? serverService
            : language;

    private HostSettings Launch(ServerFile server)
    {
        var settings = new HostSettings { ClientFolder = _settings.ClientFolder };
        settings.Network.PublicAddress = server.Address;
        settings.Launch.Account = _settings.Account;
        settings.Launch.ServiceName = LaunchService(_settings.Language, _serverService);
        return settings;
    }

    private void Store(ServerFile server)
    {
        var existing = _settings.Servers.FindIndex(known => SameAddress(known.Address, server.Address));
        if (existing >= 0)
        {
            _settings.Servers[existing] = server;
        }
        else
        {
            _settings.Servers.Add(server);
        }

        _settings.SelectedServer = server.Address;
        Notice = new LauncherNotice(BannerKind.Success, Loc.F(LauncherStr.LauncherLauncherModelAdded, server.Name), server.Note);
        Save();
        Changed?.Invoke();
    }

    private static string Normalized(string folder)
    {
        if (folder.Length == 0)
        {
            return "";
        }

        try
        {
            return Path.GetFullPath(folder);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return folder;
        }
    }

    private void Save()
    {
        try
        {
            _settings.Save(_settingsPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Notice = LauncherNotice.Error(Loc.T(LauncherStr.LauncherLauncherModelYourLauncherSettingsCouldNot), ex.Message);
        }
    }
}
