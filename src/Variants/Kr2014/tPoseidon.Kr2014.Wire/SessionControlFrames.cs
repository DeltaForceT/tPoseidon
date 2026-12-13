namespace tPoseidon.Kr2014.Wire;

public static class SessionControlFrames
{
    public const ushort Request = 0x1584;
    public const ushort Answer = 0x1586;

    public static TimeCapsuleReply Reply() => new(Answer, Array.Empty<byte>());
}
