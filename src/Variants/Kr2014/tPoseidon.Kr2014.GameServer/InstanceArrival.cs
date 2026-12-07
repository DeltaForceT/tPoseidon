internal static class InstanceArrival
{
    public static bool ClearsFloor(bool closedByRunEnd, bool othersInScene) => closedByRunEnd && !othersInScene;
}
