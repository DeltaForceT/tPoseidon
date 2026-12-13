using System.Globalization;

namespace tPoseidon.Core.Content;

public sealed record ItemHolding(string Place, int Rows);

public sealed class ItemHoldersUnavailableException : Exception
{
    public ItemHoldersUnavailableException(string message, Exception? inner = null)
        : base(message, inner)
    {
    }
}

public sealed record GuardResult(bool Allowed, IReadOnlyList<ItemHolding> Holdings, string? Failure)
{
    public static GuardResult Free { get; } = new(true, [], null);

    public int TotalRows => Holdings.Sum(holding => holding.Rows);
}

public sealed class PackRemovalGuard
{
    public const string PlaceCharacters = "characters";
    public const string PlaceCamp = "camp";
    public const string PlaceCharged = "charged";
    public const string PlaceMail = "mail";
    public const string PlaceGift = "gift";
    public const string PlaceCouple = "couple";
    public const string PlaceCashShop = "cash-shop";

    private readonly Func<IReadOnlyCollection<long>, IReadOnlyList<ItemHolding>>? _holders;

    public PackRemovalGuard(Func<IReadOnlyCollection<long>, IReadOnlyList<ItemHolding>>? holders)
    {
        _holders = holders;
    }

    public static IReadOnlyList<string> Places { get; } = [PlaceCharacters, PlaceCamp, PlaceCharged, PlaceMail, PlaceGift, PlaceCouple, PlaceCashShop];

    public static IReadOnlySet<long> ItemIdsOf(ContentPack pack, ContentBase? data = null)
    {
        ArgumentNullException.ThrowIfNull(pack);
        var ids = new SortedSet<long>();
        foreach (var table in pack.Tables)
        {
            if (!ContentIds.ItemTables.Contains(table.Name, StringComparer.Ordinal)) continue;
            var column = data?.Table(table.Name)?.KeyFields is { Count: 1 } keys ? keys[0].Name : "ID";
            foreach (var row in table.Rows)
            {
                if (long.TryParse(row.ValueOf(column)?.Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var id)) ids.Add(id);
            }
        }

        return ids;
    }

    public static IReadOnlyCollection<long> Lost(ContentPack? before, ContentPack after, ContentBase? data = null)
    {
        ArgumentNullException.ThrowIfNull(after);
        if (before is null) return [];
        var kept = ItemIdsOf(after, data);
        return ItemIdsOf(before, data).Where(id => !kept.Contains(id)).ToList();
    }

    public GuardResult Check(IReadOnlyCollection<long> itemIds)
    {
        ArgumentNullException.ThrowIfNull(itemIds);
        if (itemIds.Count == 0) return GuardResult.Free;
        if (_holders is null) return new GuardResult(false, [], ContentMessages.Text(ContentMessages.GuardNoDatabase));
        IReadOnlyList<ItemHolding> holdings;
        try
        {
            holdings = _holders(itemIds);
        }
        catch (ItemHoldersUnavailableException ex)
        {
            return new GuardResult(false, [], ContentMessages.Text(ContentMessages.GuardUnavailable, [ex.Message]));
        }

        var held = holdings.Where(holding => holding.Rows > 0).ToList();
        return held.Count == 0 ? GuardResult.Free : new GuardResult(false, held, null);
    }

    public static string Describe(GuardResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (result.Failure is { } failure) return failure;
        return string.Join("; ", result.Holdings.Select(holding => ContentMessages.Text(PlaceKey(holding.Place), [holding.Rows.ToString(CultureInfo.InvariantCulture)])));
    }

    public static string PlaceKey(string place) => place switch
    {
        PlaceCharacters => ContentMessages.GuardPlaceCharacters,
        PlaceCamp => ContentMessages.GuardPlaceCamp,
        PlaceCharged => ContentMessages.GuardPlaceCharged,
        PlaceMail => ContentMessages.GuardPlaceMail,
        PlaceGift => ContentMessages.GuardPlaceGift,
        PlaceCouple => ContentMessages.GuardPlaceCouple,
        PlaceCashShop => ContentMessages.GuardPlaceCashShop,
        _ => throw new ArgumentOutOfRangeException(nameof(place), place, null),
    };
}
