namespace tPoseidon.Core.LibConfig;

public sealed record TutorialCourseEntry
{
    public const string GlobalTable = "TutorialInfo";
    public const string NpcTablePrefix = "TutoCourse_";

    public required string TableName { get; init; }

    public int Id { get; init; }

    public required int CourseIdx { get; init; }

    public string Name { get; init; } = string.Empty;

    public int ItemId { get; init; }

    public string Comment { get; init; } = string.Empty;

    public int ZoneId { get; init; }
}
