namespace tPoseidon.Core.InterServer;

public static class ZoneTransferRules
{
    public const ushort FirstZone = 1;
    public const ushort LastZone = 999;

    public static bool ZoneConfigured(ushort zone) => zone >= FirstZone && zone <= LastZone;

    public static bool EnterAllowed(EnterZoneDone done)
    {
        ArgumentNullException.ThrowIfNull(done);
        return done.CharUid != 0 && ZoneConfigured(done.ZoneId);
    }
}
