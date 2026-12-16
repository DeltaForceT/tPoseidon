using System.Globalization;
using System.Text;
using tPoseidon.Core.Common;
using tPoseidon.Core.Data;
using tPoseidon.Core.Data.Postgres;
using tPoseidon.Core.Net.Packets;
using tPoseidon.Hosting.Database;

namespace tPoseidon.Hosting.GameMaster;

public interface IPlayerAccountBook
{
    bool Exists(string username);

    void Create(string username, string password);

    bool SetPassword(string username, string password);

    IReadOnlyList<AccountListing> List();

    AccountCoupons? Coupons(string username);

    bool GiveCoupons(string username, CouponKind kind, int count);
}

public sealed class DatabasePlayerAccountBook : IPlayerAccountBook
{
    private readonly DatabaseSettings _database;

    public DatabasePlayerAccountBook(DatabaseSettings database)
    {
        _database = database ?? throw new ArgumentNullException(nameof(database));
    }

    public bool Exists(string username) => DatabaseAdmin.FindAccountName(_database, username) is not null;

    public void Create(string username, string password) => DatabaseAdmin.AddAccount(_database, username, password);

    public bool SetPassword(string username, string password) => DatabaseAdmin.SetAccountPassword(_database, username, password);

    public IReadOnlyList<AccountListing> List() => DatabaseAdmin.ListAccounts(_database);

    public AccountCoupons? Coupons(string username) => DatabaseAdmin.AccountCoupons(_database, username);

    public bool GiveCoupons(string username, CouponKind kind, int count) => DatabaseAdmin.GiveAccountCoupons(_database, username, kind, count);
}

public static class GmPlayerAccounts
{
    public const string AddName = "account-add";
    public const string PasswordName = "account-password";
    public const string ListName = "account-list";
    public const string CouponsName = "account-coupons";
    public const string GiveCouponsName = "account-give-coupons";

    public static IReadOnlyList<string> Names { get; } = [AddName, PasswordName, ListName, CouponsName, GiveCouponsName];

    public static string? NameProblem(string username)
    {
        ArgumentNullException.ThrowIfNull(username);
        if (username.Length == 0)
        {
            return Loc.T(HostStr.HostGmPlayerAccountsTheAccountNameCannotBe);
        }

        return Encoding.UTF8.GetByteCount(username) > LoginRequestPacket.UsernameFieldBytes
            ? Loc.F(HostStr.HostGmPlayerAccountsTheAccountNameCanBe, LoginRequestPacket.UsernameFieldBytes)
            : null;
    }

    public static string? PasswordProblem(string password)
    {
        ArgumentNullException.ThrowIfNull(password);
        if (password.Length == 0)
        {
            return Loc.T(HostStr.HostGmPlayerAccountsThePasswordCannotBeEmpty);
        }

        return Encoding.UTF8.GetByteCount(password) > LoginRequestPacket.PasswordFieldBytes
            ? Loc.F(HostStr.HostGmPlayerAccountsThePasswordCanBeAt, LoginRequestPacket.PasswordFieldBytes)
            : null;
    }

    public static GmOutcome Add(IPlayerAccountBook book, string username, string password)
    {
        ArgumentNullException.ThrowIfNull(book);
        var name = username.Trim();
        var problem = NameProblem(name) ?? PasswordProblem(password);
        if (problem is not null)
        {
            return Refuse(problem);
        }

        if (book.Exists(name))
        {
            return Refuse(Loc.F(HostStr.HostGmPlayerAccountsThereIsAlreadyAnAccount, name));
        }

        book.Create(name, password);
        return new GmOutcome(GmOutcome.Done, [Loc.F(HostStr.HostGmPlayerAccountsCreatedAccountThePlayerLogs, name)]);
    }

    public static GmOutcome SetPassword(IPlayerAccountBook book, string username, string password)
    {
        ArgumentNullException.ThrowIfNull(book);
        var name = username.Trim();
        var problem = NameProblem(name) ?? PasswordProblem(password);
        if (problem is not null)
        {
            return Refuse(problem);
        }

        return book.SetPassword(name, password)
            ? new GmOutcome(GmOutcome.Done, [Loc.F(HostStr.HostGmPlayerAccountsChangedThePasswordOfAccount, name)])
            : Refuse(Loc.F(HostStr.HostPlayAccountThereIsNoAccountNamed, name));
    }

    public static GmOutcome List(IPlayerAccountBook book)
    {
        ArgumentNullException.ThrowIfNull(book);
        var accounts = book.List();
        var lines = new List<string> { accounts.Count == 0 ? Loc.T(HostStr.HostGmPlayerAccountsThereAreNoAccounts) : Loc.F(HostStr.HostGmPlayerAccountsAccounts, accounts.Count) };
        lines.AddRange(accounts.Select(Describe));
        return new GmOutcome(GmOutcome.Done, lines);
    }

    public static GmOutcome Coupons(IPlayerAccountBook book, string username)
    {
        ArgumentNullException.ThrowIfNull(book);
        var name = username.Trim();
        if (NameProblem(name) is { } problem)
        {
            return Refuse(problem);
        }

        return book.Coupons(name) is { } coupons
            ? new GmOutcome(GmOutcome.Done, [Loc.F(HostStr.HostGmPlayerAccountsCouponsLeft, name, coupons.TimeCapsule, coupons.Slot)])
            : Refuse(Loc.F(HostStr.HostPlayAccountThereIsNoAccountNamed, name));
    }

    public static GmOutcome GiveCoupons(IPlayerAccountBook book, string username, CouponKind kind, int count)
    {
        ArgumentNullException.ThrowIfNull(book);
        var name = username.Trim();
        if (NameProblem(name) is { } problem)
        {
            return Refuse(problem);
        }

        if (!CouponRules.IsCount(count))
        {
            return Refuse(Loc.F(HostStr.HostGmPlayerAccountsNotACouponCount, CouponRules.MaxGrant));
        }

        return book.GiveCoupons(name, kind, count)
            ? new GmOutcome(GmOutcome.Done, [Loc.F(HostStr.HostGmPlayerAccountsGaveCoupons, name, count, KindName(kind))])
            : Refuse(Loc.F(HostStr.HostPlayAccountThereIsNoAccountNamed, name));
    }

    public static string KindName(CouponKind kind) => kind == CouponKind.Slot
        ? Loc.T(HostStr.HostGmPlayerAccountsSlotCoupons)
        : Loc.T(HostStr.HostGmPlayerAccountsTimeCapsuleCoupons);

    public static string Describe(AccountListing account)
    {
        ArgumentNullException.ThrowIfNull(account);
        var markers = new List<string>();
        if (account.HasGmCharacter)
        {
            markers.Add("GM");
        }

        if (account.IsMember)
        {
            markers.Add("member");
        }

        var created = account.CreatedAt.ToLocalTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        return Loc.F(HostStr.HostGmPlayerAccountsCreated, account.Username, created, (markers.Count == 0 ? string.Empty : " · " + string.Join(", ", markers)));
    }

    private static GmOutcome Refuse(string line) => new(GmOutcome.NotDone, [line], Refused: true);
}
