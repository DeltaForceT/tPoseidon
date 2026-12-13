using System.Globalization;
using System.Numerics;
using tPoseidon.Core.ClientArt.Outfits;

namespace tPoseidon.Core.Content;

public sealed record FashionIcon(string File, int Bundle)
{
    public bool IsSet => File.Length > 0;
}

public sealed record FashionBase(string Table, int Id, string Name, int ItemClass, int Type, int SubType, uint CharacterTypes, uint PivotKey, uint HideMask, string EquipFile, string PartFile, int Level, int Price, FashionIcon Inventory, FashionIcon Comment, FashionIcon Shop)
{
    public string Key => Table + ":" + Id.ToString(CultureInfo.InvariantCulture);

    public bool IsDyed => OutfitRules.IsDyed(Type);

    public string MainFile => IsDyed ? PartFile : EquipFile;

    public int CharacterType => BitOperations.PopCount(CharacterTypes) == 1 ? BitOperations.TrailingZeroCount(CharacterTypes) + 1 : 0;

    public OutfitPiece ToPiece() => new(Id, Type, SubType, PivotKey, EquipFile, PartFile, HideMask);
}

public sealed class FashionWardrobe
{
    private readonly Dictionary<string, FashionBase> _byKey;

    private readonly Dictionary<int, OutfitPiece> _bodyParts;

    private FashionWardrobe(List<FashionBase> items, Dictionary<int, OutfitPiece> bodyParts)
    {
        Items = items;
        _bodyParts = bodyParts;
        _byKey = items.ToDictionary(item => item.Key, StringComparer.Ordinal);
    }

    public IReadOnlyList<FashionBase> Items { get; }

    public FashionBase? Find(string key) => _byKey.GetValueOrDefault(key);

    public IEnumerable<FashionBase> For(int characterType, int type) => Items.Where(item => item.Type == type && OutfitRules.Fits(item.CharacterTypes, characterType));

    public IReadOnlyList<OutfitPiece> EarsAndTail(int characterType) =>
        new[] { OutfitRules.EarItem(characterType), OutfitRules.TailItem(characterType) }.Select(id => _bodyParts.GetValueOrDefault(id)).OfType<OutfitPiece>().ToList();

    public static uint FlagsOf(string text) =>
        text.Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Aggregate(0u, (flags, part) => flags | (long.TryParse(part, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var bit) ? (uint)bit : 0u));

    public static string TextOf(uint flags) =>
        flags == 0 ? "0" : string.Join('/', Enumerable.Range(0, 32).Select(bit => 1u << bit).Where(bit => (flags & bit) != 0).Select(bit => bit.ToString(CultureInfo.InvariantCulture)));

    public static FashionWardrobe Read(ContentBase data)
    {
        ArgumentNullException.ThrowIfNull(data);
        var items = new List<FashionBase>();
        var seen = new HashSet<int>();
        var bodyParts = new Dictionary<int, OutfitPiece>();
        var wanted = Enumerable.Range(1, OutfitRules.SpeciesCount).SelectMany(species => new[] { OutfitRules.EarItem(species), OutfitRules.TailItem(species) }).ToHashSet();
        foreach (var name in ContentIds.ItemTables)
        {
            if (!data.Store.TryFind(name, out var table)) continue;
            data.Store.ForEachRow(table, row =>
            {
                var type = Number("Type");
                if (type is OutfitRules.Ear or OutfitRules.Tail)
                {
                    var part = Number("ID");
                    if (wanted.Contains(part)) bodyParts.TryAdd(part, new OutfitPiece(part, type, Number("SubType"), (uint)(Wide("PivotID") is var placed and not 0 ? placed : part), Text("EquipFileName"), string.Empty));
                    return;
                }

                if (!OutfitRules.IsDyed(type) && !OutfitRules.IsDrawn(type)) return;
                var id = Number("ID");
                var item = new FashionBase(
                    name,
                    id,
                    Text("Name"),
                    Number("Class"),
                    type,
                    Number("SubType"),
                    Flags("ChrTypeFlags"),
                    (uint)(Wide("PivotID") is var pivot and not 0 ? pivot : id),
                    Flags("HideHat"),
                    Text("EquipFileName"),
                    Text("PartFileName"),
                    Number("MinLevel"),
                    Number("Value"),
                    Icon("InvFileName", "InvBundleNum") is { IsSet: true } inventory ? inventory : Icon("FileName", "BundleNum"),
                    Icon("CmtFileName", "CmtBundleNum"),
                    Icon("ShopFileName", "ShopBundleNum"));
                if (id <= 0 || item.Name.Length == 0 || !FashionFiles.IsBase(FashionFiles.BaseOf(item.MainFile), item.IsDyed ? FashionFiles.PaletteExtension : FashionFiles.PictureExtension) || (item.IsDyed && DyeRanges.Of(item.CharacterType, OutfitRules.PartOf(type)) is null) || !seen.Add(id)) return;
                items.Add(item);

                string Text(string column) => row.TryGetValue(column, out var value) ? value.Trim() : string.Empty;

                long Wide(string column) => long.TryParse(Text(column), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value) ? value : 0;

                uint Flags(string column) => FlagsOf(Text(column));

                int Number(string column) => (int)Math.Clamp(Wide(column), int.MinValue, int.MaxValue);

                FashionIcon Icon(string file, string bundle) => new(Text(file), Number(bundle));
            });
        }

        return new FashionWardrobe(items, bodyParts);
    }
}
