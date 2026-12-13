using tPoseidon.Core.Common;
using tPoseidon.Core.InterServer;

namespace tPoseidon.Kr2014.GameServer;

public sealed class ZoneHandoffArrival
{
    private const int RoutingBytes = 4;

    private readonly ushort _selfIndex;
    private readonly BrokeredJoinRegistry _joins;
    private readonly Func<PrepareEnteringZone, string?> _applyCarried;
    private readonly ZoneArrivalPoint _arrivalPoint;
    private readonly Action<string> _log;

    public ZoneHandoffArrival(
        ushort selfIndex,
        BrokeredJoinRegistry joins,
        Func<PrepareEnteringZone, string?> applyCarried,
        ZoneArrivalPoint arrivalPoint,
        Action<string> log)
    {
        _selfIndex = selfIndex;
        _joins = joins ?? throw new ArgumentNullException(nameof(joins));
        _applyCarried = applyCarried ?? throw new ArgumentNullException(nameof(applyCarried));
        _arrivalPoint = arrivalPoint ?? throw new ArgumentNullException(nameof(arrivalPoint));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public InterServerFrame? Handle(InterServerFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        PrepareEnteringZone prepare;
        try
        {
            prepare = PrepareEnteringZone.DecodeBody(frame.Body);
        }
        catch (Exception ex) when (ex is InvalidPacketException or ArgumentException or EndOfStreamException)
        {
            _log($"bad PrepareEnteringZone body: {ex.Message}");
            return frame.Body.Length < RoutingBytes
                ? null
                : Cancel(new ZoneRouting(BitConverter.ToUInt16(frame.Body, 0), BitConverter.ToUInt16(frame.Body, 2), frame.Header.CharUid));
        }

        var routing = new ZoneRouting(prepare.SourceServerIndex, prepare.ClientIndex, prepare.CharUid);
        var carriedError = _applyCarried(prepare);
        if (carriedError is not null)
        {
            _log($"carried state of char 0x{prepare.CharUid:X16} is malformed ({carriedError}); the arrival is refused");
            return Cancel(routing);
        }

        var (arrivalX, arrivalY) = _arrivalPoint.Resolve(prepare.ChangeType, prepare.FromZone, prepare.ToZone, prepare.StartX, prepare.StartY);
        _joins.Register(new BrokeredJoin(
            prepare.CharUid,
            prepare.FromZone,
            prepare.ToZone,
            prepare.Ticket,
            DateTimeOffset.UtcNow,
            prepare.ChangeType,
            arrivalX,
            arrivalY));
        _log($"PrepareEnteringZone char 0x{prepare.CharUid:X16} zone {prepare.FromZone}->{prepare.ToZone} type {prepare.ChangeType} start ({prepare.StartX},{prepare.StartY}) -> arrival ({arrivalX},{arrivalY}) ticket 0x{prepare.Ticket:X4}: {prepare.WornItems.Count} worn, {prepare.BagItems.Count} bag, {prepare.Skills.Count} skill rows; registered brokered join");

        return new InterServerFrame
        {
            Opcode = InterServerOpcode.McmdPrepareEnteringZoneAckOk,
            Header = new InterServerHeader
            {
                SourceServerIndex = _selfIndex,
                DestServerIndex = 0,
                CharUid = prepare.CharUid,
                RequestId = 0,
            },
            Body = new PrepareEnteringZoneAck
            {
                SourceServerIndex = prepare.SourceServerIndex,
                ClientIndex = prepare.ClientIndex,
                CharUid = prepare.CharUid,
                Ticket = prepare.Ticket,
                ToZone = prepare.ToZone,
                StartX = (short)arrivalX,
                StartY = (short)arrivalY,
                ChangeType = prepare.ChangeType,
            }.EncodeBody(),
        };
    }

    private InterServerFrame Cancel(ZoneRouting routing) => new()
    {
        Opcode = InterServerOpcode.McmdPrepareEnteringZoneAckCancel,
        Header = new InterServerHeader
        {
            SourceServerIndex = _selfIndex,
            DestServerIndex = 0,
            CharUid = routing.CharUid,
            RequestId = 0,
        },
        Body = new PrepareEnteringZoneCancel(routing.SourceServerIndex, routing.ClientIndex, routing.CharUid).EncodeBody(),
    };

    private readonly record struct ZoneRouting(ushort SourceServerIndex, ushort ClientIndex, ulong CharUid);
}
