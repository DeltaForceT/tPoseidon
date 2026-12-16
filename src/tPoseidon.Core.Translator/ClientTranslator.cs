using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using tPoseidon.Core.Common;
using tPoseidon.Core.LibConfig;

namespace tPoseidon.Core.Translator;

public enum TranslatorStage
{
    Checking,
    Scanning,
    Writing,
    Verifying,
    TextFiles,
    Finishing,
}

public sealed record TranslatorProgress(TranslatorStage Stage, double Fraction, string Message);

public sealed record GamePackLink(string PackPath, string? ServerCopyFolder);

public sealed record TranslatorSettings
{
    public GamePackLink? GamePack { get; init; }

    public string? TranslationsFolder { get; init; }

    public Func<bool>? ClientRunning { get; init; }

    public IProgress<TranslatorProgress>? Progress { get; init; }

    internal string DatSha256 { get; init; } = KrSourceCheck.DatSha256;

    internal string IdxSha256 { get; init; } = KrSourceCheck.IdxSha256;
}

public sealed record TranslatorResult(ClientLanguage Language, TranslationReport Report, IReadOnlyList<string> Files, string ReportPath, string Summary)
{
    public PackClientResult? GamePack { get; init; }
}

public sealed record TranslatorRestoreResult(int FilesRestored, IReadOnlyList<string> Notes, string Summary)
{
    public PackClientResult? GamePack { get; init; }
}

public enum TranslatorState
{
    NotTranslated,
    Translated,
    Outdated,
    Modified,
    Damaged,
}

public sealed record TranslatorStatus(TranslatorState State, ClientLanguage? Language, DateTime? AppliedUtc, long KoreanCells, long TranslatedCells, long UntranslatedCells, string Summary);

public static class ClientTranslator
{
    private static readonly TranslatorStage[] Stages = Enum.GetValues<TranslatorStage>();

    public static TranslatorResult Apply(ClientLanguage language, string clientFolder, TranslatorSettings? settings = null)
    {
        ArgumentNullException.ThrowIfNull(language);
        ArgumentException.ThrowIfNullOrEmpty(clientFolder);
        settings ??= new TranslatorSettings();
        if (language.IsKorean)
        {
            throw new TranslatorException(TranslatorMessages.NoLanguage);
        }

        var root = Path.GetFullPath(clientFolder);
        RequireClosed(settings);
        var watch = Stopwatch.StartNew();
        Report(settings, TranslatorStage.Checking, 0);
        var old = TranslatorStateFile.Read(root, out var damaged);
        if (damaged)
        {
            throw new TranslatorException(TranslatorMessages.StateDamaged, TranslatorStateFile.Folder(root));
        }

        var source = KrSourceCheck.Verify(root, settings.DatSha256, settings.IdxSha256);
        var sourceHash = source.ReadPath.Equals(source.DatPath, StringComparison.OrdinalIgnoreCase) ? source.DatSha256 : KrSourceCheck.Hash(source.ReadPath);
        var data = source.DataFolder;
        var targets = new[] { Path.Combine(data, language.TextFile), Path.Combine(data, language.IndexFile) };
        var report = new TranslationReport { Language = language.Id, CodePage = language.CodePage };
        report.Seconds["check"] = watch.Elapsed.TotalSeconds;

        Report(settings, TranslatorStage.Scanning, 0);
        var xml = LibConfigDatDecryptor.DecryptFile(source.ReadPath);
        var columns = LibConfigTextTransformer.FindTextColumns(xml);
        var primary = TranslationPack.Load(language.Id, settings.TranslationsFolder);
        var fallback = language.Id == ClientLanguage.English.Id ? TranslationPack.None : TranslationPack.Load(ClientLanguage.English.Id, settings.TranslationsFolder);
        var baseOptions = new TransformOptions(language, primary, fallback);
        var transformer = new LibConfigTextTransformer(columns, baseOptions, report);
        var datTemp = targets[0] + TranslatorStateFile.StagedSuffix;
        var idxTemp = targets[1] + TranslatorStateFile.StagedSuffix;
        var stagedFiles = new List<string>();
        try
        {
            Report(settings, TranslatorStage.Writing, 0);
            TransformResult result;
            try
            {
                stagedFiles.Add(datTemp);
                using (var stream = new FileStream(datTemp, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20))
                {
                    result = transformer.Transform(xml, stream, Gate(settings, TranslatorStage.Writing));
                }

                stagedFiles.Add(idxTemp);
                File.WriteAllBytes(idxTemp, result.Index);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                throw new TranslatorException(TranslatorMessages.WriteFailed, datTemp, ex.Message);
            }

            Report(settings, TranslatorStage.Verifying, 0);
            Verify(datTemp, idxTemp, result);
            Report(settings, TranslatorStage.TextFiles, 0);
            var textPlans = PlanTextFiles(root, old, transformer, report);
            var planned = new List<Planned>
            {
                new(RelativeKey(root, targets[0]), targets[0], datTemp, null),
                new(RelativeKey(root, targets[1]), targets[1], idxTemp, null),
            };
            var written = new Dictionary<string, Planned>(StringComparer.OrdinalIgnoreCase);
            foreach (var plan in textPlans.Where(plan => plan.Bytes is not null))
            {
                var path = ClientFiles.Locate(Path.Combine(root, plan.Key)) ?? Path.Combine(root, plan.Key);
                written[RelativeKey(root, path)] = new Planned(RelativeKey(root, path), path, null, plan.Bytes);
            }

            foreach (var plan in PlanImages(root, old, transformer, language, report).Where(plan => plan.Bytes is not null))
            {
                var path = ClientFiles.Locate(Path.Combine(root, plan.Key)) ?? Path.Combine(root, plan.Key);
                written[RelativeKey(root, path)] = new Planned(RelativeKey(root, path), path, null, plan.Bytes);
            }

            var executables = PlanExecutables(root, old, transformer, language, report);
            PlanLayout(root, old, LayoutEdits.Effective(settings.TranslationsFolder, language.Id), written);
            planned.AddRange(written.Values);

            Report(settings, TranslatorStage.Finishing, 0);
            var files = Commit(root, old, planned, executables, stagedFiles, language, sourceHash, report, xml, result);
            SyncCode(root, LayoutEdits.Effective(settings.TranslationsFolder, language.Id), null, LayoutEdits.Load(settings.TranslationsFolder, language.Id));
            report.Seconds["total"] = watch.Elapsed.TotalSeconds;
            var reportPath = WriteReport(root, report);
            Report(settings, TranslatorStage.Finishing, 1);
            var reapplied = ReapplyGamePack(root, settings);
            var summary = Summary(language, report, reportPath);
            return new TranslatorResult(language, report, files, reportPath, reapplied is null ? summary : summary + Environment.NewLine + reapplied.Summary) { GamePack = reapplied };
        }
        finally
        {
            foreach (var path in stagedFiles)
            {
                TryDelete(path);
            }
        }
    }

    public static TranslatorRestoreResult Restore(string clientFolder, TranslatorSettings? settings = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(clientFolder);
        settings ??= new TranslatorSettings();
        var root = Path.GetFullPath(clientFolder);
        var state = TranslatorStateFile.Read(root, out var damaged);
        if (damaged)
        {
            throw new TranslatorException(TranslatorMessages.StateDamaged, TranslatorStateFile.Folder(root));
        }

        if (state is null)
        {
            return new TranslatorRestoreResult(0, [], TranslatorMessages.Text(TranslatorMessages.NothingToRestore));
        }

        RequireClosed(settings);
        var notes = new List<string>();
        var restored = 0;
        foreach (var file in state.Files)
        {
            if (Undo(root, file, notes))
            {
                restored++;
            }
        }

        SyncCode(root, LayoutEdits.None);
        foreach (var executable in state.Exe ?? [])
        {
            if (UndoExecutable(root, executable, notes))
            {
                restored++;
            }
        }

        var folder = TranslatorStateFile.Folder(root);
        if (Directory.Exists(folder))
        {
            Directory.Delete(folder, recursive: true);
        }

        var reapplied = ReapplyGamePack(root, settings);
        var summary = TranslatorMessages.Text(TranslatorMessages.Restored, restored);
        return new TranslatorRestoreResult(restored, notes, reapplied is null ? summary : summary + Environment.NewLine + reapplied.Summary) { GamePack = reapplied };
    }

    private static PackClientResult? ReapplyGamePack(string root, TranslatorSettings settings)
    {
        if (settings.GamePack is not { PackPath.Length: > 0 } link || !File.Exists(link.PackPath))
        {
            return null;
        }

        var pack = OverridePack.Load(link.PackPath);
        var packSettings = new PackClientSettings { ClientRunning = settings.ClientRunning, ServerCopyFolder = link.ServerCopyFolder, Backup = false };
        if (!OverridePackClient.Game.Pending(root, pack))
        {
            return null;
        }

        var result = OverridePackClient.Game.Apply(root, pack, packSettings);
        return result with { Summary = TranslatorMessages.Text(TranslatorMessages.GamePackReapplied, result.Files.Count, result.Cells) };
    }

    public static TranslatorStatus Status(string clientFolder) => Status(clientFolder, new TranslatorSettings());

    internal static TranslatorStatus Status(string clientFolder, TranslatorSettings settings)
    {
        ArgumentException.ThrowIfNullOrEmpty(clientFolder);
        var root = Path.GetFullPath(clientFolder);
        var state = TranslatorStateFile.Read(root, out var damaged);
        if (damaged)
        {
            return new TranslatorStatus(TranslatorState.Damaged, null, null, 0, 0, 0, TranslatorMessages.Text(TranslatorMessages.StatusDamaged));
        }

        if (state is null)
        {
            return new TranslatorStatus(TranslatorState.NotTranslated, null, null, 0, 0, 0, TranslatorMessages.Text(TranslatorMessages.StatusNone));
        }

        var language = ClientLanguage.Find(state.Language);
        var name = language?.EnglishName ?? state.Language;
        var missing = state.Files.Any(file => !File.Exists(FullPath(root, file.Key)) || !file.Created && (file.Backup is null || !File.Exists(FullPath(root, file.Backup))));
        if (missing || language is null)
        {
            return Build(TranslatorState.Damaged, TranslatorMessages.Text(TranslatorMessages.StatusDamaged));
        }

        var changed = state.Files.Any(file => !string.Equals(FileHash(FullPath(root, file.Key)), file.Output, StringComparison.Ordinal));
        string? currentSource = null;
        try
        {
            var source = KrSourceCheck.Verify(root, settings.DatSha256, settings.IdxSha256);
            currentSource = KrSourceCheck.Hash(source.ReadPath);
        }
        catch (TranslatorException)
        {
            currentSource = null;
        }

        if (currentSource is not null && !string.Equals(currentSource, state.Source, StringComparison.OrdinalIgnoreCase))
        {
            return Build(TranslatorState.Outdated, TranslatorMessages.Text(TranslatorMessages.StatusOutdated, name));
        }

        return changed ? Build(TranslatorState.Modified, TranslatorMessages.Text(TranslatorMessages.StatusModified, name)) : Build(TranslatorState.Translated, TranslatorMessages.Text(TranslatorMessages.StatusApplied, name));

        TranslatorStatus Build(TranslatorState kind, string summary) => new(kind, language, state.AppliedUtc, state.KoreanCells, state.TranslatedCells, state.UntranslatedCells, summary);
    }

    private sealed record Planned(string Key, string Target, string? Staged, byte[]? Bytes);

    private sealed record ExecutableWork(string Key, string Path, string Backup, byte[] Bytes, IReadOnlyList<ExeEdit> Edits, bool BackupCreated);

    private static readonly string[] ExecutableNames = ["Trickster.bin", "Trickster.exe", "Trickster_multi.bin"];

    private static List<ExecutableWork> PlanExecutables(string root, TranslatorStateData? old, LibConfigTextTransformer transformer, ClientLanguage language, TranslationReport report)
    {
        var work = new List<ExecutableWork>();
        var catalog = ExeTextPatch.Catalog();
        var mapper = new CodePageMapper(language.CodePage);
        foreach (var name in ExecutableNames)
        {
            var path = ClientFiles.Locate(Path.Combine(root, name));
            if (path is null)
            {
                continue;
            }

            var key = RelativeKey(root, path);
            var owned = old?.Exe?.FirstOrDefault(entry => string.Equals(entry.Key, key, StringComparison.OrdinalIgnoreCase));
            var bytes = File.ReadAllBytes(path);
            if (owned is not null)
            {
                ExeTextPatch.Revert(bytes, owned.Edits);
            }

            var backup = path + TranslatorStateFile.BackupSuffix;
            if (!ExeTextPatch.Recognises(bytes, catalog))
            {
                report.ExeFiles.Add(new ExeOutcome(key, "not the expected program", 0, 0, 0));
                continue;
            }

            if (!File.Exists(backup) && !string.Equals(FileHash(path), KrSourceCheck.ExeSha256, StringComparison.OrdinalIgnoreCase))
            {
                report.ExeFiles.Add(new ExeOutcome(key, "no unmodified original to keep", 0, 0, 0));
                continue;
            }

            var plan = ExeTextPatch.Plan(bytes, korean => transformer.Lookup(korean).Text, mapper, catalog);
            ExeTextPatch.Write(bytes, plan.Edits);
            foreach (var rejection in plan.TooLong)
            {
                report.ExeTooLong[rejection.Korean] = rejection;
            }

            report.ExeFiles.Add(new ExeOutcome(key, plan.Edits.Count > 0 ? "translated" : "nothing to change", plan.Edits.Count, plan.TooLong.Count, plan.NoWording));
            if (plan.Edits.Count > 0 || owned is not null)
            {
                work.Add(new ExecutableWork(key, path, backup, bytes, plan.Edits, owned?.BackupCreated ?? !File.Exists(backup)));
            }
        }

        return work;
    }

    private static bool UndoExecutable(string root, TranslatorExeFile entry, List<string> notes)
    {
        var path = FullPath(root, entry.Key);
        if (!File.Exists(path))
        {
            return false;
        }

        try
        {
            var bytes = File.ReadAllBytes(path);
            var reverted = ExeTextPatch.Revert(bytes, entry.Edits);
            if (reverted < entry.Edits.Count)
            {
                notes.Add(TranslatorMessages.Text(TranslatorMessages.RestoreBackupMissing, entry.Key));
            }

            if (reverted > 0)
            {
                var temporary = path + TranslatorStateFile.StagedSuffix;
                File.WriteAllBytes(temporary, bytes);
                File.Move(temporary, path, overwrite: true);
            }

            var backup = FullPath(root, entry.Backup);
            if (entry.BackupCreated && File.Exists(backup) && string.Equals(FileHash(path), FileHash(backup), StringComparison.Ordinal))
            {
                File.Delete(backup);
            }

            return reverted > 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new TranslatorException(TranslatorMessages.WriteFailed, path, ex.Message);
        }
    }

    internal static void SyncCode(string root, LayoutEdits layout, IReadOnlyList<CodeValue>? values = null, LayoutEdits? required = null)
    {
        var edits = layout.For(ClientCode.File);
        var matched = 0;
        foreach (var name in ExecutableNames)
        {
            var path = ClientFiles.Locate(Path.Combine(root, name));
            if (path is null || !ClientCode.Recognises(File.ReadAllBytes(path), values))
            {
                continue;
            }

            matched++;
            ClientCode.Sync(path, edits, TranslatorStateFile.BackupSuffix, values);
        }

        if (matched == 0 && (required ?? layout).For(ClientCode.File).Count > 0)
        {
            throw new TranslatorException(TranslatorMessages.CodeNotRecognised, ClientCode.File);
        }
    }

    private static void PlanLayout(string root, TranslatorStateData? old, LayoutEdits layout, Dictionary<string, Planned> written)
    {
        foreach (var file in layout.Files.Where(file => file.EndsWith(".ucf", StringComparison.OrdinalIgnoreCase)))
        {
            var path = ClientFiles.Locate(Path.Combine(root, file.Replace('/', Path.DirectorySeparatorChar)));
            if (path is null)
            {
                continue;
            }

            var key = RelativeKey(root, path);
            byte[] origin;
            if (written.TryGetValue(key, out var existing))
            {
                origin = existing.Bytes!;
            }
            else
            {
                var owned = old?.Files.FirstOrDefault(entry => string.Equals(entry.Key, key, StringComparison.OrdinalIgnoreCase));
                origin = File.ReadAllBytes(owned is not null && owned.Backup is not null && File.Exists(FullPath(root, owned.Backup)) ? FullPath(root, owned.Backup) : path);
            }

            written[key] = new Planned(key, path, null, UcfText.Patch(origin, layout.For(file)));
        }
    }

    private static List<TextFilePlan> PlanTextFiles(string root, TranslatorStateData? old, LibConfigTextTransformer transformer, TranslationReport report)
    {
        var plans = new List<TextFilePlan>();
        foreach (var entry in TextFileTranslator.Known())
        {
            var path = ClientFiles.Locate(Path.Combine(root, entry.Path.Replace('/', Path.DirectorySeparatorChar)));
            if (path is null)
            {
                continue;
            }

            var key = RelativeKey(root, path);
            var owned = old?.Files.FirstOrDefault(file => string.Equals(file.Key, key, StringComparison.OrdinalIgnoreCase));
            var origin = owned is not null && owned.Backup is not null && File.Exists(FullPath(root, owned.Backup)) ? FullPath(root, owned.Backup) : path;
            var plan = TextFileTranslator.Translate(entry, File.ReadAllBytes(origin), korean => transformer.Lookup(korean).Text);
            plans.Add(plan with { Key = key });
            report.TextFiles.Add(plan.Outcome);
        }

        return plans;
    }

    private static IReadOnlyList<ImageFilePlan> PlanImages(string root, TranslatorStateData? old, LibConfigTextTransformer transformer, ClientLanguage language, TranslationReport report)
    {
        using var fonts = ImageTextFonts.For(language.Id);
        var plans = ImageTextTranslator.Plan(ImageTextCatalog.Known(), file =>
        {
            var path = ClientFiles.Locate(Path.Combine(root, file.Replace('/', Path.DirectorySeparatorChar)));
            if (path is null)
            {
                return null;
            }

            var owned = old?.Files.FirstOrDefault(item => string.Equals(item.Key, RelativeKey(root, path), StringComparison.OrdinalIgnoreCase));
            var origin = owned is not null && owned.Backup is not null && File.Exists(FullPath(root, owned.Backup)) ? FullPath(root, owned.Backup) : path;
            return File.ReadAllBytes(origin);
        }, korean => transformer.ImageLine(korean), fonts);
        foreach (var plan in plans)
        {
            report.TextFiles.Add(plan.Outcome);
        }

        return plans;
    }

    private static List<string> Commit(string root, TranslatorStateData? old, List<Planned> planned, List<ExecutableWork> executables, List<string> staged, ClientLanguage language, string sourceHash, TranslationReport report, byte[] xml, TransformResult result)
    {
        var entries = new List<TranslatorFile>();
        var backups = new List<(string From, string To)>();
        foreach (var item in planned)
        {
            var owned = old?.Files.FirstOrDefault(file => string.Equals(file.Key, item.Key, StringComparison.OrdinalIgnoreCase));
            var outputHash = item.Staged is not null ? FileHash(item.Staged)! : Convert.ToHexString(SHA256.HashData(item.Bytes!));
            if (owned is not null)
            {
                entries.Add(owned with { Output = outputHash });
                continue;
            }

            if (!File.Exists(item.Target))
            {
                entries.Add(new TranslatorFile(item.Key, true, null, outputHash));
                continue;
            }

            var backup = item.Target + TranslatorStateFile.BackupSuffix;
            if (File.Exists(backup))
            {
                throw new TranslatorException(TranslatorMessages.BackupExists, Path.GetFileName(item.Target));
            }

            backups.Add((item.Target, backup));
            entries.Add(new TranslatorFile(item.Key, false, RelativeKey(root, backup), outputHash));
        }

        foreach (var item in executables.Where(item => !File.Exists(item.Backup)))
        {
            backups.Add((item.Path, item.Backup));
        }

        var made = new List<string>();
        try
        {
            foreach (var (from, to) in backups)
            {
                File.Copy(from, to);
                made.Add(to);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            foreach (var path in made)
            {
                TryDelete(path);
            }

            throw new TranslatorException(TranslatorMessages.BackupFailed, Path.GetFileName(backups[made.Count].From), ex.Message);
        }

        var state = new TranslatorStateData(
            TranslatorStateFile.Format,
            TranslatorStateFile.Version,
            language.Id,
            sourceHash,
            DateTime.UtcNow,
            result.XmlSha256,
            report.KoreanCells,
            report.TranslatedCells,
            report.UntranslatedCells,
            entries,
            [.. executables.Where(item => item.Edits.Count > 0).Select(item => new TranslatorExeFile(item.Key, RelativeKey(root, item.Backup), item.BackupCreated, item.Edits))]);
        TranslatorStateFile.Write(root, state);
        try
        {
            foreach (var item in planned)
            {
                if (item.Staged is not null)
                {
                    File.Move(item.Staged, item.Target, overwrite: true);
                    staged.Remove(item.Staged);
                }
                else
                {
                    var temporary = item.Target + TranslatorStateFile.StagedSuffix;
                    staged.Add(temporary);
                    File.WriteAllBytes(temporary, item.Bytes!);
                    File.Move(temporary, item.Target, overwrite: true);
                    staged.Remove(temporary);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new TranslatorException(TranslatorMessages.WriteFailed, root, ex.Message);
        }

        foreach (var item in executables)
        {
            var temporary = item.Path + TranslatorStateFile.StagedSuffix;
            try
            {
                staged.Add(temporary);
                File.WriteAllBytes(temporary, item.Bytes);
                File.Move(temporary, item.Path, overwrite: true);
                staged.Remove(temporary);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                throw new TranslatorException(TranslatorMessages.WriteFailed, item.Path, ex.Message);
            }
        }

        var keep = entries.Select(entry => entry.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var gone in old?.Files.Where(file => !keep.Contains(file.Key)) ?? [])
        {
            Undo(root, gone, []);
        }

        return [.. entries.Select(entry => entry.Key)];
    }

    private static bool Undo(string root, TranslatorFile file, List<string> notes)
    {
        var path = FullPath(root, file.Key);
        try
        {
            if (file.Created)
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }

                return true;
            }

            var backup = file.Backup is null ? null : FullPath(root, file.Backup);
            if (backup is null || !File.Exists(backup))
            {
                notes.Add(TranslatorMessages.Text(TranslatorMessages.RestoreBackupMissing, file.Key));
                return false;
            }

            File.Move(backup, path, overwrite: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new TranslatorException(TranslatorMessages.WriteFailed, path, ex.Message);
        }
    }

    internal static void Verify(string datPath, string idxPath, TransformResult result)
    {
        var plain = LibConfigDatDecryptor.DecryptFile(datPath);
        if (!string.Equals(Convert.ToHexString(SHA256.HashData(plain)), result.XmlSha256, StringComparison.Ordinal))
        {
            throw new TranslatorException(TranslatorMessages.VerifyFailed, Path.GetFileName(datPath));
        }

        var tableStarts = new HashSet<long>();
        long padded = 0;
        var cursor = 0;
        var marker = "\t<TABLE name="u8;
        while (cursor < plain.Length)
        {
            var feed = plain.AsSpan(cursor).IndexOf((byte)'\n');
            var length = feed < 0 ? plain.Length - cursor : feed + 1;
            if (plain.AsSpan(cursor, length).StartsWith(marker))
            {
                tableStarts.Add(padded);
            }

            padded += length + LibConfigDatEncryptor.BlockBytes - length % LibConfigDatEncryptor.BlockBytes;
            cursor += length;
        }

        var idx = File.ReadAllBytes(idxPath);
        var tables = 0;
        var at = 0;
        while (at < idx.Length)
        {
            var end = Array.IndexOf(idx, (byte)0, at);
            if (end < 0 || end + 5 > idx.Length || !tableStarts.Contains(System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(idx.AsSpan(end + 1)) - 1))
            {
                throw new TranslatorException(TranslatorMessages.VerifyFailed, Path.GetFileName(idxPath));
            }

            tables++;
            at = end + 5;
        }

        if (tables != result.Tables || new FileInfo(datPath).Length != padded + 1)
        {
            throw new TranslatorException(TranslatorMessages.VerifyFailed, Path.GetFileName(datPath));
        }
    }

    private static string WriteReport(string root, TranslationReport report)
    {
        var folder = TranslatorStateFile.Folder(root);
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, TranslatorStateFile.ReportName);
        File.WriteAllText(path, report.ToText(), new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(folder, TranslatorStateFile.ReportJsonName), report.ToJson(), new UTF8Encoding(false));
        return path;
    }

    private static string Summary(ClientLanguage language, TranslationReport report, string reportPath)
    {
        var text = new StringBuilder();
        text.AppendLine(TranslatorMessages.Text(TranslatorMessages.Applied, language.EnglishName, report.TranslatedCells, report.KoreanCells, report.Percent(report.TranslatedCells).ToString("F1", CultureInfo.InvariantCulture), report.UntranslatedCells));
        text.AppendLine(TranslatorMessages.Text(TranslatorMessages.Coverage, report.ShippedCells, report.EnglishCells, report.UntranslatedCells));
        text.AppendLine(TranslatorMessages.Text(TranslatorMessages.TextFiles, report.TextFiles.Count(file => file.Status == "translated")));
        if (report.UnmappedCharacters.Count > 0)
        {
            text.AppendLine(TranslatorMessages.Text(TranslatorMessages.UnmappedLine, report.UnmappedCharacters.Count));
        }

        if (report.ExeFiles.Any(file => file.Edited > 0))
        {
            text.AppendLine(TranslatorMessages.Text(TranslatorMessages.ExeStrings, report.ExeFiles.Max(file => file.Edited), report.ExeFiles.Max(file => file.NoWording)));
        }

        if (report.ExeTooLong.Count > 0)
        {
            text.AppendLine(TranslatorMessages.Text(TranslatorMessages.ExeTooLongLine, report.ExeTooLong.Count));
        }

        text.Append(TranslatorMessages.Text(TranslatorMessages.ReportAt, reportPath));
        return text.ToString();
    }

    private static void RequireClosed(TranslatorSettings settings)
    {
        if (settings.ClientRunning?.Invoke() == true)
        {
            throw new TranslatorException(TranslatorMessages.ClientRunning);
        }
    }

    private static Action<double> Gate(TranslatorSettings settings, TranslatorStage stage)
    {
        var last = -1.0;
        return fraction =>
        {
            if (fraction - last < 0.01 && fraction < 1.0)
            {
                return;
            }

            last = fraction;
            Report(settings, stage, fraction);
        };
    }

    private static void Report(TranslatorSettings settings, TranslatorStage stage, double fraction)
    {
        if (settings.Progress is null)
        {
            return;
        }

        var key = stage switch
        {
            TranslatorStage.Checking => TranslatorMessages.StageChecking,
            TranslatorStage.Scanning => TranslatorMessages.StageScanning,
            TranslatorStage.Writing => TranslatorMessages.StageWriting,
            TranslatorStage.Verifying => TranslatorMessages.StageVerifying,
            TranslatorStage.TextFiles => TranslatorMessages.StageTextFiles,
            _ => TranslatorMessages.StageFinishing,
        };
        settings.Progress.Report(new TranslatorProgress(stage, Math.Clamp(fraction, 0, 1), TranslatorMessages.Text(key)));
    }

    private static string RelativeKey(string root, string path) => Path.GetRelativePath(root, path).Replace('\\', '/');

    private static string FullPath(string root, string key) => Path.Combine(root, key.Replace('/', Path.DirectorySeparatorChar));

    private static string? FileHash(string path)
    {
        if (!File.Exists(path))
        {
            return null;
        }

        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }
}
