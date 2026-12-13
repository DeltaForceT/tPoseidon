using System.Globalization;
using System.Numerics;
using System.Xml.Linq;

namespace tPoseidon.Hosting;

public sealed record ShopWearer(uint CharacterTypes, int Level)
{
    private const int SpeciesCount = 9;
    private const int Types = 27;
    private const int SpeciesFilter = 4000;
    private const int JobFilter = 1000;

    private static readonly (string Name, int Type, int Sex)[] Species =
    [
        ("Bunny", 8, 2),
        ("Buffalo", 8, 1),
        ("Sheep", 4, 2),
        ("Dragon", 4, 1),
        ("Fox", 2, 2),
        ("Lion", 2, 1),
        ("Cat", 1, 2),
        ("Raccoon", 1, 1),
        ("Bear", 8, 2),
    ];

    private static readonly string[] Jobs = ["Basic Job", "1st Job", "2nd Job"];

    internal void Mark(XElement goods)
    {
        if (Level > 1) goods.SetAttributeValue("goods_char_level", Text(Level));
        var types = Enumerable.Range(1, Types).Where(type => (CharacterTypes & (1u << (type - 1))) != 0).ToList();
        if (types.Count == 0 || BitOperations.PopCount(CharacterTypes) >= Types) return;
        var kinds = types.Select(type => (type - 1) % SpeciesCount).Distinct().ToList();
        if (kinds.Count != 1) return;
        var kind = Species[kinds[0]];
        goods.SetAttributeValue("goods_limit_desc", types.Count == 1 ? Jobs[(types[0] - 1) / SpeciesCount] + " " + kind.Name : kind.Name + " Characters Only");
        goods.SetAttributeValue("goods_char_type", Text(kind.Type));
        goods.SetAttributeValue("goods_char_sex", Text(kind.Sex));
        goods.SetAttributeValue("goods_filtercode1", Text(SpeciesFilter + kinds[0] + 1));
        if (types.Count == 1) goods.SetAttributeValue("goods_filterlevel", Text(((types[0] - 1) / SpeciesCount + 1) * JobFilter));
    }

    private static string Text(int value) => value.ToString(CultureInfo.InvariantCulture);
}
