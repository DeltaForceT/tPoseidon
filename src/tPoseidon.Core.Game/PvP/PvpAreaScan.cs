namespace tPoseidon.Core.Game.PvP;

public static class PvpAreaScan
{
    public static List<T> Admitted<T>(IEnumerable<T> candidates, int room, Func<T, bool> skipped)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        ArgumentNullException.ThrowIfNull(skipped);
        return candidates.Where(candidate => !skipped(candidate)).Take(Math.Max(0, room)).ToList();
    }
}
