using tPoseidon.Core.Common;
using tPoseidon.Core.Net.Packets;

namespace tPoseidon.Core.Net.World;

public readonly record struct FixedRateRows(float ExpEvent, float TmEvent, float ExpPcRoom, float TmPcRoom);

public sealed record RateSlotState(
    float PartyExp,
    float PartyTm,
    float GuildRatio,
    FixedRateRows Fixed,
    bool PcRoom,
    float PotionExpSlot,
    float PotionTmSlot,
    float GameMasterExp,
    float GameMasterTm,
    float FortuneExp,
    float MapExp,
    float MapTm);

public static class RateSlotFrames
{
    public const int PartySlot = 0;
    public const int GuildSlot = 1;
    public const int EventSlot = 2;
    public const int PcRoomSlot = 3;
    public const int PotionSlot = 4;
    public const int GameMasterSlot = 5;
    public const int FortuneSlot = 6;
    public const int MapSlot = 7;
    public const double FixedMargin = 4.999999873689376e-05;

    public static float PotionRefresh(float factor) => tPoseidon.Core.Game.Items.ExpPotion.Refresh(factor);

    public static float PotionUse(float factor) => tPoseidon.Core.Game.Items.ExpPotion.Use(factor);

    public static float FixedSlot(float rate) => (float)((double)rate + FixedMargin);

    public static byte[] ExpPayload(RateSlotState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var slots = new float[GameBatchFloatArrayPacket.FloatCount2014];
        slots[PartySlot] = state.PartyExp;
        slots[GuildSlot] = state.GuildRatio;
        slots[EventSlot] = EventActive(state) ? FixedSlot(state.Fixed.ExpEvent) : 0f;
        slots[PcRoomSlot] = state.PcRoom ? FixedSlot(state.Fixed.ExpPcRoom) : 0f;
        slots[PotionSlot] = state.PotionExpSlot;
        slots[GameMasterSlot] = state.GameMasterExp;
        slots[FortuneSlot] = state.FortuneExp;
        slots[MapSlot] = state.MapExp;
        return new GameBatchFloatArrayPacket { Floats = slots }.EncodePayload();
    }

    public static byte[] TmPayload(RateSlotState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var slots = new float[GameBatchFloatArrayPacket.FloatCount2014];
        slots[PartySlot] = state.PartyTm;
        slots[GuildSlot] = state.GuildRatio;
        slots[EventSlot] = EventActive(state) ? FixedSlot(state.Fixed.TmEvent) : 0f;
        slots[PcRoomSlot] = state.PcRoom ? FixedSlot(state.Fixed.TmPcRoom) : 0f;
        slots[PotionSlot] = state.PotionTmSlot;
        slots[GameMasterSlot] = state.GameMasterTm;
        slots[MapSlot] = state.MapTm;
        return new GameBatchFloatArrayPacket { Floats = slots }.EncodePayload();
    }

    public static IReadOnlyList<(Opcode Opcode, byte[] Payload)> Pair(RateSlotState state, bool expFirst)
    {
        var exp = (Opcode.GAME_BATCH_CONST_376, ExpPayload(state));
        var tm = (Opcode.GAME_BATCH_CONST_377, TmPayload(state));
        return expFirst ? new[] { exp, tm } : new[] { tm, exp };
    }

    private static bool EventActive(RateSlotState state) => state.Fixed.ExpEvent > 0f || state.Fixed.TmEvent > 0f;
}
