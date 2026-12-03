using System.Text;

namespace tPoseidon.Core.Net.Social;

public static class PlayerLocateFrames
{
    public const ushort Request = 0x0093;
    public const ushort Located = 0x0094;
    public const ushort NotConnected = 0x0095;

    public static bool TryReadRequest(ReadOnlySpan<byte> payload, Encoding encoding, out string name)
    {
        ArgumentNullException.ThrowIfNull(encoding);
        name = string.Empty;
        if (payload.IndexOf((byte)0) < 0) return false;
        name = ChatFrames.ReadText(payload, encoding);
        return true;
    }

    public static byte[] InZone(string name, ushort zone, ushort x, ushort y, ushort level, uint money, Encoding encoding)
    {
        var w = new PacketWriter(40);
        w.WriteNulTerminated(name, encoding);
        w.WriteByte(1);
        w.WriteUInt16(zone);
        w.WriteUInt16(x);
        w.WriteUInt16(y);
        w.WriteUInt16(level);
        w.WriteUInt32(money);
        return w.ToArray();
    }

    public static byte[] Absent(string name, Encoding encoding) => ChatFrames.Name(name, encoding);
}
