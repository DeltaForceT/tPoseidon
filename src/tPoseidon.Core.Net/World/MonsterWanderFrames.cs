using tPoseidon.Core.Common;
using tPoseidon.Core.Game.Monsters;
using tPoseidon.Core.Net.Packets;

namespace tPoseidon.Core.Net.World;

public static class MonsterWanderFrames
{
    public static IReadOnlyList<(Opcode Opcode, byte[] Payload)> EncodeAll(MonsterWanderEvent wanderEvent)
    {
        ArgumentNullException.ThrowIfNull(wanderEvent);
        if (wanderEvent is not MonsterRelocated relocated) return new[] { Encode(wanderEvent) };

        var vanished = new PacketWriter(2);
        vanished.WriteUInt16(relocated.EntityId);
        var appeared = new PacketWriter(6);
        appeared.WriteUInt16(relocated.EntityId);
        appeared.WriteUInt16(relocated.X);
        appeared.WriteUInt16(relocated.Y);
        return new[]
        {
            (Opcode.S2C_OP_04E5_TBD, vanished.ToArray()),
            (Opcode.S2C_OP_04E6_TBD, appeared.ToArray()),
        };
    }

    public static (Opcode Opcode, byte[] Payload) Encode(MonsterWanderEvent wanderEvent)
    {
        ArgumentNullException.ThrowIfNull(wanderEvent);

        switch (wanderEvent)
        {
            case MonsterMoveStarted started:
                return (Opcode.ENTITY_MOVE, new EntityMovementPacket
                {
                    EntityId = started.EntityId,
                    FromX = started.FromX,
                    FromY = started.FromY,
                    ToX = started.ToX,
                    ToY = started.ToY,
                    Flag = MonsterWanderCycle.WalkMoveType,
                }.EncodePayload());

            case MonsterMoveRefused refused:
                return (Opcode.S2C_OP_0019_TBD, new Packet0019Tbd
                {
                    EntityId = refused.EntityId,
                    WorldX = refused.X,
                    WorldY = refused.Y,
                    StateFlag = MonsterWanderCycle.WalkMoveType,
                }.EncodePayload());

            case MonsterSpeedChanged changed:
                return (Opcode.S2C_ENTITY_SPEED, ProgressFrames.Speed(changed.EntityId, changed.Speed));

            case MonsterArrived arrived:
                return (Opcode.ENTITY_EMOTE, new EntityTickPingPacket
                {
                    EntityId = arrived.EntityId,
                }.EncodePayload());

            default:
                throw new ArgumentOutOfRangeException(
                    nameof(wanderEvent), wanderEvent.GetType().Name, "Unknown monster wander event.");
        }
    }
}
