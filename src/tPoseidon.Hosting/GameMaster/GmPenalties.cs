using tPoseidon.Core.Data.Postgres;
using tPoseidon.Hosting.Database;

namespace tPoseidon.Hosting.GameMaster;

public interface IGmPenaltyBook
{
    void SetKind(PenaltyKind kind);

    void SetTime(short code, short count, int hours);

    IReadOnlyList<PenaltyKind> Kinds();

    int Penalize(string accountName, short code, long gameMasterAccountId, string note);

    int Release(string accountName, string gameMasterName);

    IReadOnlyList<RunningPenalty> Running();
}

public sealed class DatabasePenaltyBook : IGmPenaltyBook
{
    private readonly DatabaseSettings _database;

    public DatabasePenaltyBook(DatabaseSettings database)
    {
        _database = database ?? throw new ArgumentNullException(nameof(database));
    }

    public void SetKind(PenaltyKind kind) => DatabaseAdmin.WithPenalties(_database, store =>
    {
        store.SetKind(kind);
        return 0;
    });

    public void SetTime(short code, short count, int hours) => DatabaseAdmin.WithPenalties(_database, store =>
    {
        store.SetTime(code, count, hours);
        return 0;
    });

    public IReadOnlyList<PenaltyKind> Kinds() => DatabaseAdmin.WithPenalties(_database, store => store.Kinds());

    public int Penalize(string accountName, short code, long gameMasterAccountId, string note) =>
        DatabaseAdmin.WithPenalties(_database, store => store.Penalize(accountName, code, gameMasterAccountId, note));

    public int Release(string accountName, string gameMasterName) =>
        DatabaseAdmin.WithPenalties(_database, store => store.Release(accountName, gameMasterName));

    public IReadOnlyList<RunningPenalty> Running() => DatabaseAdmin.WithPenalties(_database, store => store.Running());
}

public static class GmPenalties
{
    public const string KindName = "penalty-kind";
    public const string TimeName = "penalty-time";
    public const string PenalizeName = "penalty";
    public const string ReleaseName = "penalty-release";
    public const string ListName = "penalty-list";
    private const long OperatorAccountId = 0;
    private const string OperatorName = "operator";

    public static IReadOnlyList<string> Names { get; } = new[] { KindName, TimeName, PenalizeName, ReleaseName, ListName };

    public static IReadOnlyList<string> Help => HelpText.Join(
        [$"  {KindName,-20} <code> <name> [kind]"],
        HelpText.Lines(Loc.T(HostStr.HostGmPenaltiesKindHelp)),
        [$"                       tposeidon gm {KindName} 1001 \"Abusive chat\""],
        [$"  {TimeName,-20} <code> <count> <hours>"],
        HelpText.Lines(Loc.T(HostStr.HostGmPenaltiesTimeHelp)),
        [$"                       tposeidon gm {TimeName} 1001 1 72"],
        [$"  {PenalizeName,-20} <account> <code> [\"note\"]"],
        HelpText.Lines(Loc.T(HostStr.HostGmPenaltiesPenalizeHelp)),
        [$"                       tposeidon gm {PenalizeName} player1 1001 \"spam\""],
        [$"  {ReleaseName,-20} <account>"],
        HelpText.Lines(Loc.T(HostStr.HostGmPenaltiesReleaseHelp)),
        [$"  {ListName,-20}"],
        HelpText.Lines(Loc.T(HostStr.HostGmPenaltiesListHelp)));

    public static bool Handles(string subcommand) =>
        subcommand is KindName or TimeName or PenalizeName or ReleaseName or ListName;

    public static GmOutcome Run(IGmPenaltyBook book, string subcommand, IReadOnlyList<string> arguments)
    {
        ArgumentNullException.ThrowIfNull(book);
        ArgumentNullException.ThrowIfNull(arguments);
        return subcommand switch
        {
            KindName => SetKind(book, arguments),
            TimeName => SetTime(book, arguments),
            PenalizeName => Penalize(book, arguments),
            ReleaseName => Release(book, arguments),
            _ => List(book),
        };
    }

    private static GmOutcome SetKind(IGmPenaltyBook book, IReadOnlyList<string> arguments)
    {
        short kind = 0;
        if (arguments.Count is < 2 or > 3 || !short.TryParse(arguments[0], out var code)
            || (arguments.Count == 3 && !short.TryParse(arguments[2], out kind)))
        {
            throw new HostingException(Loc.F(HostStr.HostGmPenaltiesUsageTposeidonGmCodeName, KindName));
        }

        book.SetKind(new PenaltyKind(code, arguments[1], kind));
        return new GmOutcome(GmOutcome.Done, new[] { Loc.F(HostStr.HostGmPenaltiesPenaltyKindIs, code, arguments[1]) });
    }

    private static GmOutcome SetTime(IGmPenaltyBook book, IReadOnlyList<string> arguments)
    {
        if (arguments.Count != 3 || !short.TryParse(arguments[0], out var code)
            || !short.TryParse(arguments[1], out var count) || !int.TryParse(arguments[2], out var hours) || count < 1 || hours < 1)
        {
            throw new HostingException(Loc.F(HostStr.HostGmPenaltiesUsageTposeidonGmCodeCount, TimeName));
        }

        book.SetTime(code, count, hours);
        return new GmOutcome(GmOutcome.Done, new[] { Loc.F(HostStr.HostGmPenaltiesPenaltyStepHourS, code, count, hours) });
    }

    private static GmOutcome Penalize(IGmPenaltyBook book, IReadOnlyList<string> arguments)
    {
        if (arguments.Count is < 2 or > 3 || !short.TryParse(arguments[1], out var code))
        {
            throw new HostingException(Loc.F(HostStr.HostGmPenaltiesUsageTposeidonGmAccountCode, PenalizeName));
        }

        var note = arguments.Count == 3 ? arguments[2] : string.Empty;
        var result = book.Penalize(arguments[0], code, OperatorAccountId, note);
        var line = result switch
        {
            PenaltyResults.Ok => Loc.F(HostStr.HostGmPenaltiesAccountIsBlockedWithPenalty, arguments[0], code),
            PenaltyResults.NoAccount => Loc.F(HostStr.HostPlayAccountThereIsNoAccountNamed, arguments[0]),
            PenaltyResults.AlreadyPenalized => Loc.F(HostStr.HostGmPenaltiesAccountAlreadyHasARunning, arguments[0]),
            PenaltyResults.Withdrawn => Loc.F(HostStr.HostGmPenaltiesAccountIsWithdrawn, arguments[0]),
            _ => Loc.F(HostStr.HostGmPenaltiesThePenaltyWasNotStored, result),
        };
        var ok = result == PenaltyResults.Ok;
        return new GmOutcome(ok ? GmOutcome.Done : GmOutcome.NotDone, new[] { line }, Refused: !ok);
    }

    private static GmOutcome Release(IGmPenaltyBook book, IReadOnlyList<string> arguments)
    {
        if (arguments.Count != 1)
        {
            throw new HostingException(Loc.F(HostStr.HostGmPenaltiesUsageTposeidonGmAccount, ReleaseName));
        }

        var released = book.Release(arguments[0], OperatorName);
        return released == 0
            ? new GmOutcome(GmOutcome.NotDone, new[] { Loc.F(HostStr.HostGmPenaltiesAccountHasNoRunningPenalty, arguments[0]) }, Refused: true)
            : new GmOutcome(GmOutcome.Done, new[] { Loc.F(HostStr.HostGmPenaltiesReleasedPenaltyIesOf, released, arguments[0]) });
    }

    private static GmOutcome List(IGmPenaltyBook book)
    {
        var kinds = book.Kinds();
        var running = book.Running();
        var lines = new List<string> { kinds.Count == 0 ? Loc.T(HostStr.HostGmPenaltiesNoPenaltyKinds) : Loc.T(HostStr.HostGmPenaltiesPenaltyKinds) };
        lines.AddRange(kinds.Select(kind => Loc.F(HostStr.HostGmPenaltiesKind, kind.Code, kind.Name, kind.Kind)));
        lines.Add(running.Count == 0 ? Loc.T(HostStr.HostGmPenaltiesNoRunningPenalties) : Loc.T(HostStr.HostGmPenaltiesRunningPenalties));
        lines.AddRange(running.Select(penalty =>
            Loc.F(HostStr.HostGmPenaltiesHFromYyyyMmDd, penalty.AccountName, penalty.PenaltyName, penalty.Count, penalty.Hours, penalty.AppliedAt.ToLocalTime(), penalty.ReleaseAt.ToLocalTime(), (string.IsNullOrEmpty(penalty.Note) ? string.Empty : $" ({penalty.Note})"))));
        return new GmOutcome(GmOutcome.Done, lines);
    }
}
