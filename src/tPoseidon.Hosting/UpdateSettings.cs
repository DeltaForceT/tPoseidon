using tPoseidon.Hosting.Updates;

namespace tPoseidon.Hosting;

public enum UpdateMode
{
    NotifyOnly,
    OneClick,
    Automatic,
}

public sealed class UpdateSettings
{
    public const int DefaultCountdownMinutes = 5;
    public const int MaxCountdownMinutes = 120;
    public const int DefaultAutomaticHour = 4;

    public UpdateMode Mode { get; set; } = UpdateMode.OneClick;

    public ReleaseChannel Channel { get; set; } = ReleaseChannel.Beta;

    public int AutomaticHour { get; set; } = DefaultAutomaticHour;

    public int CountdownMinutes { get; set; } = DefaultCountdownMinutes;

    public string NoticeCharacter { get; set; } = "";

    public string NoticePassword { get; set; } = "";

    public string FeedUrl { get; set; } = "";

    public bool CanSendNotice => NoticeCharacter.Length > 0 && NoticePassword.Length > 0;

    public IReadOnlyList<string> Problems()
    {
        var problems = new List<string>();
        if (AutomaticHour is < 0 or > 23)
        {
            problems.Add(Loc.F(HostStr.HostUpdateSettingsUpdatesAutomatichourIsUseA, AutomaticHour));
        }

        if (CountdownMinutes is < 0 or > MaxCountdownMinutes)
        {
            problems.Add(Loc.F(HostStr.HostUpdateSettingsUpdatesCountdownminutesIsUseA, CountdownMinutes, MaxCountdownMinutes));
        }

        if (FeedUrl.Length > 0 && !Uri.TryCreate(FeedUrl, UriKind.Absolute, out _))
        {
            problems.Add(Loc.T(HostStr.HostUpdateSettingsUpdatesFeedurlIsNotA));
        }

        return problems;
    }
}
