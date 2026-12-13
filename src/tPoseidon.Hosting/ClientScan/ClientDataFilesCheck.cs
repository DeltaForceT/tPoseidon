using tPoseidon.Core.Common;

namespace tPoseidon.Hosting.ClientScan;

public sealed class ClientDataFilesCheck : IClientCheck
{
    public const string CheckId = "data-files";
    public const string LevelExpChartFile = "gulim14.fnt2";
    public const string StatusChartFile = "gulim13.fnt2";

    public string Id => CheckId;

    public bool ReadsWorldData => false;

    public IReadOnlyList<ScanFinding> Run(ClientScanContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!Directory.Exists(context.ClientFolder))
        {
            return [];
        }

        if (!Directory.Exists(context.DataFolder))
        {
            return [ScanFinding.Problem(Id, Loc.F(HostStr.HostClientDataFilesCheckThereIsNoDataFolder, context.ClientFolder))];
        }

        var findings = new List<ScanFinding>();
        var plan = context.Plan;
        foreach (var copy in plan.Copies)
        {
            findings.Add(ScanFinding.Warning(
                Id,
                Loc.F(HostStr.HostClientDataFilesCheckDataIsMissingItCan, Path.GetFileName(copy.Target), Path.GetFileName(copy.Source)),
                LibConfigFilesFix.FixId));
        }

        foreach (var missing in ClientFolder.Check(context.ClientFolder).MissingData ?? [])
        {
            findings.Add(ScanFinding.Problem(Id, Loc.F(HostStr.HostClientDataFilesCheckMissing, missing)));
        }

        if (findings.Count == 0)
        {
            findings.Add(ScanFinding.Pass(Id, Loc.F(HostStr.HostClientDataFilesCheckTheLibconfigIndexAndFont, plan.Explanation)));
        }

        foreach (var chart in new[] { LevelExpChartFile, StatusChartFile })
        {
            findings.Add(ClientFiles.Exists(Path.Combine(context.DataFolder, chart))
                ? ScanFinding.Pass(Id, Loc.F(HostStr.HostClientDataFilesCheckDataIsPresent, chart))
                : ScanFinding.Problem(Id, Loc.F(HostStr.HostClientDataFilesCheckDataIsMissingTheGame, chart)));
        }

        findings.Add(Directory.Exists(context.MapFolder)
            ? ScanFinding.Pass(Id, Loc.F(HostStr.HostClientDataFilesCheckTheMapFolderHoldsFiles, Directory.EnumerateFiles(context.MapFolder).Count()))
            : ScanFinding.Problem(Id, Loc.T(HostStr.HostClientDataFilesCheckThereIsNoDataMap)));
        return findings;
    }
}
