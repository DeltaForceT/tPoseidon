using System.Globalization;

namespace tPoseidon.Core.Data;

public static class CashPolicyEnvironment
{
    public const string ModeVariable = "MT_CASH_MODE";
    public const string StartVariable = "MT_CASH_START";
    public const int WorldCode = 1;

    public static CashShopPolicy Read()
    {
        var mode = Environment.GetEnvironmentVariable(ModeVariable)?.Trim().ToUpperInvariant() switch
        {
            null or "" or "FREE" => CashMode.Free,
            "BALANCE" => CashMode.Balance,
            "DISABLED" => CashMode.Disabled,
            var other => throw new InvalidOperationException($"{ModeVariable} must be free, balance or disabled (got '{other}')."),
        };
        var start = long.TryParse(Environment.GetEnvironmentVariable(StartVariable), NumberStyles.Integer, CultureInfo.InvariantCulture, out var amount) && amount >= 0 ? amount : 0;
        return new CashShopPolicy(mode, WorldCode, start);
    }
}
