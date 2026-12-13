using System.Text.Json;
using System.Text.Json.Serialization;

namespace tPoseidon.Core.LibConfig;

public sealed class ShopPriceRateOverride
{
    public int MapId { get; set; }
    public float Rate { get; set; }
    public bool Remove { get; set; }
}

public sealed class ShopSellerOverride
{
    public string MapName { get; set; } = string.Empty;
    public int NpcType { get; set; }
    public int PosId { get; set; }
    public bool Remove { get; set; }
    public float? PurchaseRate { get; set; }
    public float? SellingRate { get; set; }
    public string? ItemTable { get; set; }
    public string? Script { get; set; }
}

public sealed class SkillShopPageOverride
{
    public int Kind { get; set; }
    public string Text { get; set; } = string.Empty;
}

public sealed class SkillShopSellerOverride
{
    public string MapName { get; set; } = string.Empty;
    public int NpcType { get; set; }
    public int PosId { get; set; }
    public bool Remove { get; set; }
    public int? JobQuestId { get; set; }
    public int? LimitJobType { get; set; }
    public int? ChangeType { get; set; }
    public int? ChangeJob { get; set; }
    public float? PurchaseRate { get; set; }
    public float? SellingRate { get; set; }
    public string? ItemTable { get; set; }
    public string? LimitSkillMaster { get; set; }
    public List<SkillShopPageOverride>? Pages { get; set; }
}

public sealed class ShopGoodsOverride
{
    public string Table { get; set; } = string.Empty;
    public int ItemId { get; set; }
    public bool Remove { get; set; }
    public float? PurchaseRate { get; set; }
    public float? SellingRate { get; set; }
    public bool? OutOfStock { get; set; }
}

public sealed class ShopGoodsOrderOverride
{
    public string Table { get; set; } = string.Empty;
    public List<int> ItemIds { get; set; } = new();
}

public sealed class ShopOverrides
{
    public const string FileName = "shop_overrides.json";

    public List<ShopPriceRateOverride> PriceRates { get; set; } = new();
    public List<ShopSellerOverride> Shops { get; set; } = new();
    public List<SkillShopSellerOverride> SkillShops { get; set; } = new();
    public List<ShopGoodsOverride> Goods { get; set; } = new();
    public List<ShopGoodsOrderOverride> GoodsOrder { get; set; } = new();

    public bool IsEmpty => PriceRates.Count == 0 && Shops.Count == 0 && SkillShops.Count == 0 && Goods.Count == 0 && GoodsOrder.Count == 0;

    public static ShopOverrides Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        if (string.IsNullOrWhiteSpace(json)) return new ShopOverrides();
        return JsonSerializer.Deserialize<ShopOverrides>(json, Options) ?? new ShopOverrides();
    }

    public static ShopOverrides Load(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        return File.Exists(path) ? Parse(File.ReadAllText(path)) : new ShopOverrides();
    }

    public void TakeGoodsChanges(ShopOverrides before, ShopOverrides after)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        static (string Table, int ItemId) Key(ShopGoodsOverride entry) => (entry.Table, entry.ItemId);
        var known = before.Goods.Select(Key).ToHashSet();
        var stored = after.Goods.Select(Key).ToHashSet();
        var gone = known.Where(key => !stored.Contains(key)).ToHashSet();
        Goods.RemoveAll(entry => gone.Contains(Key(entry)));
        foreach (var order in GoodsOrder)
        {
            order.ItemIds.RemoveAll(id => gone.Contains((order.Table, id)));
        }

        var mine = Goods.Select(Key).ToHashSet();
        Goods.AddRange(after.Goods.Where(entry => !known.Contains(Key(entry)) && !mine.Contains(Key(entry))));
    }

    public string ToJson() => JsonSerializer.Serialize(this, WriteOptions);

    public void Save(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        var directory = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, ToJson());
        File.Move(temporary, path, overwrite: true);
    }

    private static readonly JsonSerializerOptions Options = new()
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
}
