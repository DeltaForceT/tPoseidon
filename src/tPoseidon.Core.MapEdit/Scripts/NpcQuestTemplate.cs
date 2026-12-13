namespace tPoseidon.Core.MapEdit.Scripts;

public sealed record NpcQuestTemplate(
    string Title,
    string QuestId,
    string OfferText,
    string ProgressText,
    string DoneText,
    string ThanksText,
    long RequiredItem,
    long RequiredCount,
    long RewardMoney,
    long RewardExp,
    long RewardItem,
    long RewardItemCount)
{
    public const long NotStarted = 0;
    public const long Started = 1;
    public const long Finished = 2;

    public static NpcQuestTemplate Default(string questId) => new(
        "Quest",
        questId,
        "I need your help. Will you do it?",
        "Have you not finished yet?",
        "Thank you again for your help.",
        "You did it! Here is your reward.",
        0,
        0,
        0,
        0,
        0,
        0);

    public MenuOptionBlock ToOption()
    {
        var state = (ConditionKind.QuestState, QuestId);
        NpcCondition At(long value) => new(state.Item1, state.Item2, "==", value);
        var reward = new List<NpcBlock>();
        if (RequiredItem > 0 && RequiredCount > 0) reward.Add(new TakeItemBlock(RequiredItem, RequiredCount));
        if (RewardMoney > 0) reward.Add(new GiveMoneyBlock(RewardMoney));
        if (RewardExp > 0) reward.Add(new GiveExpBlock(RewardExp));
        if (RewardItem > 0) reward.Add(new GiveItemBlock(RewardItem, Math.Max(1, RewardItemCount)));
        reward.Add(new SetQuestStateBlock(QuestId, Finished));
        reward.Add(new SayBlock(ThanksText));
        reward.Add(new CloseBlock());

        IReadOnlyList<NpcBlock> inProgress = RequiredItem > 0 && RequiredCount > 0
            ?
            [
                new IfBlock(
                    new NpcCondition(ConditionKind.ItemCount, RequiredItem.ToString(System.Globalization.CultureInfo.InvariantCulture), ">=", RequiredCount),
                    reward,
                    [new SayBlock(ProgressText), new CloseBlock()]),
            ]
            : reward;

        var body = new List<NpcBlock>
        {
            new IfBlock(
                At(Finished),
                [new SayBlock(DoneText), new CloseBlock()],
                [
                    new IfBlock(
                        At(Started),
                        inProgress,
                        [new SayBlock(OfferText), new SetQuestStateBlock(QuestId, Started), new CloseBlock()]),
                ]),
        };
        return new MenuOptionBlock(Title, null, body);
    }

    public static IReadOnlyList<NpcBlock> Add(IReadOnlyList<NpcBlock> body, MenuOptionBlock option)
    {
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(option);
        var blocks = body.ToList();
        var index = blocks.FindLastIndex(block => block is MenuBlock);
        if (index >= 0)
        {
            blocks[index] = new MenuBlock(((MenuBlock)blocks[index]).Options.Append(option).ToList());
            return blocks;
        }

        if (!blocks.Any(block => block is SayBlock)) blocks.Add(new SayBlock(NpcServices.DefaultGreeting));
        blocks.Add(new MenuBlock([option]));
        return blocks;
    }
}
