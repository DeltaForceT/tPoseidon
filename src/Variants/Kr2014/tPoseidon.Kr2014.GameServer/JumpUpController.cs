using tPoseidon.Core.Data;
using tPoseidon.Core.Game.JumpUp;
using tPoseidon.Core.Game.Quests;
using tPoseidon.Core.InterServer;
using tPoseidon.Core.LibConfig;

internal sealed class JumpUpController
{
    private readonly Func<JumpUpTables> _tables;
    private readonly IJumpUpMaster _master;
    private readonly Func<IQuestStore> _quests;
    private readonly Action<string> _log;

    public JumpUpController(Func<JumpUpTables> tables, IJumpUpMaster master, Func<IQuestStore> quests, Action<string> log)
    {
        _tables = tables ?? throw new ArgumentNullException(nameof(tables));
        _master = master ?? throw new ArgumentNullException(nameof(master));
        _quests = quests ?? throw new ArgumentNullException(nameof(quests));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public async Task<int> CheckAsync(Character character, int level, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(character);
        return await VerdictAsync(character, level, ct).ConfigureAwait(false) is { } verdict ? (int)verdict : NpcScript.Refused;
    }

    public async Task<int> JumpAsync(
        Character character,
        int level,
        int tmLevel,
        Func<int, CancellationToken, Task<bool>> raiseLevel,
        Func<int, CancellationToken, Task<bool>> raiseTm,
        Func<JumpUpInfo, JumpUpReward, Task<bool>> sendGift,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(character);
        ArgumentNullException.ThrowIfNull(raiseLevel);
        ArgumentNullException.ThrowIfNull(raiseTm);
        ArgumentNullException.ThrowIfNull(sendGift);
        var tables = _tables();
        if (tables.Info is not { } info) return NpcScript.Refused;
        if (await VerdictAsync(character, level, ct).ConfigureAwait(false) != JumpUpVerdict.Allowed) return NpcScript.Refused;
        if (!await _master.RecordAsync(character.CharacterId, new JumpUpRecordRequest(level, tmLevel), ct).ConfigureAwait(false))
        {
            _log($"[jump-up] record for 0x{character.CharacterId:X} refused by the Master");
            return NpcScript.Refused;
        }
        if (level < info.MaxLevel && !await raiseLevel(info.MaxLevel, ct).ConfigureAwait(false))
        {
            _log($"[jump-up] level {info.MaxLevel} not reached for 0x{character.CharacterId:X}");
            return NpcScript.Refused;
        }
        if (tmLevel < info.TmLevel && !await raiseTm(info.TmLevel, ct).ConfigureAwait(false))
        {
            _log($"[jump-up] TM level {info.TmLevel} not reached for 0x{character.CharacterId:X}");
            return NpcScript.Refused;
        }
        if (tables.RewardOf(tPoseidon.Core.Data.FriendRules.CharacterTypeOf(character)) is not { } reward)
        {
            _log($"[jump-up] no reward row for character type {tPoseidon.Core.Data.FriendRules.CharacterTypeOf(character)} of 0x{character.CharacterId:X}");
            return 1;
        }
        if (!await sendGift(info, reward).ConfigureAwait(false))
        {
            _log($"[jump-up] reward mail for 0x{character.CharacterId:X} not sent");
        }
        return 1;
    }

    private async Task<JumpUpVerdict?> VerdictAsync(Character character, int level, CancellationToken ct)
    {
        if (_tables().Info is not { } info) return null;
        if (await _master.StatusAsync(character.CharacterId, ct).ConfigureAwait(false) is not { } status)
        {
            _log($"[jump-up] status of 0x{character.CharacterId:X} not available from the Master");
            return null;
        }
        var questActive = _quests().GetActiveForCharacter(character.CharacterId).Any(quest => quest.QuestType is QuestTypes.Monster or QuestTypes.Party);
        return JumpUpRules.Check(info, level, status.HighestLevel, status.AlreadyJumped, questActive);
    }
}
