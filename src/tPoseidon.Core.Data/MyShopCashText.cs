using System.Globalization;

namespace tPoseidon.Core.Data;

public static class MyShopCashText
{
    public static string Describe(long asked, MyShopCashOutcome outcome)
    {
        var inv = CultureInfo.InvariantCulture;
        if (!outcome.Done)
        {
            return outcome.Refusal switch
            {
                MyShopCashRefusal.NotKeptAsBalance => "The My Shop of this server keeps no cash balance, so no My Shop Cash was changed.",
                MyShopCashRefusal.UnknownAccount => "Your account was not found, so no My Shop Cash was changed.",
                MyShopCashRefusal.MasterUnavailable => "The My Shop could not be reached just now. No My Shop Cash was changed.",
                MyShopCashRefusal.AmountOutOfRange => "That amount of My Shop Cash is not allowed.",
                _ => "The My Shop Cash could not be changed.",
            };
        }

        var balance = outcome.Balance.ToString("N0", inv);
        if (asked > 0) return $"You received {outcome.Applied.ToString("N0", inv)} My Shop Cash. Your balance is {balance}.";
        var taken = (-outcome.Applied).ToString("N0", inv);
        return -asked > -outcome.Applied
            ? $"{taken} My Shop Cash was taken, all you had. Your balance is {balance}."
            : $"{taken} My Shop Cash was taken. Your balance is {balance}.";
    }
}
