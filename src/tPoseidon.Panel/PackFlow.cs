using System.Globalization;
using tPoseidon.Core.Content;
using tPoseidon.Core.LibConfig;
using tPoseidon.Core.Translator;
using tPoseidon.Hosting;

namespace tPoseidon.Panel;

public sealed record BackupRow(string Id, string Line);

public sealed class PackFlow
{
    private readonly IGameDataBackend _backend;

    public PackFlow(IGameDataBackend backend)
    {
        _backend = backend ?? throw new ArgumentNullException(nameof(backend));
    }

    public event Action? Changed;

    public event Action<OverridePack>? Restored;

    public event Action? Written;

    public Func<OverridePack?> Compose { get; set; } = () => null;

    public bool Busy { get; private set; }

    public string BusyText { get; private set; } = string.Empty;

    public string ErrorText { get; private set; } = string.Empty;

    public string ResultText { get; private set; } = string.Empty;

    public string ReloadText { get; private set; } = string.Empty;

    public string StatusText { get; private set; } = string.Empty;

    public bool NeedsRestart { get; private set; }

    public bool ClientPending { get; private set; }

    public bool ClientRunning { get; private set; }

    public string PackName { get; set; } = OverridePack.DefaultName;

    public bool PackEnabled { get; set; } = true;

    public IReadOnlyList<BackupRow> Backups { get; private set; } = [];

    public bool CanRestartServers => !Busy && NeedsRestart;

    public void LoadMeta(OverridePack pack)
    {
        ArgumentNullException.ThrowIfNull(pack);
        PackName = pack.Name;
        PackEnabled = pack.Enabled;
    }

    public void StartBusy(string text)
    {
        Busy = true;
        BusyText = text;
        Raise();
    }

    public void EndBusy()
    {
        Busy = false;
        BusyText = string.Empty;
        Raise();
    }

    public static bool IsLoadFailure(Exception ex) => ex is not (OutOfMemoryException or OperationCanceledException);

    public static string LoadFailureText(Exception ex)
    {
        ArgumentNullException.ThrowIfNull(ex);
        var text = Loc.F(Str.GameDataLoadFailed, string.IsNullOrWhiteSpace(ex.Message) ? ex.GetType().Name : ex.Message);
        LogHub.Post(LogHub.PanelSource, LogLevel.Error, text + " " + ex.GetType().Name);
        return text;
    }

    public void ClearMessages()
    {
        ResultText = string.Empty;
        ErrorText = string.Empty;
    }

    public void Fail(string text) => ErrorText = text;

    public async Task SaveAsync()
    {
        if (Busy || Compose() is not { } pack)
        {
            return;
        }

        pack.Name = string.IsNullOrWhiteSpace(PackName) ? OverridePack.DefaultName : PackName.Trim();
        pack.Enabled = PackEnabled;
        await WriteAsync(() => _backend.Save(pack), Loc.F(Str.SkillEdSaved, pack.Count)).ConfigureAwait(true);
    }

    public async Task RestoreAsync(string id)
    {
        if (Busy || string.IsNullOrEmpty(id))
        {
            return;
        }

        await WriteAsync(() => _backend.RestoreBackup(id), null).ConfigureAwait(true);
        var pack = _backend.LoadPack();
        LoadMeta(pack);
        Restored?.Invoke(pack);
    }

    public async Task ImportAsync(OverridePack merged, string? done)
    {
        ArgumentNullException.ThrowIfNull(merged);
        if (Busy)
        {
            return;
        }

        merged.Name = string.IsNullOrWhiteSpace(PackName) ? OverridePack.DefaultName : PackName.Trim();
        merged.Enabled = PackEnabled;
        await WriteAsync(() => _backend.SaveImport(merged), done).ConfigureAwait(true);
        if (ErrorText.Length == 0)
        {
            var message = ResultText;
            var pack = _backend.LoadPack();
            LoadMeta(pack);
            Restored?.Invoke(pack);
            ResultText = message;
            Raise();
        }
    }

    public async Task RetryPendingAsync()
    {
        if (!Busy && ClientPending && ErrorText.Length == 0 && !_backend.ClientRunning && Compose() is not null)
        {
            await SaveAsync().ConfigureAwait(true);
        }
    }

    public async Task RestartServersAsync()
    {
        if (!CanRestartServers)
        {
            return;
        }

        Busy = true;
        BusyText = string.Empty;
        Raise();
        try
        {
            await _backend.RestartServersAsync().ConfigureAwait(true);
            NeedsRestart = false;
            ReloadText = string.Empty;
        }
        catch (HostingException ex)
        {
            ErrorText = ex.Message;
        }
        finally
        {
            Busy = false;
        }

        Raise();
    }

    public void RefreshState()
    {
        ClientRunning = _backend.ClientRunning;
        var status = _backend.ClientStatus();
        StatusText = !status.Applied
            ? Loc.T(Str.SkillEdStatusNone)
            : status.OutOfStep ? Loc.T(Str.SkillEdStatusOutOfStep) : Loc.F(Str.SkillEdStatusApplied, status.PackName, status.Cells);
        var pack = Compose();
        if (pack is not null)
        {
            pack.Name = PackName;
            pack.Enabled = PackEnabled;
        }

        ClientPending = pack is not null && _backend.Pending(pack);
        Backups = [.. _backend.Backups().Select(backup => new BackupRow(backup.Id, Loc.F(Str.SkillEdBackupLine, backup.CreatedUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture), Reason(backup.Reason), backup.Entries.Count)))];
    }

    public void Raise() => Changed?.Invoke();

    private async Task WriteAsync(Func<PackClientResult> write, string? done)
    {
        Busy = true;
        BusyText = Loc.T(Str.SkillEdLoading);
        ErrorText = string.Empty;
        ResultText = string.Empty;
        ReloadText = string.Empty;
        NeedsRestart = false;
        Raise();
        try
        {
            var result = await Task.Run(write).ConfigureAwait(true);
            ResultText = result.Deferred ? result.Summary : done ?? result.Summary;
            if (result.Notes.Count > 0)
            {
                ResultText += "\n" + string.Join('\n', result.Notes);
            }

            CatalogHub.Notify(CatalogSources.GameData);
            Written?.Invoke();
            await ReloadAsync().ConfigureAwait(true);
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
            BusyText = string.Empty;
        }

        RefreshState();
        Raise();
    }

    private async Task ReloadAsync()
    {
        if (!_backend.ServersRunning)
        {
            return;
        }

        var answers = await _backend.ReloadServersAsync(CancellationToken.None).ConfigureAwait(true);
        var loaded = answers.Count(answer => answer.Reloaded);
        if (loaded > 0 && loaded == answers.Count)
        {
            ReloadText = Loc.F(Str.SkillEdReloaded, loaded);
        }
        else
        {
            NeedsRestart = true;
            ReloadText = answers.Count == 0 ? Loc.T(Str.SkillEdReloadNone) : Loc.T(Str.SkillEdRestartNote);
        }
    }

    private static string Reason(string reason) => reason switch
    {
        OverridePackClient.ReasonApply => Loc.T(Str.SkillEdReasonSave),
        OverridePackClient.ReasonSwitchOff => Loc.T(Str.SkillEdReasonOff),
        OverridePackClient.ReasonImport => Loc.T(Str.SkillEdReasonImport),
        _ => reason.StartsWith(OverridePackClient.ReasonRestore, StringComparison.Ordinal) ? Loc.T(Str.SkillEdReasonRestore) : reason,
    };
}
