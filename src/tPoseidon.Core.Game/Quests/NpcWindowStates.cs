namespace tPoseidon.Core.Game.Quests;

public static class NpcWindowStates
{
    public static byte? StateOf(uint functionId) => functionId switch
    {
        16 => 10,
        17 => 11,
        20 => 13,
        22 => 18,
        35 => 21,
        71 => 30,
        72 => 31,
        73 => 32,
        78 => 33,
        152 or 212 or 255 => 34,
        173 or 237 => 36,
        175 => 37,
        176 or 209 => 38,
        177 => 39,
        199 => 40,
        200 => 41,
        206 or 207 => 43,
        208 => 44,
        223 => 47,
        225 => 49,
        229 => 51,
        254 => 53,
        _ => null,
    };
}
