namespace tPoseidon.Hosting;

public enum PlayFailureReason
{
    WrongPassword,
    TooManyAttempts,
    ServerUnreachable,
    WebPortClosed,
    ServerRefused,
    NotKr2014Client,
    ClientNotWritable,
    ClientRunning,
    ServerBusy,
    UpdateFailed,
    UpdatesNotTrusted,
}

public sealed class PlayFailure : HostingException
{
    public PlayFailure(PlayFailureReason reason, string summary, string? hint = null, Exception? inner = null)
        : base(summary, hint, inner)
    {
        Reason = reason;
    }

    public static string WebPortClosedHint => Loc.T(HostStr.HostPlayFailureWebPortClosedHint);

    public PlayFailureReason Reason { get; }
}
