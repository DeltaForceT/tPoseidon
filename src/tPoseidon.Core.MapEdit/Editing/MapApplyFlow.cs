using tPoseidon.Core.Content;
using tPoseidon.Localization;

namespace tPoseidon.Core.MapEdit;

public enum ApplyStage
{
    Idle,
    Saving,
    Waiting,
    Applied,
    Refused,
    NoAnswer,
    Failed,
}

public sealed record ApplyReport(ApplyStage Stage, string Text)
{
    public bool Done => Stage is ApplyStage.Applied or ApplyStage.Refused or ApplyStage.NoAnswer or ApplyStage.Failed;
}

public sealed class MapApplyFlow(Func<Task<PackSaveResult?>> save, Func<TimeSpan, CancellationToken, Task<ContentReloadOutcomeFile?>> reload, TimeSpan timeout, Func<Scripts.ScriptApplyOutcome>? scripts = null)
{
    public ApplyStage Stage { get; private set; } = ApplyStage.Idle;

    public event Action<ApplyReport>? Progress;

    public async Task<ApplyReport> RunAsync(bool needsSave, bool scriptsPending = false, CancellationToken ct = default)
    {
        if (Stage is ApplyStage.Saving or ApplyStage.Waiting) return new ApplyReport(Stage, string.Empty);
        var scriptText = string.Empty;
        if (scriptsPending && scripts is not null)
        {
            Report(ApplyStage.Saving, Loc.T(MapStr.ApplySavingScripts));
            var applied = scripts();
            if (applied.Error is not null) return Finish(ApplyStage.Failed, Loc.F(MapStr.ApplyScriptFailed, applied.Error));
            scriptText = Loc.F(MapStr.ApplyScriptsDone, applied.Saved);
            if (!needsSave) return Finish(ApplyStage.Applied, scriptText);
        }

        if (needsSave)
        {
            Report(ApplyStage.Saving, Loc.T(MapStr.ApplySaving));
            var saved = await save().ConfigureAwait(false);
            if (saved is null || saved.PackFile is null || saved.Errors > 0) return Finish(ApplyStage.Failed, Loc.T(MapStr.ApplySaveErrors));
        }

        Report(ApplyStage.Waiting, Loc.T(MapStr.ApplyWaiting));
        ContentReloadOutcomeFile? outcome;
        try
        {
            outcome = await reload(timeout, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Finish(ApplyStage.Failed, Loc.F(MapStr.ApplyFailed, ex.Message));
        }

        if (outcome is null) return Finish(ApplyStage.NoAnswer, Loc.T(MapStr.ApplyNoAnswer));
        return outcome.State switch
        {
            "Applied" => Finish(ApplyStage.Applied, WithScripts(Loc.F(MapStr.ApplyDone, outcome.MapsChanged, outcome.NpcsPlaced, outcome.NpcsRemoved, outcome.MonstersRespawned), scriptText)),
            "Unchanged" => Finish(ApplyStage.Applied, WithScripts(Loc.T(MapStr.ApplyUnchanged), scriptText)),
            "Refused" => Finish(ApplyStage.Refused, Loc.F(MapStr.ApplyRefused, Detail(outcome))),
            _ => Finish(ApplyStage.Failed, Loc.F(MapStr.ApplyFailed, Detail(outcome))),
        };
    }

    private static string WithScripts(string text, string scriptText) => scriptText.Length == 0 ? text : scriptText + " " + text;

    private static string Detail(ContentReloadOutcomeFile outcome) => string.Join(" ", outcome.Messages.Skip(1).Take(3));

    private ApplyReport Finish(ApplyStage stage, string text)
    {
        var report = new ApplyReport(stage, text);
        Stage = stage;
        Progress?.Invoke(report);
        return report;
    }

    private void Report(ApplyStage stage, string text)
    {
        Stage = stage;
        Progress?.Invoke(new ApplyReport(stage, text));
    }
}
