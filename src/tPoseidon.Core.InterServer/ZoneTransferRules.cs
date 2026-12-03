namespace tPoseidon.Core.InterServer;

public static class ZoneTransferRules
{
    public const ushort FirstZone = 1;
    public const ushort LastZone = 999;

    public static bool ZoneConfigured(ushort zone) => zone >= FirstZone && zone <= LastZone;

    public static bool LeaveAllowed(LeaveZoneRequest leave, bool destinationOnline)
    {
        ArgumentNullException.ThrowIfNull(leave);
        return leave.CharUid != 0 && ZoneConfigured(leave.ToZone) && destinationOnline;
    }

    public static bool EnterAllowed(EnterZoneDone done)
    {
        ArgumentNullException.ThrowIfNull(done);
        return done.CharUid != 0 && ZoneConfigured(done.ZoneId);
    }

    public static InterServerFrame Cancel(InterServerOpcode opcode, InterServerFrame request, ulong charUid)
    {
        ArgumentNullException.ThrowIfNull(request);
        return new InterServerFrame
        {
            Opcode = opcode,
            Header = new InterServerHeader
            {
                SourceServerIndex = 0,
                DestServerIndex = request.Header.SourceServerIndex,
                CharUid = charUid,
                RequestId = request.Header.RequestId,
            },
            Body = Array.Empty<byte>(),
        };
    }
}
