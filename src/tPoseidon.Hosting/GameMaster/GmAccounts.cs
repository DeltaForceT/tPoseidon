using System.Net;
using tPoseidon.Core.Data;
using tPoseidon.Core.Data.Postgres;
using tPoseidon.Hosting.Database;

namespace tPoseidon.Hosting.GameMaster;

public interface IGmAccountBook
{
    GmCharacterRegistration? Register(string characterName, string permittedIp);

    GmCharacterEntry? Unregister(string characterName);

    IReadOnlyList<GmCharacterEntry> List();

    IReadOnlyList<CharacterSummary> FindCharacters(string text, int limit);
}

public sealed class DatabaseGmAccountBook : IGmAccountBook
{
    private readonly DatabaseSettings _database;

    public DatabaseGmAccountBook(DatabaseSettings database)
    {
        _database = database ?? throw new ArgumentNullException(nameof(database));
    }

    public GmCharacterRegistration? Register(string characterName, string permittedIp) => DatabaseAdmin.RegisterGmCharacter(_database, characterName, permittedIp);

    public GmCharacterEntry? Unregister(string characterName) => DatabaseAdmin.UnregisterGmCharacter(_database, characterName);

    public IReadOnlyList<GmCharacterEntry> List() => DatabaseAdmin.ListGmCharacters(_database);

    public IReadOnlyList<CharacterSummary> FindCharacters(string text, int limit) => DatabaseAdmin.FindCharacters(_database, text, limit);
}

public static class GmAccounts
{
    public const string RegisterName = "register";
    public const string UnregisterName = "unregister";
    public const string ListName = "list";
    public const string LocalPermitIp = "127.0.0.1";

    public static IReadOnlyList<string> Names { get; } = new[] { RegisterName, UnregisterName, ListName };

    public static IReadOnlyList<string> Help => HelpText.Join(
        [$"  {RegisterName,-20} --character <name> [--permit-ip <address>]"],
        HelpText.Lines(Loc.F(HostStr.HostGmAccountsRegisterHelp, LocalPermitIp)),
        ["                       tposeidon gm register --character Boss"],
        [$"  {UnregisterName,-20} --character <name>"],
        HelpText.Lines(Loc.T(HostStr.HostGmAccountsUnregisterHelp)),
        [$"  {ListName,-20}"],
        HelpText.Lines(Loc.T(HostStr.HostGmAccountsListHelp)));

    public static bool IsPermitAddress(string text) => IPAddress.TryParse(text, out _);

    public static GmOutcome Register(IGmAccountBook book, string character, string permitIp)
    {
        ArgumentNullException.ThrowIfNull(book);
        var registration = book.Register(character, permitIp)
            ?? throw new HostingException(Loc.F(HostStr.HostGmAccountsThereIsNoCharacterNamed, character));
        return new GmOutcome(GmOutcome.Done, new[]
        {
            Loc.F(HostStr.HostGmAccountsIsNowTheGmCharacter, registration.CharacterName, registration.AccountId),
            Loc.F(HostStr.HostGmAccountsGmLoginIsAllowedFrom, registration.PermittedIp),
        });
    }

    public static GmOutcome Unregister(IGmAccountBook book, string character)
    {
        ArgumentNullException.ThrowIfNull(book);
        var removed = book.Unregister(character);
        return removed is null
            ? new GmOutcome(GmOutcome.NotDone, new[] { Loc.F(HostStr.HostGmAccountsIsNotARegisteredGm, character) }, Refused: true)
            : new GmOutcome(GmOutcome.Done, new[] { Loc.F(HostStr.HostGmAccountsIsNoLongerAGm, removed.CharacterName, removed.AccountName) });
    }

    public static GmOutcome List(IGmAccountBook book)
    {
        ArgumentNullException.ThrowIfNull(book);
        var entries = book.List();
        var lines = new List<string> { entries.Count == 0 ? Loc.T(HostStr.HostGmAccountsNoGmCharactersAreRegistered) : Loc.T(HostStr.HostGmAccountsGmCharacters) };
        lines.AddRange(entries.Select(Describe));
        return new GmOutcome(GmOutcome.Done, lines);
    }

    public static string Describe(GmCharacterEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var addresses = entry.PermittedIps.Count == 0 ? Loc.T(HostStr.HostGmAccountsNoAddress) : string.Join(", ", entry.PermittedIps);
        return Loc.F(HostStr.HostGmAccountsAccountGmLoginFromSince, entry.CharacterName, entry.AccountName, entry.AccountId, addresses, entry.CreatedAt.ToLocalTime());
    }
}
