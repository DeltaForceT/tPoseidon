using tPoseidon.Core.Crypto.Trident;

namespace tPoseidon.Hosting.ClientScan;

public sealed class ClientProgramCheck : IClientCheck
{
    public const string CheckId = "program";

    public string Id => CheckId;

    public bool ReadsWorldData => false;

    public IReadOnlyList<ScanFinding> Run(ClientScanContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!Directory.Exists(context.ClientFolder))
        {
            return [ScanFinding.Problem(Id, Loc.F(HostStr.HostClientProgramCheckTheFolderDoesNotExist, context.ClientFolder))];
        }

        if (context.ExecutablePath is not { } executable)
        {
            return [ScanFinding.Problem(Id, Loc.T(HostStr.HostClientProgramCheckThereIsNoTricksterBin))];
        }

        var name = Path.GetFileName(executable);
        var bytes = File.ReadAllBytes(executable);
        if (ClientAddressPatch.Slots.Any(slot => ClientAddressPatch.FindSlot(bytes, slot) < 0))
        {
            return [ScanFinding.Problem(Id, Loc.F(HostStr.HostClientProgramCheckIsNotTheKrClient, name))];
        }

        var extraction = KeyTableExtractor.Extract(bytes);
        if (extraction.Table is null)
        {
            return [ScanFinding.Problem(Id, Loc.F(HostStr.HostClientProgramCheckThePacketKeyTableCould, name, extraction.Outcome))];
        }

        return [ScanFinding.Pass(Id, Loc.F(HostStr.HostClientProgramCheckIsTheKrClientAnd, name))];
    }
}
