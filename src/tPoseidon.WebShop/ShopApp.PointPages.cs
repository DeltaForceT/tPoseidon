using System.Globalization;
using System.Net;
using System.Text;
using tPoseidon.Core.Data;

namespace tPoseidon.WebShop;

public sealed partial class ShopApp
{
    public const string FreePointText = "99999999";
    public const string ClosedPointText = "0";

    public async Task<IResult> MyPointAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        NoStore(context);
        var form = context.Request.HasFormContentType
            ? await context.Request.ReadFormAsync(context.RequestAborted).ConfigureAwait(false)
            : null;
        var name = form?[AccountField].ToString().Trim();
        var remote = RemoteOf(context);
        var account = string.IsNullOrEmpty(name) ? OnlyPlayerAt(remote) : _accounts.Find(name);
        if (ShopGate.Check(account, remote) != ShopRefusal.None)
        {
            Console.WriteLine($"[webshop] cash balance refused for {(string.IsNullOrEmpty(name) ? "the player at " + remote : name)}");
            return Results.Text(ClosedPointText, "text/plain; charset=utf-8", Encoding.UTF8, StatusCodes.Status403Forbidden);
        }

        var text = _cashPolicy.Mode switch
        {
            CashMode.Free => FreePointText,
            CashMode.Balance => _cash.Balance(account!.AccountId, _cashPolicy.StartingBalance).ToString(CultureInfo.InvariantCulture),
            _ => ClosedPointText,
        };
        Console.WriteLine($"[webshop] cash balance for {account!.Username}: {text}");
        return Results.Text(text, "text/plain; charset=utf-8", Encoding.UTF8);
    }

    private ShopAccount? OnlyPlayerAt(IPAddress remote)
    {
        var inGame = _accounts.InGameAt(remote);
        return inGame.Count == 1 ? inGame[0] : null;
    }

    public async Task<IResult> ChargePointPageAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        NoStore(context);
        var (session, refusal) = await EnterAsync(context).ConfigureAwait(false);
        if (session is null) return Results.Text(RefusalPage(refusal), "text/html; charset=utf-8", Encoding.UTF8, StatusCodes.Status403Forbidden);
        var body = _cashPolicy.Mode switch
        {
            CashMode.Free => "<div class=\"box\"><h1>Cash</h1><div>Everything in this shop is free on this server, so there is nothing to charge.</div></div>",
            CashMode.Balance => "<div class=\"box\"><h1>Cash</h1>" + BalanceLine(session.AccountId) +
                "<div class=\"note\">Cash on this server is handed out by its host. Ask them if you need more.</div></div>",
            _ => "<div class=\"box\"><h1>Cash</h1>" + Error(CashShopRules.Describe(CashShopResult.ShopClosed)) + "</div>",
        };
        return Page("Cash", body);
    }
}
