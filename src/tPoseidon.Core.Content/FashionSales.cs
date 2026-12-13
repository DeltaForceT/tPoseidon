using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json.Serialization;

namespace tPoseidon.Core.Content;

public sealed record FashionOffer(long ItemId, uint CharacterTypes);

public sealed record FashionMachine(string Name, int NpcType, int MapId, int X, int Y, long Price);

public sealed record FashionGift(long ItemId, uint CharacterTypes, int Revision);

public sealed record FashionTryOn(string Character, int Revision, IReadOnlyList<FashionOffer> Items);

public sealed record FashionSales
{
    public const int MaxPrizes = 400;
    private const int CharacterTypes = 27;

    public static FashionSales Empty { get; } = new();

    [JsonIgnore]
    public bool IsFull => Prizes.Count > MaxPrizes || Gifts.Count > MaxPrizes;

    public FashionMachine? Machine { get; init; }

    public IReadOnlyList<FashionOffer> Prizes { get; init; } = [];

    public IReadOnlyList<FashionGift> Gifts { get; init; } = [];

    public FashionTryOn? TryOn { get; init; }

    public int LastRevision { get; init; }

    public FashionSales WithPrizes(IEnumerable<FashionOffer> offers)
    {
        ArgumentNullException.ThrowIfNull(offers);
        var prizes = Prizes.ToList();
        foreach (var offer in offers)
        {
            prizes.RemoveAll(known => known.ItemId == offer.ItemId);
            prizes.Add(offer);
        }

        return this with { Prizes = prizes };
    }

    public FashionSales WithGifts(IEnumerable<FashionOffer> offers)
    {
        ArgumentNullException.ThrowIfNull(offers);
        var gifts = Gifts.ToList();
        var revision = LastRevision;
        foreach (var offer in offers)
        {
            if (gifts.Any(known => known.ItemId == offer.ItemId)) continue;
            gifts.Add(new FashionGift(offer.ItemId, offer.CharacterTypes, ++revision));
        }

        return this with { Gifts = gifts, LastRevision = revision };
    }

    public FashionSales WithTryOn(string character, IReadOnlyList<FashionOffer> offers)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(character);
        ArgumentNullException.ThrowIfNull(offers);
        return this with { TryOn = new FashionTryOn(character.Trim(), LastRevision + 1, offers), LastRevision = LastRevision + 1 };
    }

    public FashionSales Without(IReadOnlyCollection<long> itemIds)
    {
        ArgumentNullException.ThrowIfNull(itemIds);
        var tryOn = TryOn is { } kept && kept.Items.Where(offer => !itemIds.Contains(offer.ItemId)).ToList() is { Count: > 0 } left ? (left.Count == kept.Items.Count ? kept : kept with { Items = left }) : null;
        return this with
        {
            Prizes = Prizes.Where(offer => !itemIds.Contains(offer.ItemId)).ToList(),
            Gifts = Gifts.Where(gift => !itemIds.Contains(gift.ItemId)).ToList(),
            TryOn = tryOn,
        };
    }

    public string Script()
    {
        var text = new StringBuilder();
        if (Machine is { } machine && Prizes.Count > 0) WriteMachine(text, machine);
        if (Gifts.Count > 0)
        {
            text.Append("on login {\n");
            foreach (var gift in Gifts.OrderBy(gift => gift.Revision))
            {
                text.Append(CultureInfo.InvariantCulture, $"    if (char.fashion_gift < {gift.Revision}) {{\n");
                text.Append(CultureInfo.InvariantCulture, $"        if ({Fits(gift.CharacterTypes)}) {{\n");
                text.Append(CultureInfo.InvariantCulture, $"            if (giveitem({gift.ItemId}) == 0) {{ tell(\"There is a present for you. Make room in your bag and log in again.\"); return; }}\n");
                text.Append("        }\n");
                text.Append(CultureInfo.InvariantCulture, $"        char.fashion_gift = {gift.Revision};\n    }}\n");
            }

            text.Append("}\n\n");
        }

        if (TryOn is { Items.Count: > 0 } tryOn)
        {
            text.Append(CultureInfo.InvariantCulture, $"on login {{\n    if (name() == {Quoted(tryOn.Character)} && char.fashion_try < {tryOn.Revision}) {{\n");
            text.Append("        let missing = 0;\n");
            foreach (var offer in tryOn.Items) text.Append(CultureInfo.InvariantCulture, $"        if (countitem({offer.ItemId}) == 0 && giveitem({offer.ItemId}) == 0) {{ missing += 1; }}\n");
            text.Append(CultureInfo.InvariantCulture, $"        char.fashion_try = {tryOn.Revision};\n");
            text.Append("        if (missing > 0) { tell(\"Your bag is full, so some of the new clothes did not fit in.\"); }\n");
            text.Append("        else { tell(\"Your new clothes are in your bag.\"); }\n    }\n}\n");
        }

        return text.ToString();
    }

    private void WriteMachine(StringBuilder text, FashionMachine machine)
    {
        text.Append(CultureInfo.InvariantCulture, $"npc {Quoted(machine.Name)} sprite {machine.NpcType} map {machine.MapId} at {machine.X}, {machine.Y} face south {{\n");
        text.Append("    mes \"Try your luck! Every prize is a piece of clothing that fits you.\";\n    menu {\n");
        text.Append(CultureInfo.InvariantCulture, $"        \"Play for {machine.Price} galder\" {{\n");
        text.Append("            let fits = 0;\n            let prize = 0;\n");
        foreach (var offer in Prizes) text.Append(CultureInfo.InvariantCulture, $"            if ({Fits(offer.CharacterTypes)}) {{ fits += 1; if (rand(fits) == 0) {{ prize = {offer.ItemId}; }} }}\n");
        text.Append("            if (fits == 0) { mes \"There is nothing in here for your character yet.\"; close; }\n");
        text.Append(CultureInfo.InvariantCulture, $"            if (takemoney({machine.Price}) == 0) {{ mes \"You need {machine.Price} galder to play.\"; close; }}\n");
        text.Append(CultureInfo.InvariantCulture, $"            if (giveitem(prize) == 0) {{ givemoney({machine.Price}); mes \"Your bag is full. You have your galder back.\"; close; }}\n");
        text.Append("            mes \"Here is your prize. It is in your bag.\";\n            close;\n        }\n");
        text.Append("        \"Not now\" { end; }\n    }\n}\n\n");
    }

    private static string Fits(uint characterTypes)
    {
        if (characterTypes == 0 || BitOperations.PopCount(characterTypes) >= CharacterTypes) return "1";
        return string.Join(" || ", Enumerable.Range(1, CharacterTypes).Where(type => (characterTypes & (1u << (type - 1))) != 0).Select(type => string.Create(CultureInfo.InvariantCulture, $"class() == {type}")));
    }

    private static string Quoted(string text) => "\"" + text.Trim().Replace("\\", string.Empty, StringComparison.Ordinal).Replace("\"", "'", StringComparison.Ordinal).Replace("\r", string.Empty, StringComparison.Ordinal).Replace("\n", " ", StringComparison.Ordinal) + "\"";
}
