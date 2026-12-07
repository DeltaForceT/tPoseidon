using tPoseidon.Core.Data;
using tPoseidon.Core.Common;
using tPoseidon.Core.Game.Monsters;
using tPoseidon.Core.Net.Packets;

internal static class TargetMarkAnswer
{
    public static byte[]? Resolve(MonsterEntity? target, bool hiddenFromViewer)
    {
        if (target is null || hiddenFromViewer) return null;
        return new MobTargetInfoPacket
        {
            EntityId = target.EntityId,
            Hp = WireLimits.Int32FieldUnsigned(target.CurrentHp),
            Mp = (uint)Math.Max(0, target.CurrentMp),
            HpBars = target.HpBarsField,
            BossFlag = MonsterVampiricHeal.IsBossFlagged(target.Atype) ? (byte)1 : (byte)0,
        }.EncodePayload();
    }

    public static byte[] ResolvePlayer(InGameSessionState target)
    {
        ArgumentNullException.ThrowIfNull(target);
        return new MobTargetInfoPacket
        {
            EntityId = target.PlayerEntityId,
            Hp = WireLimits.Int32FieldUnsigned(target.Stats?.CurrentHp ?? 0),
            Mp = (uint)Math.Max(0, target.Stats?.CurrentMp ?? 0),
        }.EncodePayload();
    }
}
