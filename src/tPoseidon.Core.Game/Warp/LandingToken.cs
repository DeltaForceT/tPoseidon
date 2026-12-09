namespace tPoseidon.Core.Game.Warp;

public static class LandingToken
{
    public const uint Mask = 0x42100000u;

    public static uint ForClient(uint warpToken) => unchecked(warpToken ^ Mask);

    public static bool Matches(uint warpToken, uint echoedByClient) => ForClient(warpToken) == echoedByClient;
}
