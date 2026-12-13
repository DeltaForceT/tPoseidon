using tPoseidon.Core.Common;

namespace tPoseidon.Core.Content;

public sealed record ServerContentSettings(string LibConfigPath, string DataDirectory, string? MapFolder, bool AbyssEnabled, Action<string>? Log)
{
    public const string RatesFile = "server_rates.json";
    public const string FolderName = "content";

    public bool BuiltInSupplements { get; init; } = true;

    public bool ShadowSanctuaryEnabled { get; init; } = true;

    public bool RosemaryExchangeEnabled { get; init; } = true;

    public string ContentFolder => Path.Combine(DataDirectory, FolderName);

    public static ServerContentSettings Create(string libConfigPath, string dataDirectory, string? mapFolder, Action<string>? log = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(libConfigPath);
        ArgumentException.ThrowIfNullOrEmpty(dataDirectory);
        using var rates = new ServerRatesProvider(Path.Combine(dataDirectory, RatesFile), watchForChanges: false);
        return new ServerContentSettings(Path.GetFullPath(libConfigPath), Path.GetFullPath(dataDirectory), mapFolder, rates.Current.Features.AbyssDungeon, log)
        {
            ShadowSanctuaryEnabled = rates.Current.Features.ShadowSanctuary,
            RosemaryExchangeEnabled = rates.Current.Features.RosemaryExchange,
        };
    }

    public static ServerContentSettings FromEnvironment(string libConfigPath, Action<string>? log = null)
    {
        var variantRoot = Environment.GetEnvironmentVariable("MT_VARIANT_DATA_ROOT");
        var mapFolder = string.IsNullOrWhiteSpace(variantRoot) ? RepoRoot.Data("variants", "Kr2014", "map") : Path.Combine(variantRoot, "map");
        return Create(libConfigPath, RepoRoot.DataDir, mapFolder, log);
    }
}
