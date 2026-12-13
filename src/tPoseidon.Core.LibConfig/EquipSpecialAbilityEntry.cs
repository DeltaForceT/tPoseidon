namespace tPoseidon.Core.LibConfig;

public sealed record EquipSpecialAbilityEntry(int PropertyId, int Ability, int Operator)
{
    public const string TableName = "EquipSpecialAbilitySet";
}

public sealed record EquipAbilityLimitEntry(int Ability, float Limit)
{
    public const string TableName = "EquipAbilityLimit";
}
