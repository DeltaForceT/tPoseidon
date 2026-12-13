using tPoseidon.Core.Common;
using tPoseidon.Core.Game.Items;
using tPoseidon.Core.Game.Monsters;
using tPoseidon.Core.Net.World;
using tPoseidon.Core.Data;
using tPoseidon.Core.Game.Quests;
using tPoseidon.Core.Game.Tutorial;
using tPoseidon.Core.LibConfig;

namespace tPoseidon.Core.Net.Dialogs;

public sealed partial class NpcScriptExecutor
{
    private int TutorialCounter => _player.TutorialStep?.Invoke() ?? TutorialCourse.FirstCounter;

    private IEnumerable<TutorialCourseEntry> CourseRowsOf(NpcTalkEntry talk) => _catalogs.TutorialCourses.Where(row =>
        row.TableName == TutorialCourseEntry.GlobalTable
            ? talk.TutorialId > 0 && row.Id == talk.TutorialId
            : talk.TutorialTable.Length > 0 && row.TableName == talk.TutorialTable);

    private IReadOnlyList<int> CourseIndexes() =>
        _talk is null ? Array.Empty<int>() : CourseRowsOf(_talk).Select(row => row.CourseIdx).Distinct().OrderBy(index => index).ToList();

    private async Task SetTutorialCounterAsync(int counter, CancellationToken ct)
    {
        if (_player.SetTutorialStep is { } set) await set(counter, ct).ConfigureAwait(false);
    }

    private NpcEntity? CourseNpc(int course)
    {
        if (_player.ZoneNpcs?.Invoke() is not { } npcs) return null;
        foreach (var npc in npcs)
        {
            if (npc.Source is not NpcTalkEntry talk) continue;
            if (CourseRowsOf(talk).Any(row => row.CourseIdx == course && (row.ZoneId == 0 || row.ZoneId == npc.MapId))) return npc;
        }
        return null;
    }

    private async Task SendCourseLocatorAsync(CancellationToken ct)
    {
        var npc = CourseNpc(TutorialCounter);
        await SendAsync(TutorialFrames.CourseLocator, npc is null ? TutorialFrames.LocatorNone() : TutorialFrames.Locator(npc.EntityId, (uint)npc.ChrType), ct).ConfigureAwait(false);
    }

    private async Task SendCourseNoticeAsync(uint kind, CancellationToken ct)
    {
        await SendCourseLocatorAsync(ct).ConfigureAwait(false);
        await SendAsync(TutorialFrames.CourseNotice, TutorialFrames.Notice(kind), ct).ConfigureAwait(false);
    }

    private async Task SendCourseTextAsync(CancellationToken ct)
    {
        var row = _catalogs.TutorialCourses.FirstOrDefault(entry => entry.TableName == TutorialCourseEntry.GlobalTable && entry.CourseIdx == TutorialCounter);
        if (row is null) return;
        await SendAsync(TutorialFrames.CourseText, TutorialFrames.Text(row.Comment), ct).ConfigureAwait(false);
    }

    private async Task CourseAdvancedAsync(CancellationToken ct)
    {
        var counter = TutorialCounter;
        if (counter >= TutorialCourse.Finished) return;
        if (CourseNpc(counter - 1) is { } previous)
        {
            await SendAsync(TutorialFrames.CourseLocatorClear, TutorialFrames.LocatorClear(previous.EntityId), ct).ConfigureAwait(false);
        }
        await SendCourseLocatorAsync(ct).ConfigureAwait(false);
        await SendAsync(TutorialFrames.CourseProgress, TutorialFrames.Progress(counter), ct).ConfigureAwait(false);
    }

    private Task<int> TutorialCourseCheckAsync() =>
        Task.FromResult(TutorialCourse.Check(TutorialCounter, CourseIndexes()));

    private async Task<int> TutorialCourseCompleteAsync(CancellationToken ct)
    {
        var (counter, finishes) = TutorialCourse.Advance(TutorialCounter);
        await SetTutorialCounterAsync(counter, ct).ConfigureAwait(false);
        if (finishes)
        {
            await SendCourseNoticeAsync(TutorialCourse.FinishedCelebration, ct).ConfigureAwait(false);
            return TutorialCourse.Done;
        }
        if (CourseIndexes().Count < 1) return TutorialCourse.NoCourses;
        await CourseAdvancedAsync(ct).ConfigureAwait(false);
        return TutorialCourse.Done;
    }

    private async Task<int> EndTutorialAsync(CancellationToken ct)
    {
        await SetTutorialCounterAsync(TutorialCourse.Finished, ct).ConfigureAwait(false);
        await SendCourseTextAsync(ct).ConfigureAwait(false);
        await SendCourseLocatorAsync(ct).ConfigureAwait(false);
        return TutorialCourse.Done;
    }

    private async Task<int> TutorialQuestCheckAsync(CancellationToken ct)
    {
        if (TutorialCounter >= TutorialCourse.Finished)
        {
            await SendCourseNoticeAsync(TutorialCourse.FinishedCelebration, ct).ConfigureAwait(false);
            return TutorialCourse.QuestBlocked;
        }
        if (CharacterId is not ulong characterId || QuestInSlot(0) is not int questId || QuestOf(questId, QuestTypes.Normal) is not { } quest) return NpcScript.Refused;
        if (_stores.Quests.FindActive(characterId, QuestTypes.TutorialNormal, questId, monsterId: 0) is not { } entry) return 1;
        if (QuestRules.MaxCountOf(quest) < entry.CompletionCount) return 4;
        return HoldsRequiredItems(characterId, quest, QuestTypes.TutorialNormal) ? 2 : 3;
    }

    private async Task<int> TutorialQuestAcceptAsync(IReadOnlyList<ushort> args, CancellationToken ct)
    {
        if (QuestInSlot(0) is not int questId || QuestOf(questId, QuestTypes.Normal) is not { } quest) return NpcScript.Refused;
        if (!QuestRules.IsLevelValid(quest, Level))
        {
            await SetTutorialCounterAsync(TutorialCourse.SkippedAccept(TutorialCounter), ct).ConfigureAwait(false);
            return 3;
        }
        return await QuestAcceptAsync(0, args, QuestTypes.TutorialNormal, oncePerDay: false, ct).ConfigureAwait(false);
    }

    private async Task<int> TutorialQuestCompleteAsync(IReadOnlyList<ushort> args, CancellationToken ct)
    {
        if (QuestInSlot(0) is not int questId || QuestOf(questId, QuestTypes.Normal) is not { } quest) return NpcScript.Refused;
        if (!QuestRules.IsLevelValid(quest, Level)) return 4;
        return await QuestCompleteAsync(0, args, QuestTypes.TutorialNormal, ct).ConfigureAwait(false);
    }

    private async Task TutorialQuestCompletedAsync(CancellationToken ct)
    {
        var counter = TutorialCounter + 1;
        await SetTutorialCounterAsync(counter, ct).ConfigureAwait(false);
        if (TutorialCourse.TextDue(CourseIndexes(), counter)) await SendCourseTextAsync(ct).ConfigureAwait(false);
        await CourseAdvancedAsync(ct).ConfigureAwait(false);
    }

    private async Task<int> TutorialMonsterQuestCheckAsync(IReadOnlyList<ushort> args, CancellationToken ct)
    {
        if (TutorialCounter >= TutorialCourse.Finished)
        {
            await SendCourseNoticeAsync(TutorialCourse.FinishedCelebration, ct).ConfigureAwait(false);
            return TutorialCourse.MonsterQuestFinished;
        }
        return await MonsterQuestCheckAsync(0, args, ct).ConfigureAwait(false);
    }

    private async Task<int> TutorialMonsterQuestCompleteAsync(IReadOnlyList<ushort> args, CancellationToken ct)
    {
        var result = await MonsterQuestCompleteAsync(0, args, ct).ConfigureAwait(false);
        if (result == NpcScript.Pending)
        {
            await SetTutorialCounterAsync(TutorialCounter + 1, ct).ConfigureAwait(false);
            await CourseAdvancedAsync(ct).ConfigureAwait(false);
        }
        return result;
    }

    private async Task<int> TutorialClearAsync(IReadOnlyList<ushort> args, CancellationToken ct)
    {
        if (TutorialCounter >= TutorialCourse.Finished)
        {
            await SendCourseNoticeAsync(TutorialCourse.FinishedCelebration, ct).ConfigureAwait(false);
            return TutorialCourse.ClearFinished;
        }
        if (CharacterId is not ulong characterId || _talk is null) return NpcScript.Refused;
        var counter = TutorialCounter;
        var course = CourseRowsOf(_talk).FirstOrDefault(row => row.CourseIdx == counter);
        if (course is null) return NpcScript.Refused;
        ItemParamEntry? reward = null;
        if (course.ItemId != 0)
        {
            reward = _catalogs.Items.GetById(course.ItemId);
            if (reward is null) return NpcScript.Refused;
            var bag = _stores.Items.GetForCharacterBySlotKind(characterId, SlotKind.Inventory);
            if (PickupRules.BagCapacity - _stores.Items.BagSlotsInUse(characterId) < 1 || reward.Weight + bag.Sum(item => WeightOf(item.ItemIndex) * item.WeightUnits) > _player.MaxWeight()) return 3;
        }
        if (Arg(args, 1) is not ushort message) return NpcScript.Refused;
        await SetTutorialCounterAsync(TutorialCourse.Finished, ct).ConfigureAwait(false);
        await SendCourseTextAsync(ct).ConfigureAwait(false);
        await SendCourseLocatorAsync(ct).ConfigureAwait(false);
        if (reward is not null)
        {
            var operations = GrantRewards(characterId, new[] { new RewardItem(course.ItemId, 1) });
            await SendAsync(Opcode.S2C_ITEM_ADDED, QuestResultFrames.ItemOperations(operations), ct).ConfigureAwait(false);
            await FlushTimedGrantsAsync(ct).ConfigureAwait(false);
        }
        await SendMessageAsync(message, 0, ct).ConfigureAwait(false);
        return NpcScript.Pending;
    }

    private async Task<int> TutorialTeleportAsync(IReadOnlyList<ushort> args, CancellationToken ct)
    {
        if (args.Count < 1 || TeleportRow is not { } row || TeleportRules.Check(row, Level, Money, args[0]) != TeleportRules.Allowed) return NpcScript.Refused;
        await SetTutorialCounterAsync(TutorialCourse.Finished, ct).ConfigureAwait(false);
        await SendAsync(TutorialFrames.TeleportBegin, Array.Empty<byte>(), ct).ConfigureAwait(false);
        return await TeleportStartAsync(args, showImage: false, tutorial: true, ct).ConfigureAwait(false);
    }
}
