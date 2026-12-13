using System.Text.Json;
using System.Text.Json.Serialization;

namespace tPoseidon.Hosting;

public sealed class MyShopPlacement
{
    public int GoodsCode { get; set; }
    public int? Category0 { get; set; }
    public int? Category1 { get; set; }
}

public sealed class MyShopLayout
{
    public const string FileName = "my_shop_layout.json";
    public const int FirstCharacterTab = 11;
    public const int LastCharacterTab = 16;
    public const int FirstCampTab = 21;
    public const int LastCampTab = 29;

    private static readonly JsonSerializerOptions ReadOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public List<MyShopPlacement> Goods { get; set; } = [];

    public Dictionary<int, ShopWearer> Wearers { get; set; } = [];

    [JsonIgnore]
    public bool IsEmpty => Goods.Count == 0 && Wearers.Count == 0;

    public static string PathOf(InstallPaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        return Path.Combine(paths.ServerData, FileName);
    }

    public static MyShopLayout Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        if (string.IsNullOrWhiteSpace(json)) return new MyShopLayout();
        try
        {
            return JsonSerializer.Deserialize<MyShopLayout>(json, ReadOptions) ?? new MyShopLayout();
        }
        catch (JsonException ex)
        {
            throw new HostingException(Loc.F(HostStr.HostMyShopLayoutTheMyShopLayoutFile, ex.Message), Loc.T(HostStr.HostMyShopLayoutFixOrDeleteTheFile), ex);
        }
    }

    public static MyShopLayout Load(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        return File.Exists(path) ? Parse(File.ReadAllText(path)) : new MyShopLayout();
    }

    public static MyShopLayout Load(InstallPaths paths) => Load(PathOf(paths));

    public string ToJson() => JsonSerializer.Serialize(this, WriteOptions);

    public void Save(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        var directory = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        if (IsEmpty)
        {
            if (File.Exists(path)) File.Delete(path);
            return;
        }

        var staging = path + ".tmp";
        File.WriteAllText(staging, ToJson());
        File.Move(staging, path, overwrite: true);
    }

    public int Rank(int goodsCode) => Goods.FindIndex(entry => entry.GoodsCode == goodsCode);

    public MyShopPlacement? PlacementOf(int goodsCode) => Goods.FirstOrDefault(entry => entry.GoodsCode == goodsCode);

    public static bool TabFits(byte category, int category0, int category1) =>
        category == ClientGoodsCatalog.CampCategory
            ? category0 is >= FirstCampTab and <= LastCampTab && category1 / 100 == 2
            : category0 is >= FirstCharacterTab and <= LastCharacterTab && category1 / 100 == 1;
}
