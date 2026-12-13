namespace tPoseidon.Core.Game.Items;

public static class ItemUseWaitRules
{
    public const ushort StartedFrame = 0x005C;
    public const ushort CancelledFrame = 0x005D;
    public const byte WaitState = 7;

    public static bool Waits(float delaySeconds) => delaySeconds > 0f;

    public static int Milliseconds(float delaySeconds) => (int)((double)delaySeconds * 1000.0);

    public static bool CancelsWait(ushort opcode) => opcode is 0x0057 or 0x0058 or 0x005D or 0x0108;
}
