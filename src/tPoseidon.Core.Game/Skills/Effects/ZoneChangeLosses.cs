namespace tPoseidon.Core.Game.Skills.Effects;

public static class ZoneChangeLosses
{
    private static readonly HashSet<int> CasterBound =
    [
        1081, 1098, 1099, 1102, 1106, 1107, 1109, 1110, 1117, 1119, 1141, 1142, 1144, 1145, 1150, 1157, 1178, 1183, 1186,
        1189, 1208, 1221, 1225, 1226, 1232, 1233, 1236, 1237, 1243, 1245, 1248, 1272, 1280, 1281, 1293, 1294, 1315, 1320,
        1322, 1348, 1353, 1355, 1358, 1359, 1363, 1369, 1371, 1373, 1375, 1377, 1384, 1462, 1494, 1496,
    ];

    private static readonly HashSet<int> CasterHit =
    [
        1319, 1350, 1354,
    ];

    private static readonly HashSet<int> RestoredEmpty =
    [
        1465, 1478,
    ];

    private static readonly HashSet<int> UpdateLibraryRestoredEmpty =
    [
        1526, 1528, 1531, 1535, 1537, 1539, 1543, 1547, 1551,
    ];

    public static bool EndsAtRestore(int actionId) => CasterBound.Contains(actionId) || RestoredEmpty.Contains(actionId) || UpdateLibraryRestoredEmpty.Contains(actionId);

    public static bool NeedsCasterToAct(int actionId) => CasterHit.Contains(actionId);

    public static bool Lost(int actionId) => EndsAtRestore(actionId) || NeedsCasterToAct(actionId);
}
