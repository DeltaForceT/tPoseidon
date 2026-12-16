using tPoseidon.Core.Data;

internal static class AccountPresence
{
    public static Task LeaveAsync(IAccountStore accounts, uint accountId, DateTimeOffset? handoffMarker, TimeSpan grace)
    {
        ArgumentNullException.ThrowIfNull(accounts);
        if (handoffMarker is not { } marker)
        {
            accounts.TransitionToOffline(accountId);
            return Task.CompletedTask;
        }
        return ReleaseUnlandedAsync(accounts, accountId, marker, grace);
    }

    private static async Task ReleaseUnlandedAsync(IAccountStore accounts, uint accountId, DateTimeOffset marker, TimeSpan grace)
    {
        await Task.Delay(grace).ConfigureAwait(false);
        accounts.ReleaseAbandonedHandoff(accountId, marker);
    }
}
