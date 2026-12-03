using tPoseidon.Core.Common;
using tPoseidon.Core.Net.World;

internal static class ZoneRefusals
{
    public static Task SendAsync(
        Func<Opcode, byte[], byte, CancellationToken, Task> send,
        ushort opcode,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(send);
        return send((Opcode)opcode, ZoneRefusalFrames.Payload(), (byte)Random.Shared.Next(1, 256), ct);
    }
}
