using tPoseidon.Core.LibConfig;

namespace tPoseidon.Hosting;

public static class LevelCapLimit
{
    public static int? For(string clientFolder)
    {
        if (string.IsNullOrWhiteSpace(clientFolder) || !Directory.Exists(clientFolder))
        {
            return null;
        }

        var chart = Path.Combine(ClientFolder.DataFolder(clientFolder), GrowthCharts.LevelExpFile);
        if (!File.Exists(chart))
        {
            return null;
        }

        var highest = GrowthCharts.HighestLevel(File.ReadAllText(chart));
        return highest > 0 ? Math.Min(highest, ServerRatesFile.LevelCapMaximum) : null;
    }
}
