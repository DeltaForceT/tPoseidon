using System.Globalization;
using tPoseidon.Core.Data;
using tPoseidon.Core.Data.Postgres;
using tPoseidon.Hosting.Database;

namespace tPoseidon.Hosting.GameMaster;

public sealed record InspectedPlayer(
    ulong CharacterId,
    string Name,
    uint AccountId,
    string AccountName,
    int Level,
    long Galders,
    long BankGalders,
    long? Cash,
    int TimeCapsuleCoupons,
    int SlotCoupons,
    int WarehouseSlots);

public interface IInspectBook
{
    InspectedPlayer? Open(string characterName);

    IReadOnlyList<Item> Items(InspectedPlayer player, InspectPlace place);

    long? AdjustCash(uint accountId, long delta, string reason);

    int AdjustCoupons(uint accountId, CouponKind kind, int delta);
}

public sealed class DatabaseInspectBook : IInspectBook
{
    private readonly DatabaseSettings _database;
    private readonly bool _cashKept;
    private readonly long _startingCash;
    private readonly Action<string> _audit;

    public DatabaseInspectBook(DatabaseSettings database, string shopCash, long startingCash, Action<string>? audit = null)
    {
        _database = database ?? throw new ArgumentNullException(nameof(database));
        _cashKept = string.Equals(shopCash, "balance", StringComparison.OrdinalIgnoreCase);
        _startingCash = startingCash;
        _audit = audit ?? (_ => { });
    }

    public InspectedPlayer? Open(string characterName)
    {
        ArgumentNullException.ThrowIfNull(characterName);
        return DatabaseAdmin.WithDataSource(_database, dataSource =>
        {
            if (new PostgresCharacterDirectory(dataSource).FindCharacterId(characterName.Trim()) is not { } characterId) return null;
            var accounts = new PostgresAccountStore(dataSource);
            if (new PostgresCharStore(dataSource).GetCharacterById(characterId) is not { } character) return null;
            var account = accounts.GetAccountById(character.OwnerAccountId);
            var coupons = new PostgresCouponStore(dataSource);
            return new InspectedPlayer(
                character.CharacterId,
                character.Name,
                character.OwnerAccountId,
                account?.Username ?? string.Empty,
                character.Level,
                character.Money,
                new PostgresBankStore(dataSource).GetMoney(character.OwnerAccountId),
                _cashKept ? new PostgresCashShopStore(dataSource).Balance(character.OwnerAccountId, _startingCash) : null,
                coupons.Unused(character.OwnerAccountId, CouponKind.TimeCapsule),
                coupons.Unused(character.OwnerAccountId, CouponKind.Slot),
                character.WarehouseSlots);
        });
    }

    public IReadOnlyList<Item> Items(InspectedPlayer player, InspectPlace place)
    {
        ArgumentNullException.ThrowIfNull(player);
        return DatabaseAdmin.WithDataSource(_database, dataSource =>
        {
            var items = new PostgresItemStore(dataSource);
            return place switch
            {
                InspectPlace.Bag => items.GetForCharacterBySlotKind(player.CharacterId, SlotKind.Inventory),
                InspectPlace.Warehouse => InspectPlaces.WarehouseKinds.SelectMany(kind => items.GetForCharacterBySlotKind(player.CharacterId, kind)).ToList(),
                _ => new PostgresBankStore(dataSource).GetItems(player.AccountId),
            };
        });
    }

    public long? AdjustCash(uint accountId, long delta, string reason)
    {
        ArgumentNullException.ThrowIfNull(reason);
        if (!_cashKept) return null;
        var balance = DatabaseAdmin.WithDataSource(_database, dataSource => new PostgresCashShopStore(dataSource).Grant(accountId, delta, _startingCash, reason));
        _audit($"My Shop cash of account {accountId}: {delta:+#;-#;0} asked ({reason}), balance now {balance}");
        return balance;
    }

    public int AdjustCoupons(uint accountId, CouponKind kind, int delta)
    {
        var left = DatabaseAdmin.WithDataSource(_database, dataSource =>
        {
            var coupons = new PostgresCouponStore(dataSource);
            if (delta > 0) coupons.Grant(accountId, kind, delta, 0);
            else if (delta < 0) coupons.Take(accountId, kind, -delta);
            return coupons.Unused(accountId, kind);
        });
        _audit($"{kind} coupons of account {accountId}: {delta:+#;-#;0} asked, {left} unused now");
        return left;
    }
}

public static class GmInspect
{
    public const long MaxMoneyStep = 1_000_000_000;

    public static GmOutcome Cash(IInspectBook book, InspectedPlayer player, long delta)
    {
        ArgumentNullException.ThrowIfNull(book);
        ArgumentNullException.ThrowIfNull(player);
        if (delta == 0 || Math.Abs(delta) > MaxMoneyStep) return Refuse(Loc.F(HostStr.HostGmInspectNotAnAmount, MaxMoneyStep.ToString("N0", CultureInfo.CurrentCulture)));
        var held = player.Cash;
        if (held is null) return Refuse(Loc.T(HostStr.HostGmInspectNoBalance));
        var balance = book.AdjustCash(player.AccountId, delta, delta > 0 ? "gm-panel give" : "gm-panel take");
        return balance is { } now
            ? new GmOutcome(GmOutcome.Done, [Loc.F(HostStr.HostGmInspectCashNow, player.AccountName, now.ToString("N0", CultureInfo.CurrentCulture))])
            : Refuse(Loc.T(HostStr.HostGmInspectNoBalance));
    }

    public static GmOutcome Coupons(IInspectBook book, InspectedPlayer player, CouponKind kind, int delta)
    {
        ArgumentNullException.ThrowIfNull(book);
        ArgumentNullException.ThrowIfNull(player);
        if (delta == 0 || Math.Abs(delta) > CouponRules.MaxGrant) return Refuse(Loc.F(HostStr.HostGmInspectNotACouponCount, CouponRules.MaxGrant));
        var left = book.AdjustCoupons(player.AccountId, kind, delta);
        return new GmOutcome(GmOutcome.Done, [Loc.F(HostStr.HostGmInspectCouponsNow, player.AccountName, KindName(kind), left)]);
    }

    public static string KindName(CouponKind kind) => kind == CouponKind.TimeCapsule ? Loc.T(HostStr.HostGmInspectTimeCapsule) : Loc.T(HostStr.HostGmInspectSlot);

    private static GmOutcome Refuse(string text) => new(GmOutcome.NotDone, [text], Refused: true);
}
