using tPoseidon.Core.Common;
using tPoseidon.Core.Data;

namespace tPoseidon.WebShop;

public sealed record ShopOptions(string Urls, string LibConfigPath, CashShopPolicy Cash, string? ClientService = null)
{
    public const string ClientServiceVariable = "MT_CLIENT_SERVICE";
    public const string UrlsVariable = "MT_WEBSHOP_URLS";
    public const string LibConfigVariable = "MT_LIBCONFIG_PATH";
    public const string CashModeVariable = "MT_CASH_MODE";
    public const string CashStartVariable = "MT_CASH_START";
    public const int WorldCode = CashPolicyEnvironment.WorldCode;
    public const string DefaultUrls = "http://127.0.0.1:9990";

    public static ShopOptions FromEnvironment()
    {
        var urls = Environment.GetEnvironmentVariable(UrlsVariable);
        var libconfig = Environment.GetEnvironmentVariable(LibConfigVariable)
            ?? FirstExisting(
                RepoRoot.Data("variants", "Kr2014", "libconfig.dat"),
                RepoRoot.Data("variants", "Kr2014", "libconfig_eng.dat"),
                RepoRoot.Data("krn-2014.01.28", "libconfig_decrypted.xml"));
        var service = Environment.GetEnvironmentVariable(ClientServiceVariable);
        return new ShopOptions(
            string.IsNullOrWhiteSpace(urls) ? DefaultUrls : urls.Trim(),
            libconfig,
            CashFromEnvironment(),
            string.IsNullOrWhiteSpace(service) ? null : service.Trim());
    }

    public static CashShopPolicy CashFromEnvironment() => CashPolicyEnvironment.Read();

    private static string FirstExisting(params string[] paths) => paths.FirstOrDefault(File.Exists) ?? paths[^1];
}
