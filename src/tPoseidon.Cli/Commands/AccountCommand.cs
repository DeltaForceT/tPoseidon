using System.Globalization;
using tPoseidon.Cli.Terminal;
using tPoseidon.Core.Data;
using tPoseidon.Hosting;
using tPoseidon.Hosting.GameMaster;

namespace tPoseidon.Cli.Commands;

internal static class AccountCommand
{
    private const string Add = "add";
    private const string Password = "password";
    private const string List = "list";
    private const string Coupons = "coupons";
    private const string GiveCoupons = "give-coupons";
    private const string PasswordOption = "password";
    private const string KindOption = "kind";
    private const string CountOption = "count";

    public static int Run(InstallPaths paths, CommandLine commandLine, Prompt prompt)
    {
        commandLine.RejectUnknown(PasswordOption, KindOption, CountOption);
        var action = commandLine.Positionals.Count > 0 ? commandLine.Positionals[0] : throw new CliException(Usage);
        var expected = action == List ? 1 : 2;
        if (action is not (Add or Password or List or Coupons or GiveCoupons))
        {
            throw new CliException(Loc.F(CliStr.CliAccountCommandUnknownAccountAction, action, Usage));
        }

        if (commandLine.Positionals.Count > expected)
        {
            throw new CliException(Loc.F(CliStr.CliAccountCommandUnexpectedArgument, commandLine.Positionals[expected]));
        }

        var settings = CommandSupport.LoadSettings(paths);
        var book = new DatabasePlayerAccountBook(settings.Database);
        if (action == List)
        {
            return Show(GmPlayerAccounts.List(book));
        }

        if (commandLine.Positionals.Count < 2)
        {
            throw new CliException(Loc.F(CliStr.CliAccountCommandSayWhichAccountTposeidonAccount, action));
        }

        var name = commandLine.Positionals[1].Trim();
        if (GmPlayerAccounts.NameProblem(name) is { } nameProblem)
        {
            throw new CliException(nameProblem);
        }

        if (action == Coupons)
        {
            return Show(GmPlayerAccounts.Coupons(book, name));
        }

        if (action == GiveCoupons)
        {
            var kindText = commandLine.Option(KindOption) ?? throw new CliException(Loc.T(CliStr.CliAccountCommandSayWhichCouponsKind));
            if (!CouponRules.TryParse(kindText, out var kind))
            {
                throw new CliException(Loc.F(CliStr.CliAccountCommandIsNotACouponKind, kindText));
            }

            var countText = commandLine.Option(CountOption) ?? "1";
            if (!int.TryParse(countText, NumberStyles.None, CultureInfo.InvariantCulture, out var count))
            {
                throw new CliException(Loc.F(CliStr.CliAccountCommandIsNotACouponCount, countText));
            }

            return Show(GmPlayerAccounts.GiveCoupons(book, name, kind, count));
        }

        if (action == Add && book.Exists(name))
        {
            throw new CliException(Loc.F(CliStr.CliAccountCommandThereIsAlreadyAnAccount, name, name));
        }

        var password = commandLine.Option(PasswordOption) ?? AskPassword(prompt, name);
        return Show(action == Add ? GmPlayerAccounts.Add(book, name, password) : GmPlayerAccounts.SetPassword(book, name, password));
    }

    public static void WriteHelp()
    {
        Console.WriteLine(Loc.T(CliStr.CliAccountCommandAccountOptions));
        Console.WriteLine(Loc.T(CliStr.CliAccountCommandAccountAddNamePasswordText));
        Console.WriteLine(Loc.T(CliStr.CliAccountCommandAccountPasswordNamePasswordText));
        Console.WriteLine(Loc.T(CliStr.CliAccountCommandAccountListShowTheAccounts));
        Console.WriteLine(Loc.T(CliStr.CliAccountCommandAccountCouponsName));
        Console.WriteLine(Loc.T(CliStr.CliAccountCommandAccountGiveCouponsName));
    }

    private static string Usage => Loc.T(CliStr.CliAccountCommandUseTposeidonAccountAddName);

    private static string AskPassword(Prompt prompt, string name)
    {
        while (true)
        {
            var password = prompt.AskSecret(Loc.F(CliStr.CliAccountCommandPasswordFor, name));
            if (password.Length > 0 && prompt.AskSecret(Loc.T(CliStr.CliAccountCommandSamePasswordAgain)) == password)
            {
                return password;
            }

            Console.WriteLine(password.Length == 0 ? Loc.T(CliStr.CliAccountCommandThePasswordCannotBeEmpty) : Loc.T(CliStr.CliAccountCommandThePasswordsDidNotMatch));
        }
    }

    private static int Show(GmOutcome outcome)
    {
        if (outcome.Refused)
        {
            throw new CliException(outcome.Lines[0]);
        }

        foreach (var line in outcome.Lines)
        {
            Console.WriteLine(line);
        }

        return 0;
    }
}
