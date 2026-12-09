namespace tPoseidon.Core.Data;

public sealed record JumpUpStatus(bool AlreadyJumped, int HighestLevel);

public interface IJumpUpStore
{
    JumpUpStatus? StatusOf(ulong characterId);

    bool Record(ulong characterId, int levelBefore, int tmLevelBefore);
}
