namespace tPoseidon.Hosting.Updates;

public interface IUpdateHost
{
    bool ServersRunning();

    Task SendNoticeAsync(string text, CancellationToken ct);

    Task StopServersAsync(CancellationToken ct);

    Task StartServersAsync(CancellationToken ct);

    Task<string> BackupAsync(CancellationToken ct);

    void StartHelper(int processId);
}

public sealed record UpdateOptions(int CountdownMinutes, bool Backup, string? Relaunch);

public sealed class UpdateRunner
{
    private static readonly int[] ReminderMinutes = [3, 2, 1];

    private readonly InstallPaths _paths;
    private readonly IUpdateHost _host;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;
    private readonly Action<string> _report;

    public UpdateRunner(InstallPaths paths, IUpdateHost host, Func<TimeSpan, CancellationToken, Task>? delay = null, Action<string>? report = null)
    {
        _paths = paths ?? throw new ArgumentNullException(nameof(paths));
        _host = host ?? throw new ArgumentNullException(nameof(host));
        _delay = delay ?? Task.Delay;
        _report = report ?? (_ => { });
    }

    public static IReadOnlyList<int> NoticeMinutes(int countdownMinutes)
    {
        var marks = new SortedSet<int>(Comparer<int>.Create((left, right) => right.CompareTo(left)));
        if (countdownMinutes > 0)
        {
            marks.Add(countdownMinutes);
            foreach (var mark in ReminderMinutes.Where(mark => mark < countdownMinutes))
            {
                marks.Add(mark);
            }
        }

        return [.. marks];
    }

    public static string NoticeText(int minutes) =>
        minutes == 1
            ? Loc.T(HostStr.HostUpdateRunnerTheServerRestartsInMinute)
            : Loc.F(HostStr.HostUpdateRunnerTheServerRestartsInMinutes, minutes);

    public async Task HandOffAsync(StagedUpdate staged, string fromVersion, UpdateOptions options, int processId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(staged);
        ArgumentNullException.ThrowIfNull(options);
        var work = new UpdateWork(_paths);
        if (UpdateWork.Read<PendingUpdate>(work.PendingFile) is { Phase: UpdatePhase.Swapping })
        {
            throw new HostingException(Loc.T(HostStr.HostUpdateRunnerAnEarlierUpdateWasInterrupted), Loc.T(HostStr.HostUpdateRunnerRunTposeidonUpdateRecoverTo), null);
        }

        var running = _host.ServersRunning();
        if (running)
        {
            await CountdownAsync(options.CountdownMinutes, work, ct).ConfigureAwait(false);
            _report(Loc.T(HostStr.HostUpdateRunnerStoppingTheServers));
            await _host.StopServersAsync(ct).ConfigureAwait(false);
        }

        string? backup = null;
        string? snapshot = null;
        if (running && options.Backup && !staged.MigrationsChanged)
        {
            snapshot = SnapshotSettings(work);
            _report(Loc.T(HostStr.HostUpdateRunnerThisUpdateChangesNoDatabase));
            work.Log($"No database migration in this update; the full backup was skipped and the settings were saved to {snapshot ?? "(no settings file)"}.");
        }
        else if (running && options.Backup)
        {
            try
            {
                _report(Loc.T(HostStr.HostUpdateRunnerBackingUpTheDatabase));
                backup = await _host.BackupAsync(ct).ConfigureAwait(false);
                work.Log($"Backup written to {backup}.");
            }
            catch (HostingException ex)
            {
                work.Log($"The backup failed: {ex.Message}");
                await _host.StartServersAsync(ct).ConfigureAwait(false);
                throw new HostingException(Loc.F(HostStr.HostUpdateRunnerTheUpdateWasNotInstalled, ex.Summary), ex.Hint ?? Loc.T(HostStr.HostUpdateRunnerTheServersWereStartedAgain), ex);
            }
        }

        var pending = new PendingUpdate(fromVersion, staged.Version, UpdatePhase.Staged, running, backup, options.Relaunch, [], snapshot);
        UpdateWork.Write(work.PendingFile, pending);
        work.Log($"Handing over to the update program ({fromVersion} to {staged.Version}).");
        _report(Loc.T(HostStr.HostUpdateRunnerReplacingTheProgramFilesThis));
        _host.StartHelper(processId);
    }

    private string? SnapshotSettings(UpdateWork work)
    {
        if (!File.Exists(_paths.SettingsFile))
        {
            return null;
        }

        Directory.CreateDirectory(work.Folder);
        File.Copy(_paths.SettingsFile, work.SettingsSnapshotFile, overwrite: true);
        return work.SettingsSnapshotFile;
    }

    private async Task CountdownAsync(int minutes, UpdateWork work, CancellationToken ct)
    {
        var marks = NoticeMinutes(minutes);
        for (var index = 0; index < marks.Count; index++)
        {
            var text = NoticeText(marks[index]);
            _report(text);
            try
            {
                await _host.SendNoticeAsync(text, ct).ConfigureAwait(false);
            }
            catch (HostingException ex)
            {
                work.Log($"The in-game notice could not be sent: {ex.Message}");
            }

            var next = index + 1 < marks.Count ? marks[index + 1] : 0;
            await _delay(TimeSpan.FromMinutes(marks[index] - next), ct).ConfigureAwait(false);
        }
    }
}
