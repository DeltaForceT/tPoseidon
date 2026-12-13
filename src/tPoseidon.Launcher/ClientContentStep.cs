using System.Security.Cryptography;
using tPoseidon.Core.Common.Launcher;
using tPoseidon.Core.Content;
using tPoseidon.Hosting;

namespace tPoseidon.Launcher;

public sealed record ContentStepResult(string Summary, LauncherNotice? Notice, ContentOutcomeKind Kind);

public sealed class ClientContentStep(IUpdateSource source)
{
    public static ClientContentLayout LayoutFor(string clientFolder) =>
        new(clientFolder, ClientFolder.DataFolder(clientFolder), ClientFolder.MapFolder(clientFolder));

    public static string SummaryOf(IEnumerable<ContentPackEntry> packs)
    {
        var list = packs.Select(pack => pack.Id + "@" + pack.Version.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToList();
        return list.Count == 0 ? ContentMessages.Text(ContentMessages.MergeNoPacks) : ContentMessages.Text(ContentMessages.MergeSummary, [string.Join(", ", list)]);
    }

    public async Task<ContentStepResult> RunAsync(string clientFolder, ContentRelease? release, Func<string, Uri> fileUrl, Func<bool> clientRunning, Action<string> progress, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(clientFolder);
        ArgumentNullException.ThrowIfNull(fileUrl);
        ArgumentNullException.ThrowIfNull(clientRunning);
        ArgumentNullException.ThrowIfNull(progress);
        var layout = LayoutFor(clientFolder);
        var served = release?.Packs ?? [];
        try
        {
            if (release is null)
            {
                var undone = await Task.Run(() => ClientContentPatcher.Apply(layout, null, clientRunning, progress), ct).ConfigureAwait(false);
                return new ContentStepResult(SummaryOf([]), null, undone.Kind);
            }

            if (ClientContentPatcher.CurrentState(layout, release.Hash) is { } current)
            {
                return Finish(served, current.Packs, current.Notes, ContentOutcomeKind.UpToDate);
            }

            progress(ContentMessages.Text(ContentMessages.MergeDownloading));
            using var buffer = new MemoryStream();
            await source.DownloadAsync(fileUrl(ContentRelease.FileName), buffer, 0, release.File.Size, null, ct).ConfigureAwait(false);
            var bytes = buffer.ToArray();
            ClientRowsFile rows;
            if (bytes.LongLength != release.File.Size || !string.Equals(Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant(), release.File.Sha256, StringComparison.OrdinalIgnoreCase) || !ClientRowsFile.Verify(bytes))
            {
                return Warn(served, [ContentMessages.Text(ContentMessages.MergeFileInvalid)], ContentOutcomeKind.Nothing);
            }

            try
            {
                rows = ClientRowsFile.Parse(bytes);
            }
            catch (InvalidDataException)
            {
                return Warn(served, [ContentMessages.Text(ContentMessages.MergeFileInvalid)], ContentOutcomeKind.Nothing);
            }

            var outcome = await Task.Run(() => ClientContentPatcher.Apply(layout, rows, clientRunning, progress), ct).ConfigureAwait(false);
            return Finish(served, outcome.Packs, outcome.Notes, outcome.Kind);
        }
        catch (ContentMergeException ex)
        {
            return Warn(served, [ex.Text()], ContentOutcomeKind.Nothing);
        }
        catch (HostingException ex)
        {
            return Warn(served, [ContentMessages.Text(ContentMessages.MergeDownloadFailed, [ex.Summary])], ContentOutcomeKind.Nothing);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Warn(served, [ContentMessages.Text(ContentMessages.MergeWriteFailed, [layout.Root, ex.Message])], ContentOutcomeKind.Nothing);
        }
    }

    public static ContentStepResult Restore(string clientFolder, Func<bool> clientRunning)
    {
        var layout = LayoutFor(clientFolder);
        try
        {
            var outcome = ClientContentPatcher.Undo(layout, clientRunning);
            var notice = outcome.Kind == ContentOutcomeKind.Restored
                ? new LauncherNotice(tPoseidon.Ui.BannerKind.Success, ContentMessages.Text(ContentMessages.MergeRestoreTitle), ContentMessages.Text(ContentMessages.MergeUndone))
                : new LauncherNotice(tPoseidon.Ui.BannerKind.Info, ContentMessages.Text(ContentMessages.MergeNothingToUndo), null);
            return new ContentStepResult(SummaryOf([]), notice, outcome.Kind);
        }
        catch (ContentMergeException ex)
        {
            return new ContentStepResult(SummaryOf([]), LauncherNotice.Error(ContentMessages.Text(ContentMessages.MergeRestoreFailedTitle), ex.Text()), ContentOutcomeKind.Nothing);
        }
    }

    private static ContentStepResult Finish(IReadOnlyList<ContentPackEntry> served, IReadOnlyList<ContentPackEntry> applied, IReadOnlyList<MergeNote> notes, ContentOutcomeKind kind)
    {
        var problems = notes.Select(note => note.Message()).ToList();
        var missing = served.Where(pack => !applied.Any(have => have.Id == pack.Id && have.Version == pack.Version)).ToList();
        return problems.Count == 0 && missing.Count == 0
            ? new ContentStepResult(SummaryOf(served), null, kind)
            : Warn(served, problems, kind);
    }

    private static ContentStepResult Warn(IReadOnlyList<ContentPackEntry> served, IReadOnlyList<string> problems, ContentOutcomeKind kind) =>
        new(SummaryOf(served), new LauncherNotice(tPoseidon.Ui.BannerKind.Warning, ContentMessages.Text(ContentMessages.MergeNoticeTitle), ContentMessages.Text(ContentMessages.MergeNoticeDetail, [string.Join(", ", served.Select(pack => pack.Id + "@" + pack.Version)), string.Join(" ", problems)])), kind);
}
