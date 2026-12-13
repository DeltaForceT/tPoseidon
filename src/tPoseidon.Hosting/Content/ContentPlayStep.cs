using tPoseidon.Core.Content;

namespace tPoseidon.Hosting.Content;

public static class ContentPlayStep
{
    public static ClientContentLayout LayoutFor(string clientFolder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(clientFolder);
        return new ClientContentLayout(clientFolder, ClientFolder.DataFolder(clientFolder), ClientFolder.MapFolder(clientFolder));
    }

    public static ClientLaunchPlan PrepareClient(HostSettings settings, string executable, Func<bool>? clientRunning = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentException.ThrowIfNullOrWhiteSpace(executable);
        var layout = LayoutFor(settings.ClientFolder);
        if (File.Exists(layout.StateFile))
        {
            var planned = ClientFolder.Plan(settings);
            if (planned.Copies.Count > 0 || RowsMissing(planned.LibConfig)) Guard(layout, () => ClientContentPatcher.Undo(layout, clientRunning ?? (() => RunningClient.IsRunning(executable))));
        }

        var plan = ClientFolder.Prepare(settings);
        ShadowSanctuaryClientData.Apply(plan.LibConfig, executable);
        ReferencedTablesClientData.Apply(plan.LibConfig, executable);
        ReferencedItemRows.Data.Apply(plan.LibConfig, executable);
        return plan;
    }

    public static ContentOutcome Apply(InstallPaths paths, HostSettings settings, Func<bool> clientRunning)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(clientRunning);
        var layout = LayoutFor(settings.ClientFolder);
        return Guard(layout, () => ClientContentPatcher.Apply(layout, ContentClientStep.Build(paths, settings), clientRunning));
    }

    public static ContentOutcome Restore(HostSettings settings, Func<bool> clientRunning)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(clientRunning);
        var layout = LayoutFor(settings.ClientFolder);
        return Guard(layout, () => ClientContentPatcher.Undo(layout, clientRunning));
    }

    public static IReadOnlyList<string> Describe(ContentOutcome outcome)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        var lines = new List<string>();
        if (outcome.Kind == ContentOutcomeKind.Applied && outcome.Packs.Count > 0) lines.Add(ContentMessages.Text(ContentMessages.MergeSummary, [string.Join(", ", outcome.Packs.Select(pack => pack.Id + "@" + pack.Version.ToString(System.Globalization.CultureInfo.InvariantCulture)))]));
        lines.AddRange(outcome.Notes.Select(note => note.Message()));
        return lines;
    }

    private static bool RowsMissing(string libconfig)
    {
        if (!File.Exists(libconfig)) return false;
        var xml = tPoseidon.Core.LibConfig.LibConfigDatDecryptor.DecryptFile(libconfig);
        return ShadowSanctuaryClientData.Check(xml).Needed || ReferencedTablesClientData.Check(xml).Needed || ReferencedItemRows.Data.Check(xml).Needed;
    }

    private static ContentOutcome Guard(ClientContentLayout layout, Func<ContentOutcome> run)
    {
        try
        {
            return run();
        }
        catch (ContentMergeException ex)
        {
            throw ex.Key == ContentMessages.MergeClientRunning
                ? new PlayFailure(PlayFailureReason.ClientRunning, ex.Text(), Loc.T(HostStr.HostClientAddressPatchCloseTheGameClientThen), ex)
                : new HostingException(ex.Text(), null, ex);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new PlayFailure(PlayFailureReason.ClientNotWritable, ContentMessages.Text(ContentMessages.MergeWriteFailed, [layout.Root, ex.Message]), Loc.T(HostStr.HostClientFolderMoveTheClientToA), ex);
        }
    }
}
