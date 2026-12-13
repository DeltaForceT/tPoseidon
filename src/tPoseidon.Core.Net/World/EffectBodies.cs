using tPoseidon.Core.Game.Skills.Effects;

namespace tPoseidon.Core.Net.World;

public static class EffectBodies
{
    public const int StaticShield = 1118;
    public const int WildMutation = 1208;
    public const int WildChange = 1248;
    public const int Shield = 1333;
    public const int ThirdEye = 1390;
    public const int Kamikaze = 1479;
    public const int BeastDo = 1494;
    public const int CheerUpDo = 1153;
    public const int SaintPromise = 1361;
    public const int SaintOathPromise = 1386;
    public const int SummonSoulShade = 1394;
    public const int LightScroll = 1423;
    public const int FastLoad = 1476;
    public const int SelfCureDo = 1483;
    public const int SettleDownDo = 1487;
    public const int BunkerDo = 1492;
    public const int FireField = 1353;
    public const int BreakdownGround = 1358;
    public const int ElectricField = 1316;
    public const int StatUpScrollDo = 1388;
    public const int MuscleUp = 1524;
    public const int MindUp = 1525;
    public const int WillShield = 1527;
    public const int MentalBreak = 1526;
    public const int PartyGuard = 1528;
    public const int PartyGuardDo = 1529;
    public const int CrazyHammerDo = 1533;
    public const int StrongDefense = 1534;
    public const int BbongHammer = 1537;
    public const int AngerEnergy = 1540;
    public const int StrongForearm = 1541;
    public const int GoodDefence = 1542;
    public const int BearAttack = 1543;
    public const int BestShield = 1544;
    public const int BestShieldDo = 1545;
    public const int HammerWheel = 1547;
    public const int MuscleUpSkill = 4703;
    public const int MindUpSkill = 4704;
    public const int WillShieldSkill = 4706;

    private const byte LiteralFlag = 1;
    private const int ShieldBodySize = 8;
    private const int StaticShieldBodySize = 4;
    private const int KamikazeBodySize = 10;
    private const int LiteralFlagBodySize = 1;
    private const int MillisecondsPerSecond = 1000;
    private const int CheerUpBodySize = 5;
    private const int SaintPromiseBodySize = 8;
    private const int SummonSoulShadeBodySize = 8;
    private const int LightScrollBodySize = 12;
    private const int FloatBodySize = 4;
    private const int SelfCureBodySize = 12;
    private const int BunkerBodySize = 10;
    private const int FieldBodySize = 10;
    private const int SkillPairBodySize = 4;
    private const int DwordBodySize = 4;
    private const int TwoDwordBodySize = 8;
    private static readonly byte[] BreakdownGroundTail = [0, 0, 0, 0];
    private static readonly byte[] FireFieldTail = [0, 0, 0, 0];
    private static readonly byte[] ElectricFieldTail = [2, 4, 5, 0];

    private static readonly HashSet<int> Empty = new()
    {
        1079, 1081, 1084, 1088, 1091, 1092, 1095, 1097, 1098, 1101, 1102, 1104,
        1106, 1107, 1109, 1110, 1111, 1112, 1115, 1116, 1117, 1119, 1122, 1125,
        1126, 1127, 1128, 1129, 1130, 1141, 1142, 1144, 1145, 1146, 1150, 1152,
        1154, 1155, 1157, 1160, 1161, 1165, 1171, 1172, 1173, 1175, 1176, 1178,
        1183, 1189, 1198, 1210, 1211, 1212, 1213, 1217, 1223, 1225, 1226, 1228,
        1229, 1231, 1232, 1233, 1236, 1237, 1240, 1243, 1245, 1247, 1250, 1251,
        1252, 1253, 1254, 1255, 1266, 1270, 1272, 1273, 1274, 1275, 1279, 1280,
        1281, 1285, 1286, 1288, 1289, 1294, 1301, 1302, 1303, 1304, 1305, 1311,
        1319, 1320, 1322, 1324, 1332, 1337, 1338, 1339, 1340, 1341, 1342, 1345,
        1347, 1350, 1351, 1354, 1355, 1359, 1360, 1363, 1367, 1368, 1370, 1372,
        1374, 1376, 1378, 1382, 1384, 1385, 1391, 1395, 1396, 1397, 1398, 1399,
        1400, 1401, 1402, 1403, 1404, 1405, 1406, 1407, 1408, 1409, 1410, 1411,
        1412, 1413, 1414, 1415, 1416, 1417, 1418, 1419, 1420, 1421, 1424, 1426,
        1427, 1428, 1429, 1430, 1431, 1432, 1433, 1434, 1435, 1436, 1437, 1438,
        1439, 1440, 1441, 1442, 1443, 1444, 1445, 1446, 1447, 1449, 1453, 1456,
        1460, 1465, 1466, 1471, 1473, 1485, 1489, 1496,
        StatUpScrollDo, MentalBreak, PartyGuard, BbongHammer,
    };

    public static bool IsEmpty(int actionId) => Empty.Contains(actionId);

    public static IReadOnlyCollection<int> EmptyActions => Empty;

    public static bool TryWrite(SkillEffect effect, out byte[] body)
    {
        ArgumentNullException.ThrowIfNull(effect);
        var actionId = effect.Kind.ActionId;
        if (Empty.Contains(actionId))
        {
            body = Array.Empty<byte>();
            return true;
        }
        var w = new PacketWriter(LightScrollBodySize);
        switch (actionId)
        {
            case Shield:
                w.WriteInt32Field(effect.Charges);
                w.WriteInt32Field(effect.Magnitude);
                break;
            case StaticShield:
                var seconds = effect.DurationMs / MillisecondsPerSecond;
                w.WriteUInt32(effect.ElapsedMs < seconds * MillisecondsPerSecond ? (uint)(seconds - effect.ElapsedMs / MillisecondsPerSecond) : 0u);
                break;
            case Kamikaze:
                w.WriteUInt16(effect.OwnerEntityId);
                w.WriteInt32(effect.DurationMs);
                w.WriteInt32(effect.ElapsedMs);
                break;
            case CheerUpDo:
                w.WriteByte(effect.CasterEntityId == effect.OwnerEntityId ? (byte)1 : (byte)0);
                w.WriteUInt32(BitConverter.SingleToUInt32Bits(effect.TailFloat));
                break;
            case SaintPromise:
            case SaintOathPromise:
                w.WriteInt32Field(effect.Magnitude);
                w.WriteInt32(SkillEffectKinds.HealPeriodMs);
                break;
            case SummonSoulShade:
                w.WriteInt32(0);
                w.WriteInt32(effect.DurationMs);
                break;
            case LightScroll:
                w.WriteInt32(effect.ElapsedMs);
                w.WriteInt32Field(effect.Magnitude);
                w.WriteInt32(effect.DurationMs / MillisecondsPerSecond);
                break;
            case FastLoad:
            case SettleDownDo:
                w.WriteUInt32(BitConverter.SingleToUInt32Bits(effect.TailFloat));
                break;
            case SelfCureDo:
                w.WriteInt32(effect.TickMs);
                w.WriteInt32(0);
                w.WriteInt32Field(effect.Magnitude);
                break;
            case BunkerDo:
                w.WriteUInt16(effect.OwnerEntityId);
                w.WriteInt32Field(effect.Charges);
                w.WriteInt32Field(effect.Magnitude);
                break;
            case FireField:
            case BreakdownGround:
            case ElectricField:
                w.WriteUInt16Field(effect.Magnitude);
                w.WriteUInt16(effect.Point?.X ?? 0);
                w.WriteUInt16(effect.Point?.Y ?? 0);
                w.WriteBytes(actionId == ElectricField ? ElectricFieldTail : actionId == FireField ? FireFieldTail : BreakdownGroundTail);
                break;
            case MuscleUp when effect.SkillId == MuscleUpSkill:
            case MindUp when effect.SkillId == MindUpSkill:
            case WillShield when effect.SkillId == WillShieldSkill:
                w.WriteUInt16((ushort)actionId);
                w.WriteUInt16((ushort)effect.SkillId);
                break;
            case PartyGuardDo:
                w.WriteUInt32((ushort)(effect.DurationMs / MillisecondsPerSecond * MillisecondsPerSecond));
                break;
            case CrazyHammerDo:
                w.WriteInt32(1);
                w.WriteInt32(1);
                break;
            case StrongDefense:
                w.WriteInt32(effect.DurationMs);
                break;
            case AngerEnergy:
            case StrongForearm:
            case GoodDefence:
            case BestShieldDo:
                w.WriteInt32(effect.DurationMs - effect.ElapsedMs);
                break;
            case BearAttack:
                w.WriteInt32((ushort)(effect.DurationMs / MillisecondsPerSecond * MillisecondsPerSecond) - effect.ElapsedMs);
                break;
            case HammerWheel:
            case BestShield:
                w.WriteInt32(0);
                break;
            case WildMutation:
            case WildChange:
            case ThirdEye:
            case BeastDo:
                w.WriteByte(LiteralFlag);
                break;
            default:
                body = Array.Empty<byte>();
                return false;
        }
        body = w.ToArray();
        return true;
    }

    public static int? LengthOf(int actionId, ReadOnlySpan<byte> rest)
    {
        if (Empty.Contains(actionId)) return 0;
        return actionId switch
        {
            Shield => ShieldBodySize,
            StaticShield => StaticShieldBodySize,
            Kamikaze => KamikazeBodySize,
            WildMutation or WildChange or ThirdEye or BeastDo => LiteralFlagBodySize,
            CheerUpDo => CheerUpBodySize,
            SaintPromise or SaintOathPromise => SaintPromiseBodySize,
            SummonSoulShade => SummonSoulShadeBodySize,
            LightScroll => LightScrollBodySize,
            FastLoad or SettleDownDo => FloatBodySize,
            SelfCureDo => SelfCureBodySize,
            BunkerDo => BunkerBodySize,
            FireField or BreakdownGround or ElectricField => FieldBodySize,
            MuscleUp or MindUp or WillShield => SkillPairBodySize,
            PartyGuardDo or StrongDefense or AngerEnergy or StrongForearm or GoodDefence or BearAttack or BestShieldDo or HammerWheel or BestShield => DwordBodySize,
            CrazyHammerDo => TwoDwordBodySize,
            _ => null,
        };
    }
}
