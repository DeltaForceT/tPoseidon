using tPoseidon.Hosting;
using tPoseidon.Ui;

namespace tPoseidon.Launcher;

public sealed record LauncherNotice(BannerKind Kind, string Title, string? Detail)
{
    public static LauncherNotice Error(string title, string? detail = null) => new(BannerKind.Error, title, detail);

    public static LauncherNotice From(HostingException exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        if (exception is not PlayFailure failure)
        {
            return Error(exception.Summary, exception.Hint);
        }

        var detail = exception.Hint is null ? exception.Summary : $"{exception.Summary} {exception.Hint}";
        return failure.Reason switch
        {
            PlayFailureReason.WrongPassword => Error(Loc.T(LauncherStr.LauncherLauncherNoticeWrongAccountNameOrPassword), Loc.T(LauncherStr.LauncherLauncherNoticeCheckBothAndTryAgain)),
            PlayFailureReason.TooManyAttempts => Error(Loc.T(LauncherStr.LauncherLauncherNoticeTooManyFailedLogins), Loc.T(LauncherStr.LauncherLauncherNoticeWaitAFewMinutesAnd)),
            PlayFailureReason.ServerUnreachable => Error(Loc.T(LauncherStr.LauncherLauncherNoticeTheServerCannotBeReached), detail),
            PlayFailureReason.WebPortClosed => Error(Loc.T(LauncherStr.LauncherLauncherNoticeTheServerSWebPort), detail),
            PlayFailureReason.ServerRefused => Error(Loc.T(LauncherStr.LauncherLauncherNoticeTheServerRefusedTheRequest), detail),
            PlayFailureReason.NotKr2014Client => Error(Loc.T(LauncherStr.LauncherLauncherNoticeThisIsNotTheKr), detail),
            PlayFailureReason.ClientNotWritable => Error(Loc.T(LauncherStr.LauncherLauncherNoticeTheClientFolderCannotBe), detail),
            PlayFailureReason.ServerBusy => Error(Loc.T(LauncherStr.LauncherLauncherNoticeTheServerIsBusy), Loc.T(LauncherStr.LauncherLauncherNoticeTooManyRequestsFromYour)),
            PlayFailureReason.UpdateFailed => Error(Loc.T(LauncherStr.LauncherLauncherNoticeTheUpdateCouldNotBe), detail),
            PlayFailureReason.UpdatesNotTrusted => Error(Loc.T(LauncherStr.LauncherLauncherNoticeTheServerSUpdatesCannot), detail),
            PlayFailureReason.ClientRunning => Error(Loc.T(LauncherStr.LauncherLauncherNoticeTheGameClientIsAlready), Loc.T(LauncherStr.LauncherLauncherNoticeCloseItThenPressPlay)),
            _ => throw new ArgumentOutOfRangeException(nameof(exception), failure.Reason, "Unknown play failure."),
        };
    }
}
