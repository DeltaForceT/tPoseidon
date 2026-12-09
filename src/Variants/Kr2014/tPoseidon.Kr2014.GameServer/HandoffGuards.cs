using tPoseidon.Core.Data;

internal static class HandoffGuards
{
    public static int Release(IEnumerable<InGameSessionState> sessions, ulong characterId)
    {
        ArgumentNullException.ThrowIfNull(sessions);
        var released = 0;
        foreach (var session in sessions)
        {
            if (!session.HandedOff || session.Character?.CharacterId != characterId) continue;
            session.WarpGuard.Release();
            released++;
        }
        return released;
    }
}
