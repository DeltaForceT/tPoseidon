namespace tPoseidon.Core.LibConfig;

public sealed record JumpUpInfo(int MinLevel, int MaxLevel, int TmLevel, string Sender, string Title, string Message, string RewardTable);

public sealed record JumpUpReward(int CharacterType, IReadOnlyList<(int ItemId, int Count)> Items);

public sealed class JumpUpTables
{
    public const string InfoTable = "JumpingChrInfo";
    public const string DialogTable = "NpcMsg_Square_New_Npc403";
    public const string SquareTable = "NpcTalk_Square_New";
    public const string NpcMessageSuffix = "_Npc403";

    public static JumpUpTables Empty { get; } = new(null, Array.Empty<JumpUpReward>());

    private readonly Dictionary<int, JumpUpReward> _byType;

    public JumpUpTables(JumpUpInfo? info, IReadOnlyList<JumpUpReward> rewards)
    {
        ArgumentNullException.ThrowIfNull(rewards);
        Info = info;
        Rewards = rewards;
        _byType = new Dictionary<int, JumpUpReward>();
        foreach (var reward in rewards) _byType.TryAdd(reward.CharacterType, reward);
    }

    public JumpUpInfo? Info { get; }

    public IReadOnlyList<JumpUpReward> Rewards { get; }

    public JumpUpReward? RewardOf(int characterType) => _byType.GetValueOrDefault(characterType);
}
