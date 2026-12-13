using System.Runtime.Versioning;
using Microsoft.Win32;

namespace tPoseidon.Hosting.ClientScan;

public sealed class ClientRegistryCheck : IClientCheck
{
    public const string CheckId = "registry";
    public const string Use3DEffectValue = "Use3DEffect";

    public string Id => CheckId;

    public bool ReadsWorldData => false;

    public IReadOnlyList<ScanFinding> Run(ClientScanContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!OperatingSystem.IsWindows() || context.ExecutablePath is not { } executable)
        {
            return [];
        }

        var company = ClientSetupProfile.CompanyIn(File.ReadAllBytes(executable));
        if (company is null)
        {
            return [ScanFinding.Warning(Id, Loc.F(HostStr.HostClientRegistryCheckTheRegistryNameTheClient, Path.GetFileName(executable)))];
        }

        return [ReadUse3DEffect(new ClientSetupProfile(company, ClientSetupProfile.NameFor(context.Plan.Service)))];
    }

    [SupportedOSPlatform("windows")]
    private static ScanFinding ReadUse3DEffect(ClientSetupProfile profile)
    {
        using var key = Registry.CurrentUser.OpenSubKey(profile.KeyPath);
        if (key is null)
        {
            return ScanFinding.Pass(CheckId, Loc.T(HostStr.HostClientRegistryCheckTheClientHasNotStored));
        }

        return key.GetValue(Use3DEffectValue) is 0
            ? ScanFinding.Warning(CheckId, Loc.T(HostStr.HostClientRegistryCheckTheClientSettingUse3deffectIs))
            : ScanFinding.Pass(CheckId, Loc.T(HostStr.HostClientRegistryCheckTheClientSettingsInThe));
    }
}
