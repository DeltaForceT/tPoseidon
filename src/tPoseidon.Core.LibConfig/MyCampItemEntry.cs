namespace tPoseidon.Core.LibConfig;

public sealed record MyCampItemEntry(int Id, string Name, string IconFile, int IconBundle, int Attr = 0, int NCash = 0)
{
    public const string TableName = "MCItemParam";
    public const string BaseTableName = "MCItemParamBase";
    public static readonly string[] TableNames = { BaseTableName, TableName };
}
