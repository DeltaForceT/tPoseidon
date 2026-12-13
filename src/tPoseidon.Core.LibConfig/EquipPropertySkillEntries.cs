namespace tPoseidon.Core.LibConfig;

public sealed record ProtectionSetEntry(int PropertyId, IReadOnlyList<int> Skills)
{
    public const string TableName = "ProtectionSet";
    public const int SkillColumns = 5;

    public bool Equals(ProtectionSetEntry? other) =>
        other is not null && PropertyId == other.PropertyId && Skills.SequenceEqual(other.Skills);

    public override int GetHashCode() => HashCode.Combine(PropertyId, Skills.Count);
}

public sealed record ItemPropToSkillEntry(int PropertyId, int SkillId)
{
    public const string TableName = "ItemPropToSkillId";
}
