namespace tPoseidon.Core.LibConfig;

public sealed record TimerMonsterRow(
    int TimerId,
    int MonsterId,
    int Map,
    DateTime? In,
    int InDaily,
    DateTime? Out,
    int OutDaily,
    int DayOfWeek,
    int TimeType,
    float Ratio,
    int Avr,
    int Max,
    int Region,
    int RetrMonNumType,
    int RetrMonNum);

public sealed record TimerMonsterTables(IReadOnlyList<TimerMonsterRow> Rows, IReadOnlySet<int> AllTypeZones, IReadOnlyList<string> Warnings)
{
    public const string RowTable = "Timer_Monster_Table";
    public const string AllTypeTable = "Timer_Monster_AllType_Map";
    public const int AllZones = 1000;
    public const int FirstMonsterId = 0x7D1;
    public const int LastMonsterId = 0xD6A;
    public const int FirstZone = 2;
    public const int LastZone = 999;

    public static IReadOnlySet<string> TableNames { get; } = new HashSet<string>(StringComparer.Ordinal) { RowTable, AllTypeTable };

    public static TimerMonsterTables Empty { get; } = new(Array.Empty<TimerMonsterRow>(), new HashSet<int>(), Array.Empty<string>());

    public static DateTime? MakeDate(int year, int month, int day, int hour, int minute)
    {
        if (year < 100 || year > 9999 || month < 1 || month > 12 || hour < 0 || hour > 23 || minute < 0 || minute > 59) return null;
        if (day < 1 || day > DateTime.DaysInMonth(year, month)) return null;
        return new DateTime(year, month, day, hour, minute, 0, DateTimeKind.Local);
    }

    public static TimerMonsterRow Build(Func<string, int> read, Func<string, float> readFloat, List<string> warnings)
    {
        ArgumentNullException.ThrowIfNull(read);
        ArgumentNullException.ThrowIfNull(readFloat);
        ArgumentNullException.ThrowIfNull(warnings);
        var timerId = (short)read("TimerID");
        var monsterId = read("MonsterID");
        if (monsterId < FirstMonsterId || monsterId > LastMonsterId) warnings.Add($"Invalid Timer Monster ID : TimerId : {timerId} , MonID : {monsterId}");
        var map = read("Map");
        if ((map < FirstZone || map > LastZone) && map != AllZones) warnings.Add($"Invalid Timer Monster's Map : TimerId : {timerId} , MapID : {map}");
        var inYear = (short)read("In_Year");
        var inMonth = (short)read("In_Month");
        var inDay = (short)read("In_Day");
        var inHour = (short)read("In_Hour");
        var inMinute = (short)read("In_Minute");
        if (inYear == 0 || inMonth == 0 || inDay == 0) warnings.Add($"Invalid Timer Monster's Create Time : TimerId : {timerId}, (time value = 0)");
        var outYear = (short)read("Out_Year");
        var outMonth = (short)read("Out_Month");
        var outDay = (short)read("Out_Day");
        var outHour = (short)read("Out_Hour");
        var outMinute = (short)read("Out_Minute");
        if (outYear == 0 || outMonth == 0 || outDay == 0) warnings.Add($"Invalid Timer Monster's Remove Time : TimerId : {timerId}, (time value = 0)");
        return new TimerMonsterRow(
            timerId,
            monsterId,
            map,
            MakeDate(inYear, inMonth, inDay, inHour, inMinute),
            read("In_DailyValue"),
            MakeDate(outYear, outMonth, outDay, outHour, outMinute),
            read("Out_DailyValue"),
            (short)read("DayOfTheWeek"),
            (short)read("TimeType"),
            readFloat("Ratio"),
            read("Avr"),
            read("Max"),
            read("Region"),
            (short)read("RetrMonNumType"),
            (short)read("RetrMonNum"));
    }
}
