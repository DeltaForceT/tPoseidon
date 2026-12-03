using tPoseidon.Core.Game.Warp;

namespace tPoseidon.Core.Net.World;

public static class ZoneRefusalFrames
{
    public const ushort LeaveZoneCancelled = 0x009B;
    public const ushort EnterZoneRefused = 0x009E;
    public const ushort LoginRefused = 0x009F;
    public const ushort ZoneChangeRefused = 0x00A2;
    public const ushort RestartChangeRefused = 0x00A3;
    public const ushort FirstZone = 1;
    public const ushort LastZone = 999;

    public static byte[] Payload() => Array.Empty<byte>();

    public static ushort ZoneChangeRefusal(byte changeType) =>
        changeType == RestartArrival.ChangeZoneType ? RestartChangeRefused : ZoneChangeRefused;

    public static bool ValidZone(ushort zone) => zone >= FirstZone && zone <= LastZone;
}
