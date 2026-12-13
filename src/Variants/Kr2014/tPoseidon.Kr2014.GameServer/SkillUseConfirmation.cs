using tPoseidon.Core.Common;
using tPoseidon.Core.Net.World;

internal static class SkillUseConfirmation
{
    public static Task SendAsync(InGameSessionState player, ushort skillId, byte level)
    {
        ArgumentNullException.ThrowIfNull(player);
        return player.SendFrameAsync(Opcode.S2C_OP_02EC_TBD, SkillFrames.UseConfirmed(skillId, level), (byte)Random.Shared.Next(1, 256), default);
    }
}
