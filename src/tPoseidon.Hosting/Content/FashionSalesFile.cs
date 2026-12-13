using System.Text;
using System.Text.Json;
using tPoseidon.Core.Content;

namespace tPoseidon.Hosting.Content;

public static class FashionSalesFile
{
    public const string FileName = "fashion-sales.json";
    public const string ScriptName = "fashion.tscript";
    private static readonly JsonSerializerOptions Format = new() { WriteIndented = true };

    public static string PathOf(InstallPaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        return Path.Combine(paths.ServerData, FileName);
    }

    public static string ScriptFolder(InstallPaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        return Path.Combine(paths.ServerData, "scripts", "npc");
    }

    public static FashionSales Load(InstallPaths paths)
    {
        var path = PathOf(paths);
        if (!File.Exists(path)) return FashionSales.Empty;
        try
        {
            return JsonSerializer.Deserialize<FashionSales>(File.ReadAllText(path, Encoding.UTF8), Format) ?? FashionSales.Empty;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            throw new HostingException(Loc.F(HostStr.HostFashionSalesCouldNotBeRead, path, ex.Message), null, ex);
        }
    }

    public static void Save(InstallPaths paths, FashionSales sales)
    {
        ArgumentNullException.ThrowIfNull(sales);
        if (sales.IsFull) throw new HostingException(Loc.F(HostStr.HostFashionSalesTooMany, FashionSales.MaxPrizes), null, null);
        var path = PathOf(paths);
        var folder = ScriptFolder(paths);
        var script = Path.Combine(folder, ScriptName);
        try
        {
            Directory.CreateDirectory(paths.ServerData);
            Replace(path, JsonSerializer.Serialize(sales, Format));
            var text = sales.Script();
            if (text.Length == 0)
            {
                if (File.Exists(script)) File.Delete(script);
                return;
            }

            Directory.CreateDirectory(folder);
            Replace(script, text);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new HostingException(Loc.F(HostStr.HostFashionSalesCouldNotBeSaved, ex.Message), null, ex);
        }
    }

    private static void Replace(string path, string text)
    {
        var staging = path + ".new";
        File.WriteAllText(staging, text, new UTF8Encoding(false));
        File.Move(staging, path, overwrite: true);
    }
}
