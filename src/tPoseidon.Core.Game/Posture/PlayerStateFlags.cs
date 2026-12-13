namespace tPoseidon.Core.Game.Posture;

public static class PlayerStateFlags
{
    public const uint Protected = 0x1;
    public const uint Hidden = 0x2;
    public const uint Dead = 0x4;
    public const uint Observer = 0x80;
    public const uint Ceremony = 0x400;

    public static uint Of(bool protectedNow, bool gameMasterHidden, bool dead, bool observer, bool inCeremony)
    {
        uint mask = 0;
        if (protectedNow) mask |= Protected;
        if (gameMasterHidden || observer) mask |= Hidden;
        if (dead) mask |= Dead;
        if (observer) mask |= Observer;
        if (inCeremony) mask |= Ceremony;
        return mask;
    }

    public static bool Any(uint mask) => mask != 0;
}
