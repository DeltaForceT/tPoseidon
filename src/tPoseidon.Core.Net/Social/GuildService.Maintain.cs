using tPoseidon.Core.Data;
using tPoseidon.Core.LibConfig;

namespace tPoseidon.Core.Net.Social;

public sealed partial class GuildService
{
    private readonly Dictionary<ulong, string> _renames = new();
    private readonly Dictionary<uint, ChangeMasterPending> _changeMasters = new();

    public GuildOutbox RenameCheck(ulong characterId, string password)
    {
        ArgumentNullException.ThrowIfNull(password);
        var outbox = new GuildOutbox();
        lock (_gate)
        {
            if (Session(characterId) is not { } member) return outbox;
            var detail = DetailOf(member);
            byte code;
            if (detail is null) code = GuildMaintainFrames.RenameCheckMissingGuild;
            else if (detail.Guild.GuildPw != password) code = GuildMaintainFrames.RenameCheckWrongPassword;
            else code = _rules.CheckRename(member.GuildCode) switch
            {
                GuildRules.Ok => GuildMaintainFrames.RenameCheckOk,
                GuildRules.RenameTooYoung => GuildMaintainFrames.RenameCheckTooYoung,
                _ => GuildMaintainFrames.RenameCheckTooRecent,
            };
            outbox.Add(new GuildMessage(characterId, GuildMaintainFrames.RenameCheckResult, GuildMaintainFrames.Code(code)));
        }
        return outbox;
    }

    public GuildOutbox RenameRequest(ulong characterId, string newName)
    {
        ArgumentNullException.ThrowIfNull(newName);
        var outbox = new GuildOutbox();
        lock (_gate)
        {
            if (Session(characterId) is not { } member) return outbox;
            var detail = DetailOf(member);
            if (detail is null) return RenameRefused(outbox, characterId, GuildMaintainFrames.RenameMissingGuild);
            if (string.Equals(detail.Guild.GuildName, newName, StringComparison.OrdinalIgnoreCase)) return RenameRefused(outbox, characterId, GuildMaintainFrames.RenameSameName);
            if (member.Rights != GuildFrames.MasterRights) return RenameRefused(outbox, characterId, GuildMaintainFrames.RenameNoPermission);
            if (detail.Guild.GuildPoint < GuildMaintainFrames.RenamePointCost) return RenameRefused(outbox, characterId, GuildMaintainFrames.RenameLowPoint);
            _renames[characterId] = Fit(newName, GuildMaintainFrames.RenameNameBytes);
            outbox.GameOrder(new GuildGameOrder(characterId, GuildMaintainFrames.OrderAskGelder, Array.Empty<byte>(), true));
        }
        return outbox;
    }

    public GuildOutbox RenameGelderUnavailable(ulong characterId)
    {
        var outbox = new GuildOutbox();
        lock (_gate)
        {
            _renames.Remove(characterId);
            return RenameRefused(outbox, characterId, GuildMaintainFrames.RenameFailed);
        }
    }

    public GuildOutbox RenameGelderReported(ulong characterId, uint gelder)
    {
        var outbox = new GuildOutbox();
        lock (_gate)
        {
            if (!_renames.Remove(characterId, out var newName) || Session(characterId) is not { } member) return outbox;
            var detail = DetailOf(member);
            if (detail is null || detail.Guild.GuildPoint < GuildMaintainFrames.RenamePointCost) return RenameRefused(outbox, characterId, GuildMaintainFrames.RenameLowPoint);
            if (gelder < GuildMaintainFrames.RenameGelderCost) return RenameRefused(outbox, characterId, GuildMaintainFrames.RenameLowGelder);
            var remainedGelder = gelder - GuildMaintainFrames.RenameGelderCost;
            var error = _rules.Rename(member.GuildCode, characterId, newName, detail.Guild.GuildPoint - GuildMaintainFrames.RenamePointCost, remainedGelder);
            if (error != GuildRules.Ok)
            {
                return RenameRefused(outbox, characterId, error switch
                {
                    GuildRules.RenameNameTaken => GuildMaintainFrames.RenameNameTaken,
                    GuildRules.RenameTooYoung => GuildMaintainFrames.RenameTooYoung,
                    GuildRules.RenameTooRecent => GuildMaintainFrames.RenameTooRecent,
                    _ => GuildMaintainFrames.RenameFailed,
                });
            }
            _rules.AppendLog(member.GuildCode, GuildRules.NameChangedLog, LogMessage(GuildHistoryFormats.NameChangedType, newName));
            var announcement = GuildMaintainFrames.RenamedFor(newName, _text);
            foreach (var recipient in OnlineMembers(member.GuildCode).ToArray())
            {
                Refresh(recipient);
                outbox.Add(new GuildMessage(recipient.CharacterId, GuildMaintainFrames.RenameResult, announcement));
                outbox.Order(new GuildNameOrder(recipient.CharacterId, recipient.GuildName, recipient.Nick, recipient.Emblem));
            }
            outbox.GameOrder(new GuildGameOrder(characterId, GuildMaintainFrames.OrderSetGelder, GuildMaintainFrames.GelderOrder((uint)remainedGelder), false));
        }
        return outbox;
    }

    public GuildOutbox ExecutiveList(ulong characterId, string password)
    {
        ArgumentNullException.ThrowIfNull(password);
        var outbox = new GuildOutbox();
        lock (_gate)
        {
            if (Session(characterId) is not { } member) return outbox;
            var detail = DetailOf(member);
            byte code;
            if (detail is null) code = GuildMaintainFrames.ExecutiveMissingGuild;
            else if (detail.Guild.GuildPw != password) code = GuildMaintainFrames.ExecutiveWrongPassword;
            else if (detail.Guild.GuildPoint < GuildMaintainFrames.MinimumPoint) code = GuildMaintainFrames.ExecutiveLowPoint;
            else if (_rules.CheckChief(member.GuildCode) != GuildRules.Ok) code = GuildMaintainFrames.ExecutiveCheckFailed;
            else
            {
                foreach (var message in MemberList(characterId, ExecutiveListMode)) outbox.Add(message);
                return outbox;
            }
            outbox.Add(new GuildMessage(characterId, GuildMaintainFrames.ExecutiveListResult, GuildMaintainFrames.Code(code)));
        }
        return outbox;
    }

    public GuildOutbox ChangeMasterRequest(ulong characterId, ulong targetId, Func<ulong, FriendZoneInfo?> zoneOf)
    {
        ArgumentNullException.ThrowIfNull(zoneOf);
        var outbox = new GuildOutbox();
        lock (_gate)
        {
            if (Session(characterId) is not { } member) return outbox;
            if (DetailOf(member) is null) return MasterResult(outbox, characterId, GuildMaintainFrames.MasterMissingGuild);
            if (!_online.TryGetValue(targetId, out var target) || !target.SessionOpen) return MasterResult(outbox, characterId, GuildMaintainFrames.MasterTargetMissing);
            if (target.State != GuildRules.Joined || target.GuildCode != member.GuildCode) return MasterResult(outbox, characterId, GuildMaintainFrames.MasterTargetOtherGuild);
            if (!InChangeMasterZone(zoneOf(characterId)) || !InChangeMasterZone(zoneOf(targetId))) return MasterResult(outbox, characterId, GuildMaintainFrames.MasterPositionRefused);
            _changeMasters[member.GuildCode] = new ChangeMasterPending(characterId, targetId);
            outbox.Add(new GuildMessage(targetId, GuildMaintainFrames.ChangeMasterAsk, GuildMaintainFrames.AskFor(member.Name, member.GuildName, _text)));
            return MasterResult(outbox, characterId, GuildMaintainFrames.MasterRequested);
        }
    }

    public GuildOutbox ChangeMasterCancel(ulong characterId)
    {
        var outbox = new GuildOutbox();
        lock (_gate)
        {
            if (Session(characterId) is not { } member) return outbox;
            if (DetailOf(member) is null) return MasterResult(outbox, characterId, GuildMaintainFrames.MasterCancelMissingGuild);
            if (!_changeMasters.TryGetValue(member.GuildCode, out var pending) || pending.Executing) return MasterResult(outbox, characterId, GuildMaintainFrames.MasterNothingPending);
            _changeMasters.Remove(member.GuildCode);
            if (_online.ContainsKey(pending.Target)) outbox.Add(new GuildMessage(pending.Target, GuildMaintainFrames.ChangeMasterCancelled, GuildMaintainFrames.Code(GuildMaintainFrames.CancelledForTarget)));
            outbox.Add(new GuildMessage(characterId, GuildMaintainFrames.ChangeMasterCancelled, GuildMaintainFrames.Code(GuildMaintainFrames.CancelledForRequester)));
        }
        return outbox;
    }

    public GuildOutbox ChangeMasterAnswer(ulong characterId, bool accepted)
    {
        var outbox = new GuildOutbox();
        var answer = accepted ? (byte)1 : (byte)0;
        lock (_gate)
        {
            if (Session(characterId) is not { } member) return outbox;
            if (DetailOf(member) is not { } detail) return Answered(outbox, characterId, answer, GuildMaintainFrames.AnswerMissingGuildCode);
            if (!_changeMasters.TryGetValue(member.GuildCode, out var pending) || pending.Executing) return Answered(outbox, characterId, answer, GuildMaintainFrames.AnswerLowPointCode);
            var requester = pending.Requester;
            if (!accepted)
            {
                _changeMasters.Remove(member.GuildCode);
                if (_online.ContainsKey(requester)) Answered(outbox, requester, answer, GuildMaintainFrames.AnswerDeclinedCode);
                return Answered(outbox, characterId, answer, 0);
            }
            var point = detail.Guild.GuildPoint;
            if (point < GuildMaintainFrames.MinimumPoint)
            {
                if (_online.ContainsKey(requester)) Answered(outbox, requester, answer, GuildMaintainFrames.AnswerLowPointCode);
                return Answered(outbox, characterId, answer, GuildMaintainFrames.AnswerLowPointCode);
            }
            _changeMasters[member.GuildCode] = pending with { Executing = true };
            Answered(outbox, characterId, answer, 0);
            var error = _rules.ChangeChief(member.GuildCode, pending.Target, point - GuildMaintainFrames.ChangeMasterCost(point));
            if (error != GuildRules.Ok)
            {
                var failure = GuildMaintainFrames.DoneFailed(DoneCode(error));
                if (_online.ContainsKey(requester)) outbox.Add(new GuildMessage(requester, GuildMaintainFrames.ChangeMasterDone, failure));
                outbox.Add(new GuildMessage(characterId, GuildMaintainFrames.ChangeMasterDone, failure));
                return outbox;
            }
            _changeMasters.Remove(member.GuildCode);
            _rules.AppendLog(member.GuildCode, GuildRules.ChiefChangedLog, LogMessage(GuildHistoryFormats.ChiefChangedType, member.Name));
            var after = _rules.Detail(member.GuildCode);
            var done = GuildMaintainFrames.DoneFor(requester, characterId, member.Name, (after?.Guild.GuildPoint ?? point) - point, _text);
            foreach (var recipient in OnlineMembers(member.GuildCode).ToArray())
            {
                Refresh(recipient);
                outbox.Add(new GuildMessage(recipient.CharacterId, GuildMaintainFrames.ChangeMasterDone, done));
            }
        }
        return outbox;
    }

    private const uint ExecutiveListMode = 2;

    private static bool InChangeMasterZone(FriendZoneInfo? zone) =>
        zone is { InTransit: false } settled && settled.First == GuildMaintainFrames.ChangeMasterZone;

    private static byte DoneCode(int error) => error is >= 101 and <= 105 ? (byte)(error - 100) : GuildMaintainFrames.DoneUnknown;

    private string LogMessage(int type, string argument)
    {
        var message = _history.Format(type, argument);
        return message.Length > GuildRules.LogMessageBytes ? message[..GuildRules.LogMessageBytes] : message;
    }

    private static GuildOutbox RenameRefused(GuildOutbox outbox, ulong characterId, byte code)
    {
        outbox.Add(new GuildMessage(characterId, GuildMaintainFrames.RenameResult, GuildMaintainFrames.Code(code)));
        return outbox;
    }

    private static GuildOutbox MasterResult(GuildOutbox outbox, ulong characterId, byte code)
    {
        outbox.Add(new GuildMessage(characterId, GuildMaintainFrames.ChangeMasterResult, GuildMaintainFrames.Code(code)));
        return outbox;
    }

    private static GuildOutbox Answered(GuildOutbox outbox, ulong to, byte answer, byte code)
    {
        outbox.Add(new GuildMessage(to, GuildMaintainFrames.ChangeMasterAnswered, GuildMaintainFrames.Pair(answer, code)));
        return outbox;
    }

    private sealed record ChangeMasterPending(ulong Requester, ulong Target, bool Executing = false);
}
