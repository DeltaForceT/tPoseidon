namespace tPoseidon.Core.Game.Guardian;

public static class GuardianLockOn
{
    public const string AcceptedSpeech = "Yes, My Lord.";
    public const string DeclinedSpeech = "...";

    public static bool Declines(ushort engagedEntityId, ushort guardianEntityId, ushort ownerEntityId) =>
        engagedEntityId != 0 && engagedEntityId != guardianEntityId && engagedEntityId != ownerEntityId;
}
