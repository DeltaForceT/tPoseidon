using tPoseidon.Localization;

namespace tPoseidon.Core.Translator;

public static class TranslatorMessages
{
    public const string KeyPrefix = "translator.";

    public const string ClientMissing = "translator.error.client_missing";
    public const string NotOriginal = "translator.error.not_original";
    public const string BackupFailed = "translator.error.backup_failed";
    public const string BackupExists = "translator.error.backup_exists";
    public const string ClientRunning = "translator.error.client_running";
    public const string WriteFailed = "translator.error.write_failed";
    public const string VerifyFailed = "translator.error.verify_failed";
    public const string NoLanguage = "translator.error.no_language";
    public const string StateDamaged = "translator.error.state_damaged";
    public const string CodeNotRecognised = "translator.error.code_not_recognised";

    public const string StageChecking = "translator.stage.checking";
    public const string StageScanning = "translator.stage.scanning";
    public const string StageWriting = "translator.stage.writing";
    public const string StageVerifying = "translator.stage.verifying";
    public const string StageTextFiles = "translator.stage.text_files";
    public const string StageFinishing = "translator.stage.finishing";

    public const string StatusNone = "translator.status.none";
    public const string StatusApplied = "translator.status.applied";
    public const string StatusOutdated = "translator.status.outdated";
    public const string StatusDamaged = "translator.status.damaged";
    public const string StatusModified = "translator.status.modified";

    public const string Applied = "translator.result.applied";
    public const string Restored = "translator.result.restored";
    public const string NothingToRestore = "translator.result.nothing_to_restore";
    public const string RestoreBackupMissing = "translator.result.backup_missing";
    public const string Coverage = "translator.result.coverage";
    public const string ReportAt = "translator.result.report_at";
    public const string TextFiles = "translator.result.text_files";
    public const string UnmappedLine = "translator.result.unmapped";
    public const string ExeStrings = "translator.result.exe_strings";
    public const string ExeTooLongLine = "translator.result.exe_too_long";

    public const string CheckEmpty = "translator.check.empty";
    public const string CheckHangul = "translator.check.hangul";
    public const string CheckTags = "translator.check.tags";
    public const string CheckFormatCodes = "translator.check.format_codes";
    public const string CheckEscapes = "translator.check.escapes";
    public const string CheckLineBreaks = "translator.check.line_breaks";
    public const string CheckCodePage = "translator.check.code_page";
    public const string CheckFixedBuffer = "translator.check.fixed_buffer";
    public const string CheckNotApplied = "translator.check.not_applied";
    public const string StudioUnknownLine = "translator.studio.unknown_line";
    public const string StudioNotAPack = "translator.studio.not_a_pack";
    public const string StudioOtherLanguage = "translator.studio.other_language";
    public const string StudioSavedLine = "translator.studio.saved";
    public const string StudioRevertedLine = "translator.studio.reverted";
    public const string StudioExported = "translator.studio.exported";
    public const string StudioImported = "translator.studio.imported";
    public const string StudioWorking = "translator.studio.working";
    public const string StudioRestartClient = "translator.studio.restart_client";
    public const string StudioReading = "translator.studio.reading";
    public const string StudioReadingPercent = "translator.studio.reading_percent";
    public const string StudioNoClient = "translator.studio.no_client";
    public const string StudioTooLong = "translator.studio.too_long";

    public const string SkillsApplied = "translator.skills.applied";
    public const string SkillsRestored = "translator.skills.restored";
    public const string SkillsNothing = "translator.skills.nothing";
    public const string SkillsNoFiles = "translator.skills.no_files";
    public const string SkillsChangedSince = "translator.skills.changed_since";
    public const string SkillsDeferred = "translator.skills.deferred";
    public const string SkillsBackupMissing = "translator.skills.backup_missing";
    public const string SkillsBackupRestored = "translator.skills.backup_restored";
    public const string SkillsStateDamaged = "translator.skills.state_damaged";
    public const string GamePackReapplied = "translator.skills.reapplied";

    public const string CliUsage = "translator.cli.usage";
    public const string CliUnknownLanguage = "translator.cli.unknown_language";
    public const string CliNeedsLanguage = "translator.cli.needs_language";
    public const string CliProgress = "translator.cli.progress";

    static TranslatorMessages() => Loc.Register(typeof(TranslatorMessages).Assembly);

    public static string Text(string key, params object?[] args)
    {
        ArgumentNullException.ThrowIfNull(key);
        var template = Loc.Lookup(key);
        return args.Length == 0 ? template : string.Format(Loc.Culture, template, args);
    }
}

public sealed class TranslatorException(string key, params object?[] args) : Exception(key)
{
    public string Key { get; } = key;

    public IReadOnlyList<object?> Args { get; } = args;

    public string Text() => TranslatorMessages.Text(Key, [.. Args]);
}
