namespace tPoseidon.Core.Data;

public interface ILevelMyCampGiftStore
{
    IReadOnlyList<int>? GrantLevelItems(ulong characterId, short level, IReadOnlyList<int> itemIndexes);
}
