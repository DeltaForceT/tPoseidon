using System.Net.Sockets;
using Npgsql;

namespace tPoseidon.Hosting.Database;

public static class DatabaseErrors
{
    private const string InvalidPassword = "28P01";
    private const string InvalidAuthorization = "28000";
    private const string UnknownDatabase = "3D000";
    private const string InsufficientPrivilege = "42501";

    public static DatabaseException Explain(Exception error, NpgsqlConnectionStringBuilder target)
    {
        ArgumentNullException.ThrowIfNull(error);
        ArgumentNullException.ThrowIfNull(target);
        var where = $"{target.Host}:{target.Port}";
        var socket = FindSocketError(error);
        if (socket is not null)
        {
            return socket.SocketErrorCode switch
            {
                SocketError.ConnectionRefused => new DatabaseException(
                    DatabaseProblem.Unreachable,
                    Loc.F(HostStr.HostDatabaseErrorsNothingAnsweredOnEitherPostgresql, where),
                    StartHint(),
                    error),
                SocketError.HostNotFound or SocketError.NoData => new DatabaseException(
                    DatabaseProblem.UnknownHost,
                    Loc.F(HostStr.HostDatabaseErrorsTheDatabaseHostCouldNot, target.Host),
                    null,
                    error),
                SocketError.TimedOut => TimedOut(where, error),
                _ => new DatabaseException(DatabaseProblem.Unreachable, Loc.F(HostStr.HostDatabaseErrorsCouldNotReachPostgresqlOn, where, socket.Message), null, error),
            };
        }

        if (error is PostgresException postgres)
        {
            return postgres.SqlState switch
            {
                InvalidPassword => new DatabaseException(
                    DatabaseProblem.WrongPassword,
                    Loc.F(HostStr.HostDatabaseErrorsPostgresqlRejectedThePasswordFor, target.Username),
                    PasswordHint(),
                    error),
                InvalidAuthorization => new DatabaseException(
                    DatabaseProblem.LoginRefused,
                    Loc.F(HostStr.HostDatabaseErrorsPostgresqlRefusedLoginFromThis, target.Username, postgres.MessageText),
                    AuthenticationHint(),
                    error),
                UnknownDatabase => new DatabaseException(
                    DatabaseProblem.UnknownDatabase,
                    Loc.F(HostStr.HostDatabaseErrorsTheDatabaseDoesNotExist, target.Database, where),
                    null,
                    error),
                InsufficientPrivilege => new DatabaseException(
                    DatabaseProblem.NotAllowed,
                    Loc.F(HostStr.HostDatabaseErrorsLoginIsNotAllowedTo, target.Username, postgres.MessageText),
                    null,
                    error),
                _ => new DatabaseException(DatabaseProblem.Other, Loc.F(HostStr.HostDatabaseErrorsPostgresqlError, postgres.SqlState, postgres.MessageText), null, error),
            };
        }

        if (error is TimeoutException || error.InnerException is TimeoutException)
        {
            return TimedOut(where, error);
        }

        return new DatabaseException(DatabaseProblem.Other, Loc.F(HostStr.HostDatabaseErrorsCouldNotConnectToPostgresql, where, error.Message), null, error);
    }

    public static DatabaseException TooOld(Version version, NpgsqlConnectionStringBuilder target, int minimum, int tested)
    {
        ArgumentNullException.ThrowIfNull(version);
        ArgumentNullException.ThrowIfNull(target);
        return new DatabaseException(
            DatabaseProblem.TooOld,
            Loc.F(HostStr.HostDatabaseErrorsPostgresqlOnIsTooOld, version.Major, version.Minor, target.Host, target.Port, minimum, tested),
            UpgradeHint(),
            null);
    }

    public static string StartHint()
    {
        if (OperatingSystem.IsWindows())
        {
            return Loc.T(HostStr.HostDatabaseErrorsOnWindowsOpenServicesServices);
        }

        if (OperatingSystem.IsMacOS())
        {
            return Loc.T(HostStr.HostDatabaseErrorsOnMacosStartPostgresApp);
        }

        return Loc.T(HostStr.HostDatabaseErrorsOnLinuxRunSudoSystemctl);
    }

    public static string UpgradeHint()
    {
        if (OperatingSystem.IsWindows())
        {
            return Loc.T(HostStr.HostDatabaseErrorsInstallANewerPostgresqlFrom);
        }

        if (OperatingSystem.IsMacOS())
        {
            return Loc.T(HostStr.HostDatabaseErrorsRunBrewInstallPostgresqlThen);
        }

        return Loc.T(HostStr.HostDatabaseErrorsInstallANewerPackageFor);
    }

    private static DatabaseException TimedOut(string where, Exception error) =>
        new(DatabaseProblem.TimedOut, Loc.F(HostStr.HostDatabaseErrorsConnectingToTimedOutA, where), null, error);

    private static string PasswordHint()
    {
        if (OperatingSystem.IsWindows())
        {
            return Loc.T(HostStr.HostDatabaseErrorsForThePostgresLoginThis);
        }

        if (OperatingSystem.IsMacOS())
        {
            return Loc.T(HostStr.HostDatabaseErrorsTryPsqlUPostgresTo);
        }

        return Loc.T(HostStr.HostDatabaseErrorsCheckThatYouCanLog);
    }

    private static string AuthenticationHint() =>
        OperatingSystem.IsLinux()
            ? Loc.T(HostStr.HostDatabaseErrorsOnLinuxThePostgresLogin)
            : Loc.T(HostStr.HostDatabaseErrorsCheckTheLoginNameAnd);

    private static SocketException? FindSocketError(Exception error)
    {
        for (var current = error; current is not null; current = current.InnerException)
        {
            if (current is SocketException socket)
            {
                return socket;
            }
        }

        return null;
    }
}
