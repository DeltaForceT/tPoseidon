namespace tPoseidon.Core.LibConfig;

public sealed record HonorTitleGradeEntry(int Id, int TitleCountMin, int TitleCountMax)
{
    public const string TableName = "HonorTitleGrade";
}
