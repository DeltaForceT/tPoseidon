namespace tPoseidon.Core.Data;

public static class SmallDateTime
{
    private static readonly long RoundUpAt = TimeSpan.FromSeconds(29.999).Ticks;

    public static DateTimeOffset Round(DateTimeOffset value)
    {
        var ticks = value.UtcTicks;
        var floor = ticks - ticks % TimeSpan.TicksPerMinute;
        var rounded = ticks - floor >= RoundUpAt ? floor + TimeSpan.TicksPerMinute : floor;
        return new DateTimeOffset(rounded, TimeSpan.Zero);
    }
}
