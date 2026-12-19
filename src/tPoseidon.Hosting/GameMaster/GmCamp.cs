using System.Globalization;
using tPoseidon.Core.Data;
using tPoseidon.Core.Data.Postgres;
using tPoseidon.Hosting.Database;

namespace tPoseidon.Hosting.GameMaster;

public static class GmCamp
{
    public const string GiveName = "camp-give";
    public const string GiveAllName = "camp-give-all";
    public const string StockName = "camp-stock";
    public const string TakeName = "camp-take";

    public static GmOutcome Stock(IMyCampGifts gifts, string character)
    {
        ArgumentNullException.ThrowIfNull(gifts);
        var owner = gifts.Find(character);
        if (owner is null)
        {
            return Unknown(character);
        }

        var stock = gifts.Stock(owner);
        return new GmOutcome(GmOutcome.Done, new[]
        {
            Loc.F(HostStr.HostGmCampNewAndStoredMyCamp, owner.CharacterName, stock.NewItems, stock.StoredItems),
        });
    }

    public static GmOutcome Give(IMyCampGifts gifts, string character, int itemIndex, int count)
    {
        ArgumentNullException.ThrowIfNull(gifts);
        if (!MyCampGifts.IsItemIndex(itemIndex))
        {
            return Refuse(Loc.F(HostStr.HostGmCampIsNotAMyCamp, itemIndex, MyCampGifts.MinItemIndex, MyCampGifts.MaxItemIndex));
        }

        if (!MyCampGifts.IsCount(count))
        {
            return Refuse(Loc.F(HostStr.HostGmCampIsNotACountTo, count, MyCampGifts.MinCount, MyCampGifts.MaxCount));
        }

        var owner = gifts.Find(character);
        if (owner is null)
        {
            return Unknown(character);
        }

        gifts.Give(owner, itemIndex, count);
        return new GmOutcome(GmOutcome.Done, new[]
        {
            Loc.F(HostStr.HostGmCampAddedOfMyCampItem, owner.CharacterName, count, itemIndex),
        });
    }

    public static GmOutcome Take(IMyCampGifts gifts, string character, int itemIndex, int count)
    {
        ArgumentNullException.ThrowIfNull(gifts);
        if (!MyCampGifts.IsItemIndex(itemIndex))
        {
            return Refuse(Loc.F(HostStr.HostGmCampIsNotAMyCamp, itemIndex, MyCampGifts.MinItemIndex, MyCampGifts.MaxItemIndex));
        }

        if (count < MyCampGifts.MinCount)
        {
            return Refuse(Loc.F(HostStr.HostGmCampIsNotACountTo, count, MyCampGifts.MinCount, int.MaxValue));
        }

        var owner = gifts.Find(character);
        if (owner is null)
        {
            return Unknown(character);
        }

        var removed = gifts.Take(owner, itemIndex, count);
        if (removed == 0)
        {
            return Refuse(Loc.F(HostStr.HostGmCampHasNoMyCampItem, owner.CharacterName, itemIndex));
        }

        return new GmOutcome(GmOutcome.Done, new[]
        {
            Loc.F(HostStr.HostGmCampTookMyCampItem, owner.CharacterName, removed, itemIndex),
        });
    }

    public static GmOutcome GiveMatching(IMyCampGifts gifts, GameCatalog catalog, string character, string text)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(text);
        var ids = catalog.FindCampItems(text).Select(item => item.Id).ToArray();
        return GiveAll(gifts, character, ids, catalog.Problem ?? (text.Trim().Length == 0 ? Loc.T(HostStr.HostGmCampTheGameDataHasNo) : Loc.F(HostStr.HostGmCampNoMyCampItemMatches, text.Trim())));
    }

    public static GmOutcome GiveAll(IMyCampGifts gifts, string character, IReadOnlyList<int> itemIndexes, string noneReason)
    {
        ArgumentNullException.ThrowIfNull(gifts);
        ArgumentNullException.ThrowIfNull(itemIndexes);
        var owner = gifts.Find(character);
        if (owner is null)
        {
            return Unknown(character);
        }

        if (itemIndexes.Count == 0)
        {
            return Refuse(noneReason);
        }

        var result = gifts.GiveMany(owner, itemIndexes);
        return new GmOutcome(GmOutcome.Done, new[]
        {
            Loc.F(HostStr.HostGmCampAddedMyCampItemsTo, owner.CharacterName, result.Given, result.Skipped),
        });
    }

    private static GmOutcome Unknown(string character) => Refuse(Loc.F(HostStr.HostGmCampThereIsNoCharacterNamed, character));

    private static GmOutcome Refuse(string line) => new(GmOutcome.NotDone, new[] { line }, Refused: true);
}

public sealed class DatabaseGmCampGifts : IMyCampGifts
{
    private readonly DatabaseSettings _database;
    private readonly Action<string> _audit;

    public DatabaseGmCampGifts(DatabaseSettings database, Action<string>? audit = null)
    {
        _database = database ?? throw new ArgumentNullException(nameof(database));
        _audit = audit ?? (_ => { });
    }

    public MyCampOwner? Find(string characterName) => DatabaseAdmin.WithMyCampGifts(_database, gifts => gifts.Find(characterName));

    public MyCampStock Stock(MyCampOwner owner) => DatabaseAdmin.WithMyCampGifts(_database, gifts => gifts.Stock(owner));

    public MyCampBulkGift GiveMany(MyCampOwner owner, IReadOnlyList<int> itemIndexes) => DatabaseAdmin.WithMyCampGifts(_database, gifts => gifts.GiveMany(owner, itemIndexes));

    public IReadOnlyList<MyCampHeld> Held(MyCampOwner owner) => DatabaseAdmin.WithMyCampGifts(_database, gifts => gifts.Held(owner));

    public int Take(MyCampOwner owner, int itemIndex, int count)
    {
        var removed = DatabaseAdmin.WithMyCampGifts(_database, gifts => gifts.Take(owner, itemIndex, count));
        _audit($"My Camp item {itemIndex} of {owner.CharacterName} (account {owner.AccountId}): {count} asked to be taken, {removed} removed");
        return removed;
    }

    public void Give(MyCampOwner owner, int itemIndex, int count) => DatabaseAdmin.WithMyCampGifts(_database, gifts =>
    {
        gifts.Give(owner, itemIndex, count);
        return 0;
    });
}
