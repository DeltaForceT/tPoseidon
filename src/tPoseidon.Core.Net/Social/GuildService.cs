using System.Text;
using tPoseidon.Core.Data;
using tPoseidon.Core.LibConfig;

namespace tPoseidon.Core.Net.Social;

public sealed record GuildMessage(ulong To, ushort Opcode, byte[] Payload);

public enum GuildSmsOutcome
{
    Dropped,
    OwnGuild,
    UnknownGuild,
    Deliver,
}

public enum GuildMemoOutcome
{
    Dropped,
    NoGuild,
    Deliver,
}

public sealed record GuildMemoPlan(GuildMemoOutcome Outcome, string SenderName);

public sealed record GuildMemberSmsPlan(string SenderName, IReadOnlyList<ulong> Targets, bool PointAdded);

public sealed record GuildSmsPlan(GuildSmsOutcome Outcome, ulong MasterCharacterId, string SenderName);

public enum GuildMasterSmsOutcome
{
    Dropped,
    InvalidGuild,
    InvalidMaster,
    Deliver,
}

public sealed record GuildMasterSmsPlan(GuildMasterSmsOutcome Outcome, string SenderName, IReadOnlyList<ulong> Targets);

public sealed record GuildNameOrder(ulong CharacterId, string GuildName, string Alias, GuildEmblem Emblem);

public sealed record GuildOfflineNotice(ulong OwnerCharacterId, ulong SenderCharacterId, byte Kind, string Content);

public sealed record GuildGameOrder(ulong CharacterId, ushort OrderType, byte[] Data, bool Required);

public sealed class GuildOutbox : IReadOnlyList<GuildMessage>
{
    private readonly List<GuildMessage> _messages = new();
    private readonly List<GuildNameOrder> _orders = new();
    private readonly List<GuildGameOrder> _gameOrders = new();
    private readonly List<GuildOfflineNotice> _notices = new();

    public IReadOnlyList<GuildNameOrder> Orders => _orders;

    public IReadOnlyList<GuildOfflineNotice> Notices => _notices;

    public void Notice(GuildOfflineNotice notice) => _notices.Add(notice);

    public IReadOnlyList<GuildGameOrder> GameOrders => _gameOrders;

    public void GameOrder(GuildGameOrder order) => _gameOrders.Add(order);

    public int Count => _messages.Count;

    public GuildMessage this[int index] => _messages[index];

    public void Add(GuildMessage message) => _messages.Add(message);

    public void Order(GuildNameOrder order) => _orders.Add(order);

    public IEnumerator<GuildMessage> GetEnumerator() => _messages.GetEnumerator();

    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
}

public sealed partial class GuildService
{
    private readonly object _gate = new();
    private readonly Dictionary<ulong, Member> _online = new();
    private readonly IGuildRulesStore _rules;
    private readonly IGuildShopStore _shop;
    private readonly GuildShopTables _goods;
    private readonly Encoding _text;
    private readonly TimeProvider _time;
    private readonly Func<ulong, ulong, uint?> _emblemIcon;
    private readonly GuildLevelTable _levels;
    private readonly GuildHistoryFormats _history;

    public GuildService(IGuildRulesStore rules, IGuildShopStore shop, GuildShopTables goods, Encoding text, TimeProvider time, Func<ulong, ulong, uint?> emblemIcon, GuildLevelTable? levels = null, GuildHistoryFormats? history = null)
    {
        _history = history ?? GuildHistoryFormats.Empty;
        _levels = levels ?? GuildLevelTable.Empty;
        _emblemIcon = emblemIcon ?? throw new ArgumentNullException(nameof(emblemIcon));
        _rules = rules ?? throw new ArgumentNullException(nameof(rules));
        _shop = shop ?? throw new ArgumentNullException(nameof(shop));
        _goods = goods ?? throw new ArgumentNullException(nameof(goods));
        _text = text ?? throw new ArgumentNullException(nameof(text));
        _time = time ?? throw new ArgumentNullException(nameof(time));
    }

    public GuildOutbox Login(ulong characterId, string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var outbox = new GuildOutbox();
        lock (_gate)
        {
            var member = new Member(characterId, name);
            _online[characterId] = member;
            Refresh(member);
            if (member.State == GuildRules.Joined)
            {
                outbox.Order(new GuildNameOrder(characterId, member.GuildName, member.Nick, member.Emblem));
                AnnounceLogin(outbox, member);
            }
        }
        return outbox;
    }

    private void AnnounceLogin(GuildOutbox outbox, Member member)
    {
        var notice = GuildFrames.MemberLoginFor(member.Name, _text);
        foreach (var recipient in OnlineMembers(member.GuildCode)) outbox.Add(new GuildMessage(recipient.CharacterId, GuildFrames.MemberLogin, notice));
    }

    public GuildOutbox MemberRenamed(ulong characterId, string newName)
    {
        ArgumentNullException.ThrowIfNull(newName);
        var outbox = new GuildOutbox();
        lock (_gate)
        {
            if (!_online.TryGetValue(characterId, out var member)) return outbox;
            member.Name = newName;
            if (member.State != GuildRules.Joined || _rules.Detail(member.GuildCode) is not { } detail) return outbox;
            var notice = GuildFrames.MemberRenamedFor(characterId, detail.Guild.MasterCharacterId == characterId, newName, _text);
            foreach (var recipient in OnlineMembers(member.GuildCode)) outbox.Add(new GuildMessage(recipient.CharacterId, GuildFrames.MemberRenamed, notice));
        }
        return outbox;
    }

    public GuildOutbox Logout(ulong characterId)
    {
        var outbox = new GuildOutbox();
        lock (_gate)
        {
            if (!_online.Remove(characterId, out var member) || member.State != GuildRules.Joined) return outbox;
            var notice = GuildFrames.MemberLogoutFor(member.Name, _text);
            foreach (var recipient in OnlineMembers(member.GuildCode)) outbox.Add(new GuildMessage(recipient.CharacterId, GuildFrames.MemberLogout, notice));
            if (!_changeMasters.TryGetValue(member.GuildCode, out var pending)) return outbox;
            if (pending.Requester == characterId && _online.ContainsKey(pending.Target))
            {
                outbox.Add(new GuildMessage(pending.Target, GuildMaintainFrames.ChangeMasterCancelled, GuildMaintainFrames.Code(GuildMaintainFrames.CancelledRequesterLeft)));
            }
            else if (pending.Target == characterId && _online.ContainsKey(pending.Requester))
            {
                outbox.Add(new GuildMessage(pending.Requester, GuildMaintainFrames.ChangeMasterCancelled, GuildMaintainFrames.Code(GuildMaintainFrames.CancelledTargetLeft)));
            }
        }
        return outbox;
    }

    public GuildOutbox OpenSession(ulong characterId)
    {
        lock (_gate)
        {
            if (_online.TryGetValue(characterId, out var member)) member.SessionOpen = true;
        }
        return new GuildOutbox();
    }

    public GuildOutbox ZoneEntered(ulong characterId)
    {
        var outbox = new GuildOutbox();
        lock (_gate)
        {
            if (_online.TryGetValue(characterId, out var member) && member.State == GuildRules.Joined)
            {
                outbox.Order(new GuildNameOrder(characterId, member.GuildName, member.Nick, member.Emblem));
            }
        }
        return outbox;
    }

    public GuildGameEntrant? GameEntrant(ulong characterId, ushort level)
    {
        lock (_gate)
        {
            return _online.TryGetValue(characterId, out var member) && member.State == GuildRules.Joined
                ? new GuildGameEntrant(member.CharacterId, member.Name, level, member.GuildCode, member.GuildName, member.Rights, GradeIndexOf(member.GradeCode))
                : null;
        }
    }

    public GuildOutbox OwnInfo(ulong characterId, ulong requestedCharacterId)
    {
        var outbox = new GuildOutbox();
        lock (_gate)
        {
            if (Session(characterId) is not { } member) return outbox;
            if (requestedCharacterId != characterId)
            {
                outbox.Add(new GuildMessage(characterId, GuildFrames.OwnInfoResult, GuildFrames.OwnInfoFailed(GuildFrames.OwnInfoNotMyCharacter)));
                return outbox;
            }
            if (member.State == GuildRules.Joined) _rules.AddMemberLoginPoint(characterId);
            SendOwnState(outbox, member, Refresh(member));
        }
        return outbox;
    }

    public GuildOutbox Create(ulong characterId, string guildName, string intro)
    {
        ArgumentNullException.ThrowIfNull(guildName);
        ArgumentNullException.ThrowIfNull(intro);
        var outbox = new GuildOutbox();
        lock (_gate)
        {
            if (Session(characterId) is not { } member) return outbox;
            if (member.State == GuildRules.Joined)
            {
                outbox.Add(CreateRefusal(characterId, GuildFrames.CreateAlreadyMember, null));
                return outbox;
            }
            if (member.State == GuildRules.Applying)
            {
                outbox.Add(CreateRefusal(characterId, GuildFrames.CreateCandidate, null));
                return outbox;
            }
            var created = _rules.Create(characterId, guildName, intro);
            if (!created.Succeeded)
            {
                outbox.Add(CreateRefusal(characterId, CreateCode(created.Error), created.Penalty));
                return outbox;
            }
            if (Refresh(member) is not { } detail)
            {
                outbox.Add(CreateRefusal(characterId, GuildFrames.CreateError, null));
                return outbox;
            }
            outbox.Add(new GuildMessage(characterId, GuildFrames.Created,
                GuildFrames.CreatedFor(BlockOf(member, detail), GradeIndexOf(member.GradeCode), member.Rights, _text)));
            SendOwnState(outbox, member, detail);
            outbox.Order(new GuildNameOrder(characterId, member.GuildName, member.Nick, member.Emblem));
            AnnounceLogin(outbox, member);
        }
        return outbox;
    }

    public GuildOutbox Apply(ulong characterId, uint guildCode)
    {
        var outbox = new GuildOutbox();
        lock (_gate)
        {
            if (Session(characterId) is not { } member) return outbox;
            var applied = _rules.Apply(characterId, guildCode);
            if (!applied.Succeeded)
            {
                var (type, date) = PenaltyOf(applied.Penalty);
                outbox.Add(new GuildMessage(characterId, GuildFrames.ApplyResult,
                    GuildFrames.ApplyResultFor(ApplyCode(applied.Error), false, type, date, _text)));
                return outbox;
            }
            member.State = GuildRules.Applying;
            var answerers = OnlineMembers(guildCode).Where(m => (m.Rights & GuildFrames.RightVolunteers) != 0).ToArray();
            var masterOnline = _rules.Detail(guildCode) is { } target && _online.ContainsKey(target.Guild.MasterCharacterId);
            outbox.Add(new GuildMessage(characterId, GuildFrames.ApplyResult,
                GuildFrames.ApplyResultFor(GuildFrames.Ok, masterOnline, 0, string.Empty, _text)));
            foreach (var answerer in answerers)
            {
                outbox.Add(new GuildMessage(answerer.CharacterId, GuildFrames.NewVolunteer, GuildFrames.NewVolunteerNotice(characterId)));
            }
        }
        return outbox;
    }

    public GuildOutbox CancelApplication(ulong characterId)
    {
        var outbox = new GuildOutbox();
        lock (_gate)
        {
            if (Session(characterId) is not { } member) return outbox;
            byte code;
            if (member.State == GuildRules.Joined)
            {
                code = GuildFrames.CancelAlreadyMember;
            }
            else if (member.State != GuildRules.Applying)
            {
                code = GuildFrames.CancelNotApplying;
            }
            else
            {
                var error = _rules.CancelApplication(characterId);
                code = error switch
                {
                    GuildRules.Ok => GuildFrames.Ok,
                    101 => GuildFrames.CancelNotApplying,
                    102 => GuildFrames.CancelAlreadyMember,
                    _ => GuildFrames.CancelError,
                };
                if (code is GuildFrames.Ok or GuildFrames.CancelNotApplying) member.ClearGuild();
            }
            outbox.Add(new GuildMessage(characterId, GuildFrames.CancelApplyResult, GuildFrames.CancelApplyResultFor(code)));
        }
        return outbox;
    }

    public GuildOutbox Leave(ulong characterId)
    {
        var outbox = new GuildOutbox();
        lock (_gate)
        {
            if (Session(characterId) is not { } member) return outbox;
            if (member.State != GuildRules.Joined || _rules.Detail(member.GuildCode) is not { } detail)
            {
                outbox.Add(new GuildMessage(characterId, GuildFrames.LeaveResult, GuildFrames.LeaveRefused(GuildFrames.LeaveInvalidGuild)));
                return outbox;
            }
            var guildCode = member.GuildCode;
            var error = _rules.Leave(characterId, guildCode);
            if (error != GuildRules.Ok)
            {
                var reason = error switch
                {
                    101 => GuildFrames.LeaveInvalidGuild,
                    102 => GuildFrames.LeaveMaster,
                    _ => GuildFrames.LeaveNotInGuild,
                };
                outbox.Add(new GuildMessage(characterId, GuildFrames.LeaveResult, GuildFrames.LeaveRefused(reason)));
                return outbox;
            }
            var left = GuildFrames.LeaveResultFor(characterId, member.Name, _text);
            foreach (var recipient in OnlineMembers(guildCode)) outbox.Add(new GuildMessage(recipient.CharacterId, GuildFrames.LeaveResult, left));
            ClearMembership(outbox, member);
            if (!_online.ContainsKey(detail.Guild.MasterCharacterId))
            {
                outbox.Notice(new GuildOfflineNotice(detail.Guild.MasterCharacterId, characterId, FriendRules.GuildNoticeKind,
                    string.Concat(GuildRules.LeaveNoticePrefix, member.Name)));
            }
        }
        return outbox;
    }

    public GuildOutbox MemberList(ulong characterId, uint mode)
    {
        var outbox = new GuildOutbox();
        lock (_gate)
        {
            if (Session(characterId) is not { } member) return outbox;
            var listed = member.State == GuildRules.Joined ? _rules.Detail(member.GuildCode) : null;
            if (listed is null)
            {
                outbox.Add(new GuildMessage(characterId, GuildFrames.MemberListResult, GuildFrames.MemberListRefused(mode)));
                return outbox;
            }
            var gradeNames = GradeNamesOf(listed);
            var rows = _rules.Members(member.GuildCode).Select(entry => new GuildMemberRow(
                entry.CharacterId,
                GradeIndexOf(entry.GradeCode),
                (byte)entry.Job,
                (ushort)entry.Level,
                entry.MemberPoint,
                Local(entry.JoinedAt),
                entry.CharName,
                _online.ContainsKey(entry.CharacterId) ? null : Local(entry.LastLoginAt),
                entry.MemberNick,
                gradeNames[GradeIndexOf(entry.GradeCode)],
                (ushort)entry.MemberRight)).ToArray();
            outbox.Add(new GuildMessage(characterId, GuildFrames.MemberListResult, GuildFrames.MemberListFor(rows, mode, _text)));
        }
        return outbox;
    }

    public GuildOutbox VolunteerList(ulong characterId)
    {
        var outbox = new GuildOutbox();
        lock (_gate)
        {
            if (Session(characterId) is not { } member) return outbox;
            if (member.State != GuildRules.Joined || (member.Rights & GuildFrames.RightVolunteers) == 0)
            {
                outbox.Add(new GuildMessage(characterId, GuildFrames.VolunteerListResult, GuildFrames.VolunteerListRefused(GuildFrames.VolunteerNoPermission)));
                return outbox;
            }
            var rows = _rules.Applicants(member.GuildCode).Take(byte.MaxValue)
                .Select(a => new GuildVolunteerRow(a.CharacterId, (ushort)a.Level, a.CharName, (uint)a.Job, Local(a.AppliedAt)))
                .ToArray();
            outbox.Add(new GuildMessage(characterId, GuildFrames.VolunteerListResult, GuildFrames.VolunteerListFor(rows, _text)));
        }
        return outbox;
    }

    public GuildOutbox AnswerApply(ulong characterId, ulong applicantId, uint answer)
    {
        var outbox = new GuildOutbox();
        lock (_gate)
        {
            if (Session(characterId) is not { } member) return outbox;
            var detail = member.State == GuildRules.Joined ? _rules.Detail(member.GuildCode) : null;
            uint? refusal = detail is null
                ? GuildFrames.AnswerInvalidGuild
                : (member.Rights & GuildFrames.RightVolunteers) == 0
                    ? GuildFrames.AnswerNoRight
                    : answer == GuildFrames.AnswerAccept && detail.Guild.GuildMembers > GuildFrames.MostMembersToAccept
                        ? GuildFrames.AnswerMemberFull
                        : null;
            if (refusal is { } early)
            {
                outbox.Add(new GuildMessage(characterId, GuildFrames.AnswerApplyResult, GuildFrames.AnswerApplyResultFor(early, true, applicantId, answer)));
                return outbox;
            }
            var guild = detail!.Guild;
            var approve = answer == GuildFrames.AnswerAccept;
            var permitted = _rules.Permit(applicantId, member.GuildCode, approve ? GuildRules.Approve : GuildRules.Reject);
            if (!permitted.Succeeded)
            {
                outbox.Add(new GuildMessage(characterId, GuildFrames.AnswerApplyResult,
                    GuildFrames.AnswerApplyResultFor(AnswerCode(permitted.Error), true, applicantId, answer)));
                return outbox;
            }
            outbox.Add(new GuildMessage(characterId, GuildFrames.AnswerApplyResult, GuildFrames.AnswerApplyResultFor(GuildFrames.Ok, false, applicantId, answer)));
            var existing = approve ? OnlineMembers(member.GuildCode).ToArray() : Array.Empty<Member>();
            if (_online.TryGetValue(applicantId, out var applicant))
            {
                outbox.Add(new GuildMessage(applicantId, GuildFrames.MasterAnswered,
                    GuildFrames.MasterAnsweredFor(guild.GuildName, approve ? GuildFrames.MasterAnswerOk : GuildFrames.MasterAnswerCancel, _text)));
                if (approve)
                {
                    SendOwnState(outbox, applicant, Refresh(applicant));
                    if (applicant.State == GuildRules.Joined) outbox.Order(new GuildNameOrder(applicantId, applicant.GuildName, applicant.Nick, applicant.Emblem));
                }
                else
                {
                    applicant.ClearGuild();
                }
            }
            if (approve && permitted.Value is { } joined)
            {
                var today = GuildFrames.ShortDate(Local(_time.GetUtcNow()));
                var notice = GuildFrames.MemberJoinedFor(applicantId, joined.CharName, (ushort)joined.Level, (byte)joined.Job, today, today, _text);
                foreach (var recipient in existing) outbox.Add(new GuildMessage(recipient.CharacterId, GuildFrames.MemberJoined, notice));
                if (_online.TryGetValue(applicantId, out var online) && online.State == GuildRules.Joined) AnnounceLogin(outbox, online);
                RefreshStates(outbox, existing);
            }
        }
        return outbox;
    }

    public GuildOutbox ForceOut(ulong characterId, IReadOnlyList<byte[]> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var outbox = new GuildOutbox();
        lock (_gate)
        {
            if (Session(characterId) is not { } member) return outbox;
            if (member.State != GuildRules.Joined || _rules.Detail(member.GuildCode) is null)
            {
                outbox.Add(new GuildMessage(characterId, GuildFrames.ForceOutResult,
                    GuildFrames.ForceOutResultFor(GuildFrames.ForceOutInvalidGuild, Array.Empty<(byte[], uint)>())));
                return outbox;
            }
            if ((member.Rights & GuildFrames.RightEditMembers) == 0)
            {
                outbox.Add(new GuildMessage(characterId, GuildFrames.ForceOutResult,
                    GuildFrames.ForceOutResultFor(GuildFrames.ForceOutNoPermission, Array.Empty<(byte[], uint)>())));
                return outbox;
            }
            var guildCode = member.GuildCode;
            var recipients = OnlineMembers(guildCode).ToArray();
            var results = new List<(byte[] Entry, uint Status)>(entries.Count);
            var removed = new List<ulong>();
            foreach (var entry in entries)
            {
                var target = GuildFrames.ForceOutTarget(entry);
                var kicked = _rules.Kick(target, guildCode).Succeeded;
                results.Add((entry, kicked ? GuildFrames.ForceOutRemoved : GuildFrames.ForceOutSkipped));
                if (kicked) removed.Add(target);
            }
            if (removed.Count == 0) return outbox;
            var answer = GuildFrames.ForceOutResultFor(GuildFrames.Ok, results, characterId, guildCode);
            foreach (var recipient in recipients) outbox.Add(new GuildMessage(recipient.CharacterId, GuildFrames.ForceOutResult, answer));
            foreach (var target in removed)
            {
                if (_online.TryGetValue(target, out var victim)) ClearMembership(outbox, victim);
            }
        }
        return outbox;
    }

    public GuildOutbox AddNotice(ulong characterId, string content)
    {
        ArgumentNullException.ThrowIfNull(content);
        var outbox = new GuildOutbox();
        lock (_gate)
        {
            if (Session(characterId) is not { } member) return outbox;
            if (member.State != GuildRules.Joined || _rules.Detail(member.GuildCode) is null)
            {
                outbox.Add(new GuildMessage(characterId, GuildFrames.NoticeAdded, GuildFrames.NoticeAddRefused(GuildFrames.NoticeFailed)));
                return outbox;
            }
            if ((member.Rights & GuildFrames.RightNotices) == 0)
            {
                outbox.Add(new GuildMessage(characterId, GuildFrames.NoticeAdded, GuildFrames.NoticeAddRefused(GuildFrames.AddNoticeNoRight)));
                return outbox;
            }
            var added = _rules.AddNotice(characterId, member.GuildCode, content);
            if (!added.Succeeded || added.Value is not { } notice)
            {
                outbox.Add(new GuildMessage(characterId, GuildFrames.NoticeAdded, GuildFrames.NoticeAddRefused(GuildFrames.NoticeFailed)));
                return outbox;
            }
            var payload = GuildFrames.NoticeAddedFor(NoticeRowOf(notice), _text);
            foreach (var recipient in OnlineMembers(member.GuildCode)) outbox.Add(new GuildMessage(recipient.CharacterId, GuildFrames.NoticeAdded, payload));
        }
        return outbox;
    }

    public GuildOutbox DeleteNotice(ulong characterId, uint noticeCode)
    {
        var outbox = new GuildOutbox();
        lock (_gate)
        {
            if (Session(characterId) is not { } member) return outbox;
            var detail = member.State == GuildRules.Joined ? _rules.Detail(member.GuildCode) : null;
            if (detail is null)
            {
                outbox.Add(new GuildMessage(characterId, GuildFrames.NoticeDeleted, GuildFrames.NoticeDeleteRefused(GuildFrames.NoticeFailed)));
                return outbox;
            }
            if ((member.Rights & GuildFrames.RightNotices) == 0)
            {
                outbox.Add(new GuildMessage(characterId, GuildFrames.NoticeDeleted, GuildFrames.NoticeDeleteRefused(GuildFrames.DeleteNoticeNoRight)));
                return outbox;
            }
            if (!detail.Notices.Any(n => n.NoticeCode == noticeCode))
            {
                outbox.Add(new GuildMessage(characterId, GuildFrames.NoticeDeleted, GuildFrames.NoticeDeleteRefused(GuildFrames.NoticeUnknownCode)));
                return outbox;
            }
            if (_rules.DeleteNotice(member.GuildCode, noticeCode) != GuildRules.Ok)
            {
                outbox.Add(new GuildMessage(characterId, GuildFrames.NoticeDeleted, GuildFrames.NoticeDeleteRefused(GuildFrames.NoticeFailed)));
                return outbox;
            }
            var payload = GuildFrames.NoticeDeletedFor(noticeCode);
            foreach (var recipient in OnlineMembers(member.GuildCode)) outbox.Add(new GuildMessage(recipient.CharacterId, GuildFrames.NoticeDeleted, payload));
        }
        return outbox;
    }

    public GuildOutbox Chat(ulong characterId, string message)
    {
        var outbox = new GuildOutbox();
        lock (_gate)
        {
            if (Session(characterId) is not { State: GuildRules.Joined } member) return outbox;
            var line = GuildFrames.ChatLineFor(member.Name, message, _text);
            foreach (var recipient in OnlineMembers(member.GuildCode))
            {
                outbox.Add(new GuildMessage(recipient.CharacterId, GuildFrames.ChatLine, line));
            }
        }
        return outbox;
    }

    public GuildOutbox ShopBuy(ulong characterId, uint goodsIndex)
    {
        var outbox = new GuildOutbox();
        lock (_gate)
        {
            if (Session(characterId) is not { State: GuildRules.Joined } member) return outbox;
            if (!GuildShopRules.MayBuy(member.Rights)) return ShopRefused(outbox, characterId, GuildShopErrors.NotAuthority);
            if (goodsIndex > int.MaxValue
                || !_goods.Goods.TryGetValue((int)goodsIndex, out var good)
                || GuildShopRules.TypeOf(good.Type) is not { } type)
            {
                return ShopRefused(outbox, characterId, GuildShopErrors.NotFoundGoods);
            }
            var receipt = _shop.Purchase(new GuildShopOrder(member.GuildCode, member.Name, good.Index, type, good.Price));
            if (receipt.Error != GuildShopErrors.None) return ShopRefused(outbox, characterId, receipt.Error);
            var detail = type is GuildShopGoodsType.Depot or GuildShopGoodsType.DepotExpansion ? _rules.Detail(member.GuildCode) : null;
            var emblem = type is GuildShopGoodsType.Emblem or GuildShopGoodsType.EmblemPackage ? _shop.EmblemOf(member.GuildCode) : null;
            foreach (var recipient in OnlineMembers(member.GuildCode))
            {
                outbox.Add(new GuildMessage(recipient.CharacterId, GuildShopFrames.Bought, GuildShopFrames.BoughtFor(goodsIndex)));
                if (emblem is { } bought) AddEmblem(outbox, recipient.CharacterId, bought);
                if (type == GuildShopGoodsType.MemberExpansion)
                {
                    outbox.Add(new GuildMessage(recipient.CharacterId, GuildShopFrames.MaxMembers, GuildShopFrames.MaxMembersFor(receipt.After.MaxMembers)));
                }
                else if (detail is not null)
                {
                    AddState(outbox, recipient, detail);
                }
            }
        }
        return outbox;
    }

    public GuildOutbox EmblemRegister(ulong characterId, GuildEmblemRequest request)
    {
        var outbox = new GuildOutbox();
        lock (_gate)
        {
            if (Session(characterId) is not { State: GuildRules.Joined } member)
            {
                outbox.Add(new GuildMessage(characterId, GuildEmblemFrames.Refused, GuildEmblemFrames.RefusedFor(GuildEmblemErrors.NoGuildInfo)));
                return outbox;
            }
            var icon = request.ItemUid == 0 ? null : _emblemIcon(characterId, request.ItemUid);
            var now = _time.GetUtcNow();
            var decision = _shop.RegisterEmblem(member.GuildCode, state => GuildEmblemRules.Decide(state, request, member.Rights, icon, now));
            if (decision is not { } result)
            {
                outbox.Add(new GuildMessage(characterId, GuildEmblemFrames.Refused, GuildEmblemFrames.RefusedFor(GuildEmblemErrors.NoGuildInfo)));
                return outbox;
            }
            if (result.Error != GuildEmblemErrors.Ok)
            {
                outbox.Add(new GuildMessage(characterId, GuildEmblemFrames.Refused, GuildEmblemFrames.RefusedFor(result.Error)));
                return outbox;
            }
            outbox.Add(new GuildMessage(characterId, GuildEmblemFrames.Registered, Array.Empty<byte>()));
            foreach (var recipient in OnlineMembers(member.GuildCode))
            {
                recipient.Emblem = result.After.Emblem;
                AddEmblem(outbox, recipient.CharacterId, result.After);
                outbox.Order(new GuildNameOrder(recipient.CharacterId, recipient.GuildName, recipient.Nick, recipient.Emblem));
            }
        }
        return outbox;
    }

    private static void AddEmblem(GuildOutbox outbox, ulong characterId, GuildEmblemState state)
    {
        outbox.Add(new GuildMessage(characterId, GuildEmblemFrames.Emblem, GuildEmblemFrames.EmblemFor(state)));
        outbox.Add(new GuildMessage(characterId, GuildEmblemFrames.Count, GuildEmblemFrames.CountFor(state.Times)));
    }

    public GuildOutbox ShopHistory(ulong characterId)
    {
        var outbox = new GuildOutbox();
        lock (_gate)
        {
            if (Session(characterId) is not { State: GuildRules.Joined } member) return outbox;
            outbox.Add(new GuildMessage(characterId, GuildShopFrames.HistoryResult, GuildShopFrames.HistoryFor(_shop.History(member.GuildCode), _text)));
        }
        return outbox;
    }

    private static GuildOutbox ShopRefused(GuildOutbox outbox, ulong characterId, int error)
    {
        outbox.Add(new GuildMessage(characterId, GuildShopFrames.Error, GuildShopFrames.ErrorFor(error)));
        return outbox;
    }

    public GuildOutbox Dissolve(ulong characterId)
    {
        var outbox = new GuildOutbox();
        lock (_gate)
        {
            if (Session(characterId) is not { } member) return outbox;
            var detail = member.State == GuildRules.Joined ? _rules.Detail(member.GuildCode) : null;
            if (detail is null)
            {
                outbox.Add(new GuildMessage(characterId, GuildFrames.DissolveResult, GuildFrames.DissolveResultFor(true, GuildFrames.DissolveInvalidGuild)));
                return outbox;
            }
            if (detail.Guild.MasterCharacterId != characterId)
            {
                outbox.Add(new GuildMessage(characterId, GuildFrames.DissolveResult, GuildFrames.DissolveResultFor(true, GuildFrames.DissolveNotMaster)));
                return outbox;
            }
            var guildCode = member.GuildCode;
            var roster = _rules.Members(guildCode).Select(m => m.CharacterId).ToArray();
            var error = _rules.Dissolve(characterId, guildCode);
            if (error != GuildRules.Ok)
            {
                var reason = error switch
                {
                    101 => GuildFrames.DissolveInvalidGuild,
                    102 => GuildFrames.DissolveNotMaster,
                    _ => GuildFrames.DissolveError,
                };
                outbox.Add(new GuildMessage(characterId, GuildFrames.DissolveResult, GuildFrames.DissolveResultFor(true, reason)));
                return outbox;
            }
            Dissolved(outbox, detail, roster, characterId, forced: false);
        }
        return outbox;
    }

    public (int Error, GuildOutbox Outbox) ForceDissolve(uint guildCode, ulong masterCharacterId)
    {
        var outbox = new GuildOutbox();
        lock (_gate)
        {
            var detail = _rules.Detail(guildCode);
            var roster = _rules.Members(guildCode).Select(m => m.CharacterId).ToArray();
            var error = _rules.Dissolve(masterCharacterId, guildCode);
            if (error != GuildRules.Ok) return (error, outbox);
            if (detail is not null) Dissolved(outbox, detail, roster, masterCharacterId, forced: true);
        }
        return (GuildRules.Ok, outbox);
    }

    private void Dissolved(GuildOutbox outbox, GuildDetail detail, IReadOnlyList<ulong> roster, ulong first, bool forced)
    {
        var guild = detail.Guild;
        var record = new GuildInfoRecord(
            guild.GuildPoint, guild.GuildName, GuildFrames.LocalDate(guild.GuildCreatedAt, _time.LocalTimeZone), guild.MasterCharacterId, detail.MasterName,
            (uint)guild.GuildMembers, guild.GuildNotice, (uint)guild.GuildCode);
        var info = forced ? GuildFrames.DissolvedByGameMasterFor(record, _text) : GuildFrames.DissolvedInfoFor(record, _text);
        var infoOpcode = forced ? GuildFrames.DissolvedByGameMaster : GuildFrames.DissolvedInfo;
        var ok = GuildFrames.DissolveResultFor(false, 0);
        var online = roster.OrderBy(id => id == first ? 0 : 1).Where(id => Session(id) is not null).ToArray();
        foreach (var characterId in online) outbox.Add(new GuildMessage(characterId, GuildFrames.DissolveResult, ok));
        foreach (var characterId in roster)
        {
            if (Session(characterId) is { } member)
            {
                outbox.Add(new GuildMessage(characterId, infoOpcode, info));
                ClearMembership(outbox, member);
            }
            else if (!forced)
            {
                outbox.Notice(new GuildOfflineNotice(characterId, guild.MasterCharacterId, FriendRules.GuildNoticeKind, GuildRules.DissolveNoticeContent));
            }
        }
    }

    public GuildOutbox MemberDetail(ulong characterId, ulong targetId, Func<ulong, FriendZoneInfo?> zoneOf)
    {
        ArgumentNullException.ThrowIfNull(zoneOf);
        var outbox = new GuildOutbox();
        lock (_gate)
        {
            if (Session(characterId) is not { } member || Session(targetId) is not { } target) return outbox;
            var guildCode = member.GuildCode;
            GuildDetail? detail = member.State == GuildRules.Joined ? _rules.Detail(guildCode) : null;
            if (detail is null)
            {
                outbox.Add(new GuildMessage(characterId, GuildFrames.MemberDetail, GuildFrames.MemberDetailFailed(characterId, guildCode, targetId, GuildFrames.MemberDetailInvalidGuild)));
                return outbox;
            }
            if (target.State != GuildRules.Joined || target.GuildCode != guildCode)
            {
                outbox.Add(new GuildMessage(characterId, GuildFrames.MemberDetail, GuildFrames.MemberDetailFailed(characterId, guildCode, targetId, GuildFrames.MemberDetailInvalidMember)));
                return outbox;
            }
            var row = _rules.Members(guildCode).FirstOrDefault(m => m.CharacterId == targetId);
            if (row is null || zoneOf(targetId) is not { InTransit: false } zone)
            {
                outbox.Add(new GuildMessage(characterId, GuildFrames.MemberDetail, GuildFrames.MemberDetailFailed(characterId, guildCode, targetId, GuildFrames.MemberDetailInvalidDetail)));
                return outbox;
            }
            outbox.Add(new GuildMessage(characterId, GuildFrames.MemberDetail,
                GuildFrames.MemberDetailFor(characterId, guildCode, targetId, (ushort)row.Level, zone.First, (byte)GradeIndexOf(row.GradeCode))));
        }
        return outbox;
    }

    public GuildMasterSmsPlan MasterSms(ulong characterId)
    {
        lock (_gate)
        {
            if (Session(characterId) is not { } sender) return new GuildMasterSmsPlan(GuildMasterSmsOutcome.Dropped, string.Empty, Array.Empty<ulong>());
            var detail = sender.State == GuildRules.Joined ? _rules.Detail(sender.GuildCode) : null;
            if (detail is null) return new GuildMasterSmsPlan(GuildMasterSmsOutcome.InvalidGuild, sender.Name, Array.Empty<ulong>());
            if (detail.Guild.MasterCharacterId != characterId) return new GuildMasterSmsPlan(GuildMasterSmsOutcome.InvalidMaster, sender.Name, Array.Empty<ulong>());
            var targets = _rules.Members(sender.GuildCode).Select(m => m.CharacterId).Where(id => id != characterId).ToArray();
            return new GuildMasterSmsPlan(GuildMasterSmsOutcome.Deliver, sender.Name, targets);
        }
    }

    public GuildMemoPlan GuildMemo(ulong characterId)
    {
        lock (_gate)
        {
            if (Session(characterId) is not { } sender) return new GuildMemoPlan(GuildMemoOutcome.Dropped, string.Empty);
            return sender.GuildCode == 0
                ? new GuildMemoPlan(GuildMemoOutcome.NoGuild, sender.Name)
                : new GuildMemoPlan(GuildMemoOutcome.Deliver, sender.Name);
        }
    }

    public const int MemberPointCap = 99999;

    public GuildMemberSmsPlan? MemberSms(ulong characterId, IReadOnlyList<ulong> targets)
    {
        ArgumentNullException.ThrowIfNull(targets);
        lock (_gate)
        {
            if (Session(characterId) is not { } sender) return null;
            var added = false;
            if (sender.GuildCode != 0 && _rules.Detail(sender.GuildCode) is { } detail
                && _rules.Members(sender.GuildCode).FirstOrDefault(m => m.CharacterId == characterId) is { } entry
                && entry.MemberPoint + detail.Guild.GuildSmsPoint <= MemberPointCap)
            {
                added = _rules.AddMemberSmsPoint(characterId) == GuildRules.Ok;
            }
            return new GuildMemberSmsPlan(sender.Name, targets.Distinct().ToArray(), added);
        }
    }

    public GuildSmsPlan GuildSms(ulong characterId, uint guildCode)
    {
        lock (_gate)
        {
            if (Session(characterId) is not { } sender) return new GuildSmsPlan(GuildSmsOutcome.Dropped, 0, string.Empty);
            if (sender.GuildCode == guildCode) return new GuildSmsPlan(GuildSmsOutcome.OwnGuild, 0, sender.Name);
            return _rules.Detail(guildCode) is { } detail
                ? new GuildSmsPlan(GuildSmsOutcome.Deliver, detail.Guild.MasterCharacterId, sender.Name)
                : new GuildSmsPlan(GuildSmsOutcome.UnknownGuild, 0, sender.Name);
        }
    }

    public GuildOutbox List(ulong characterId, GuildListRequest request)
    {
        var outbox = new GuildOutbox();
        lock (_gate)
        {
            if (Session(characterId) is null) return outbox;
            outbox.Add(new GuildMessage(characterId, GuildListFrames.Reply, GuildListFrames.ReplyFor(_rules.AllGuilds(), request, _text, _time.LocalTimeZone)));
        }
        return outbox;
    }

    public GuildOutbox RecruitList(ulong characterId, GuildRecruitListRequest request)
    {
        var outbox = new GuildOutbox();
        lock (_gate)
        {
            if (Session(characterId) is not { } member) return outbox;
            var own = member.State == GuildRules.Joined && _rules.RecruitPost(member.GuildCode) is not null;
            outbox.Add(new GuildMessage(characterId, GuildRecruitFrames.ListReply, GuildRecruitFrames.ListFor(_rules.RecruitPosts(), request, own, _text, _time.LocalTimeZone, code => _shop.EmblemOf(code)?.Emblem ?? default)));
        }
        return outbox;
    }

    public GuildOutbox RecruitPost(ulong characterId, GuildRecruitText post) =>
        RecruitWrite(characterId, post, GuildRecruitFrames.PostReply, wantExisting: false);

    public GuildOutbox RecruitUpdate(ulong characterId, GuildRecruitText post) =>
        RecruitWrite(characterId, post, GuildRecruitFrames.UpdateReply, wantExisting: true);

    public GuildOutbox RecruitDelete(ulong characterId)
    {
        var outbox = new GuildOutbox();
        lock (_gate)
        {
            if (Session(characterId) is not { } member) return outbox;
            var code = RecruitRefusal(member, wantExisting: true);
            if (code is null) code = _rules.DeleteRecruit(member.GuildCode) ? null : GuildRecruitFrames.Database;
            outbox.Add(new GuildMessage(characterId, GuildRecruitFrames.DeleteReply, RecruitResult(code)));
        }
        return outbox;
    }

    public GuildOutbox RecruitContent(ulong characterId, uint guildCode)
    {
        var outbox = new GuildOutbox();
        lock (_gate)
        {
            if (Session(characterId) is null) return outbox;
            outbox.Add(new GuildMessage(characterId, GuildRecruitFrames.ContentReply, GuildRecruitFrames.ContentFor(_rules.RecruitPost(guildCode), _text, _time.LocalTimeZone)));
        }
        return outbox;
    }

    private GuildOutbox RecruitWrite(ulong characterId, GuildRecruitText post, ushort reply, bool wantExisting)
    {
        var outbox = new GuildOutbox();
        lock (_gate)
        {
            if (Session(characterId) is not { } member) return outbox;
            var code = RecruitRefusal(member, wantExisting);
            if (code is null) _rules.SaveRecruit(member.GuildCode, characterId, post.Title, post.Content);
            var payload = reply == GuildRecruitFrames.UpdateReply
                ? GuildRecruitFrames.UpdateResult(code is null ? GuildRecruitFrames.Done : GuildRecruitFrames.Failed, code ?? 0)
                : RecruitResult(code);
            outbox.Add(new GuildMessage(characterId, reply, payload));
        }
        return outbox;
    }

    private byte? RecruitRefusal(Member member, bool wantExisting)
    {
        if (member.State != GuildRules.Joined) return GuildRecruitFrames.Inactive;
        if ((_rules.RecruitPost(member.GuildCode) is not null) != wantExisting) return GuildRecruitFrames.PostExistence;
        return _rules.Detail(member.GuildCode) is { } detail && detail.Guild.MasterCharacterId == member.CharacterId
            ? null
            : GuildRecruitFrames.NotMaster;
    }

    private static byte[] RecruitResult(byte? code) =>
        code is { } refused ? GuildRecruitFrames.Result(GuildRecruitFrames.Failed, refused) : GuildRecruitFrames.Result(GuildRecruitFrames.Done, 0);

    public GuildOutbox DetailByCode(ulong characterId, uint guildCode)
    {
        var outbox = new GuildOutbox();
        lock (_gate)
        {
            if (Session(characterId) is null) return outbox;
            outbox.Add(new GuildMessage(characterId, GuildFrames.Detail, DetailPayload(guildCode)));
        }
        return outbox;
    }

    public GuildOutbox History(ulong characterId, uint guildCode)
    {
        var outbox = new GuildOutbox();
        lock (_gate)
        {
            if (Session(characterId) is null) return outbox;
            var rows = _rules.History(guildCode)
                .Select(entry => (Local(entry.LogAt).ToString(GuildFrames.HistoryDateFormat, System.Globalization.CultureInfo.InvariantCulture), entry.LogMsg))
                .ToArray();
            outbox.Add(new GuildMessage(characterId, GuildFrames.HistoryReply, GuildFrames.HistoryFor(rows, _text)));
        }
        return outbox;
    }

    public GuildOutbox DetailByCharacter(ulong characterId, string characterName)
    {
        ArgumentNullException.ThrowIfNull(characterName);
        var outbox = new GuildOutbox();
        lock (_gate)
        {
            if (Session(characterId) is null) return outbox;
            var target = _online.Values.FirstOrDefault(m => string.Equals(m.Name, characterName, StringComparison.OrdinalIgnoreCase));
            var payload = target is null
                ? GuildFrames.DetailRefused(GuildFrames.DetailNoCharacter)
                : target.State != GuildRules.Joined
                    ? GuildFrames.DetailRefused(GuildFrames.DetailNotFound)
                    : DetailPayload(target.GuildCode);
            outbox.Add(new GuildMessage(characterId, GuildFrames.Detail, payload));
        }
        return outbox;
    }

    private byte[] DetailPayload(uint guildCode)
    {
        if (_rules.Detail(guildCode) is not { } detail) return GuildFrames.DetailRefused(GuildFrames.DetailNotFound);
        var guild = detail.Guild;
        return GuildFrames.DetailFor(
            new GuildDetailView(guildCode, guild.GuildName, detail.MasterName, guild.GuildPoint, guild.GuildMembers, guild.GuildIntro,
                (byte)_levels.LevelOf(guild.GuildPoint), GuildFrames.LocalDate(guild.GuildCreatedAt, _time.LocalTimeZone), guild.GuildUrl), _text);
    }

    private void SendOwnState(GuildOutbox outbox, Member member, GuildDetail? detail)
    {
        var id = member.CharacterId;
        if (member.State == GuildRules.Joined && detail is not null)
        {
            var gradeIndex = GradeIndexOf(member.GradeCode);
            outbox.Add(new GuildMessage(id, GuildFrames.OwnInfoResult,
                GuildFrames.OwnInfoFor(member.GuildCode, id, member.Nick, gradeIndex, member.NewNotice, inGuild: true, _text)));
            AddState(outbox, member, detail);
            return;
        }
        if (member.State == GuildRules.Applying)
        {
            outbox.Add(new GuildMessage(id, GuildFrames.OwnInfoResult, GuildFrames.OwnInfoFailed(GuildFrames.OwnInfoApplying)));
            return;
        }
        outbox.Add(new GuildMessage(id, GuildFrames.OwnInfoResult, GuildFrames.OwnInfoFailed(GuildFrames.OwnInfoNoGuild)));
    }

    private void AddState(GuildOutbox outbox, Member member, GuildDetail detail)
    {
        var grades = GradeNamesOf(detail);
        var state = new GuildStateView(
            BlockOf(member, detail), (ushort)detail.MaxMembers, GradeIndexOf(member.GradeCode), member.Rights, grades, (byte)detail.DepotTabs, (uint)detail.Coins,
            detail.Notices.Select(NoticeRowOf).ToArray(), detail.Auth, GradePointsOf(detail),
            detail.Guild.GuildPoint, (byte)Math.Clamp((int)detail.Guild.GuildMembers, 0, byte.MaxValue));
        outbox.Add(new GuildMessage(member.CharacterId, GuildFrames.State, GuildFrames.StateFor(state, _text)));
        AddEmblem(outbox, member.CharacterId, detail.Emblem);
    }

    private void RefreshStates(GuildOutbox outbox, IEnumerable<Member> recipients)
    {
        foreach (var recipient in recipients.ToArray())
        {
            if (Refresh(recipient) is { } own) AddState(outbox, recipient, own);
        }
    }

    private GuildNoticeRow NoticeRowOf(GuildNotice notice) =>
        new((uint)notice.NoticeCode, Local(notice.NoticeCreatedAt).ToString(GuildFrames.NoticeCreatedFormat, System.Globalization.CultureInfo.InvariantCulture), notice.NoticeContent);

    private static GuildBlock BlockOf(Member member, GuildDetail detail) =>
        new(member.CharacterId, member.GuildCode, detail.Guild.GuildName, detail.MasterName, detail.Guild.GuildNotice);

    private static void ClearMembership(GuildOutbox outbox, Member member)
    {
        member.ClearGuild();
        outbox.Order(new GuildNameOrder(member.CharacterId, string.Empty, string.Empty, default));
    }

    private GuildDetail? Refresh(Member member)
    {
        var info = _rules.CharacterGuild(member.CharacterId);
        member.ClearGuild();
        member.State = info.State;
        if (info.State != GuildRules.Joined) return null;
        if (_rules.Detail(info.GuildCode) is not { } detail)
        {
            member.State = GuildRules.NotInGuild;
            return null;
        }
        member.GuildCode = info.GuildCode;
        member.GuildName = detail.Guild.GuildName;
        member.Emblem = detail.Emblem.Emblem;
        member.Nick = info.MemberNick;
        member.GradeCode = info.GradeCode;
        member.NewNotice = info.NewNotice;
        member.Rights = RightsOf(member, detail, info.MemberRight);
        return detail;
    }

    private static ushort RightsOf(Member member, GuildDetail detail, short storedRight)
    {
        if (detail.Guild.MasterCharacterId == member.CharacterId) return GuildFrames.MasterRights;
        return detail.Auth is { } auth ? GuildAuthTable.RightsOf(auth, GradeIndexOf(member.GradeCode)) : (ushort)storedRight;
    }

    private string Fit(string value, int bytes)
    {
        var length = value.Length;
        while (length > 0 && _text.GetByteCount(value.AsSpan(0, length)) > bytes) length--;
        return value[..length];
    }

    private GuildDetail? DetailOf(Member member) =>
        member.State == GuildRules.Joined ? _rules.Detail(member.GuildCode) : null;

    public GuildOutbox UpdateGreeting(ulong characterId, string greeting)
    {
        ArgumentNullException.ThrowIfNull(greeting);
        var outbox = new GuildOutbox();
        lock (_gate)
        {
            if (Session(characterId) is not { } member) return outbox;
            if (DetailOf(member) is not { } detail)
            {
                outbox.Add(new GuildMessage(characterId, GuildFrames.GreetingUpdated, GuildFrames.GreetingRefused(GuildFrames.GreetingInvalidGuild)));
                return outbox;
            }
            if (detail.Guild.MasterCharacterId != characterId)
            {
                outbox.Add(new GuildMessage(characterId, GuildFrames.GreetingUpdated, GuildFrames.GreetingRefused(GuildFrames.GreetingInvalidMaster)));
                return outbox;
            }
            var kept = Fit(greeting, GuildRules.GreetingBytes);
            if (_rules.UpdateGreeting(member.GuildCode, kept) != GuildRules.Ok)
            {
                outbox.Add(new GuildMessage(characterId, GuildFrames.GreetingUpdated, GuildFrames.GreetingRefused(GuildFrames.GreetingQueryFailed)));
                return outbox;
            }
            var payload = GuildFrames.GreetingUpdatedFor(kept, _text);
            foreach (var recipient in OnlineMembers(member.GuildCode)) outbox.Add(new GuildMessage(recipient.CharacterId, GuildFrames.GreetingUpdated, payload));
        }
        return outbox;
    }

    public GuildOutbox UpdateIntro(ulong characterId, string intro)
    {
        ArgumentNullException.ThrowIfNull(intro);
        var outbox = new GuildOutbox();
        lock (_gate)
        {
            if (Session(characterId) is not { } member) return outbox;
            var detail = DetailOf(member);
            var code = detail is null ? GuildFrames.IntroNotMember
                : detail.Guild.MasterCharacterId != characterId ? GuildFrames.IntroNotMaster
                : _rules.UpdateIntro(member.GuildCode, Fit(intro, GuildRules.IntroBytes)) == GuildRules.Ok ? GuildFrames.Ok : GuildFrames.IntroNotMember;
            outbox.Add(new GuildMessage(characterId, GuildFrames.IntroUpdated, GuildFrames.CodeOnly(code)));
        }
        return outbox;
    }

    public GuildOutbox UpdateUrl(ulong characterId, string url)
    {
        ArgumentNullException.ThrowIfNull(url);
        var outbox = new GuildOutbox();
        lock (_gate)
        {
            if (Session(characterId) is not { } member) return outbox;
            var detail = DetailOf(member);
            var code = detail is null ? GuildFrames.UrlFailed
                : detail.Guild.MasterCharacterId != characterId ? GuildFrames.UrlNotMaster
                : _rules.UpdateUrl(member.GuildCode, Fit(url, GuildRules.UrlBytes)) == GuildRules.Ok ? GuildFrames.Ok : GuildFrames.UrlFailed;
            outbox.Add(new GuildMessage(characterId, GuildFrames.UrlUpdated, GuildFrames.CodeOnly(code)));
        }
        return outbox;
    }

    public GuildOutbox ChangePassword(ulong characterId, string oldPassword, string newPassword)
    {
        ArgumentNullException.ThrowIfNull(oldPassword);
        ArgumentNullException.ThrowIfNull(newPassword);
        var outbox = new GuildOutbox();
        lock (_gate)
        {
            if (Session(characterId) is not { } member) return outbox;
            var detail = DetailOf(member);
            byte code;
            if (detail is null) code = GuildFrames.PasswordInvalidGuild;
            else if (detail.Guild.GuildPw != oldPassword) code = GuildFrames.PasswordOldMismatch;
            else if (newPassword == oldPassword) code = GuildFrames.Ok;
            else if (detail.Guild.MasterCharacterId != characterId) code = GuildFrames.PasswordNoPermission;
            else if (newPassword.Length > GuildRules.PasswordBytes || newPassword.Any(c => c < 21 || c > 126)) code = GuildFrames.PasswordWrongType;
            else code = _rules.ChangePassword(member.GuildCode, oldPassword, newPassword) == GuildRules.Ok ? GuildFrames.Ok : GuildFrames.PasswordError;
            outbox.Add(new GuildMessage(characterId, GuildFrames.PasswordChanged, GuildFrames.CodeOnly(code)));
        }
        return outbox;
    }

    public GuildOutbox OpenManagerSettings(ulong characterId, string password)
    {
        ArgumentNullException.ThrowIfNull(password);
        var outbox = new GuildOutbox();
        lock (_gate)
        {
            if (Session(characterId) is not { } member) return outbox;
            var detail = DetailOf(member);
            if (detail is null) return Refuse(GuildFrames.ManagerSettingsInvalidGuild);
            if (member.Rights != GuildFrames.MasterRights) return Refuse(GuildFrames.ManagerSettingsNoPermission);
            if (detail.Guild.GuildPw != password) return Refuse(GuildFrames.ManagerSettingsWrongPassword);
            var others = _rules.Members(member.GuildCode).Where(entry => entry.CharacterId != detail.Guild.MasterCharacterId).ToArray();
            var candidates = others
                .Where(entry => GradeIndexOf(entry.GradeCode) < GuildFrames.ManagerCandidateGradeLimit)
                .Select(entry => new GuildManagerCandidate(entry.CharacterId, entry.CharName))
                .ToArray();
            var managers = others
                .Where(entry => entry.MemberRight != 0)
                .Select(entry => new GuildManagerEntry(entry.CharacterId, entry.CharName, (ushort)entry.MemberRight))
                .ToArray();
            outbox.Add(new GuildMessage(characterId, GuildFrames.ManagerSettingsOpened, GuildFrames.ManagerSettingsFor(candidates, managers, _text)));
            return outbox;

            GuildOutbox Refuse(byte code)
            {
                outbox.Add(new GuildMessage(characterId, GuildFrames.ManagerSettingsOpened, GuildFrames.CodeOnly(code)));
                return outbox;
            }
        }
    }

    public GuildOutbox EditMembers(ulong characterId, IReadOnlyList<GuildMemberEdit> edits)
    {
        ArgumentNullException.ThrowIfNull(edits);
        var outbox = new GuildOutbox();
        lock (_gate)
        {
            if (Session(characterId) is not { } member) return outbox;
            var detail = DetailOf(member);
            if (detail is null)
            {
                outbox.Add(new GuildMessage(characterId, GuildFrames.MemberEdited, GuildFrames.MemberEditRefused(GuildFrames.MemberEditInvalidGuild)));
                return outbox;
            }
            if ((member.Rights & GuildFrames.RightEditMembers) == 0)
            {
                outbox.Add(new GuildMessage(characterId, GuildFrames.MemberEdited, GuildFrames.MemberEditRefused(GuildFrames.MemberEditNoPermission)));
                return outbox;
            }
            var roster = _rules.Members(member.GuildCode).ToDictionary(r => r.CharacterId);
            var results = new List<GuildMemberEditResult>(edits.Count);
            var seen = new HashSet<ulong>();
            foreach (var edit in edits)
            {
                if (!seen.Add(edit.CharacterId)) continue;
                if (MemberEditRejected(edit, detail.Guild.MasterCharacterId, characterId))
                {
                    results.Add(MemberEditEcho(edit, edit.Status));
                    continue;
                }
                if (!roster.TryGetValue(edit.CharacterId, out var target))
                {
                    results.Add(MemberEditEcho(edit, GuildRules.MemberNotFound));
                    continue;
                }
                results.Add(ApplyMemberEdit(detail, target, edit));
            }
            var saved = GuildFrames.MemberEditedFor(characterId, member.GuildCode, results, _text);
            foreach (var recipient in OnlineMembers(member.GuildCode).ToArray())
            {
                if (Refresh(recipient) is not { } own) continue;
                outbox.Add(new GuildMessage(recipient.CharacterId, GuildFrames.MemberEdited, saved));
                AddState(outbox, recipient, own);
                if (results.Any(result => !result.Rejected && result.CharacterId == recipient.CharacterId))
                {
                    outbox.Order(new GuildNameOrder(recipient.CharacterId, recipient.GuildName, recipient.Nick, recipient.Emblem));
                }
            }
        }
        return outbox;
    }

    private static bool MemberEditRejected(GuildMemberEdit edit, ulong masterCharacterId, ulong requesterCharacterId)
    {
        var isMaster = edit.CharacterId == masterCharacterId;
        if (isMaster) return edit.GradeIndex != 0;
        if (edit.GradeIndex == 0) return true;
        return edit.CharacterId == requesterCharacterId && edit.GradeIndex > GuildFrames.MemberEditRankLimit;
    }

    private static GuildMemberEditResult MemberEditEcho(GuildMemberEdit edit, int status) =>
        new((ushort)status, edit.CharacterId, edit.GradeIndex, edit.Alias, edit.CharacterName, edit.Flags, edit.Contribution, true);

    private GuildMemberEditResult ApplyMemberEdit(GuildDetail detail, GuildRosterEntry target, GuildMemberEdit edit)
    {
        var flags = (byte)0;
        var contribution = Math.Clamp(edit.Contribution, -GuildFrames.MemberEditContributionLimit, GuildFrames.MemberEditContributionLimit);
        if (target.MemberPoint + contribution < 0) contribution = -target.MemberPoint;
        if (target.MemberPoint + contribution > GuildFrames.MemberEditPointLimit) contribution = GuildFrames.MemberEditPointLimit - target.MemberPoint;
        if (contribution != 0) flags |= GuildFrames.MemberEditContributionChanged;
        var oldRank = (uint)GradeIndexOf(target.GradeCode);
        var newRank = edit.GradeIndex;
        if (newRank > GuildFrames.MemberEditRankLimit)
        {
            var points = Math.Max(target.MemberPoint + contribution, 0);
            newRank = GuildFrames.MemberEditRankLimit + 1;
            while (newRank < GuildFrames.GradeCount && points < GradePointOf(detail, newRank)) newRank++;
        }
        if (newRank != oldRank) flags |= GuildFrames.MemberEditGradeChanged;
        var alias = string.Empty;
        if (newRank <= GuildFrames.MemberEditRankLimit)
        {
            alias = Fit(edit.Alias, GuildFrames.CharacterNameLength);
            if (!string.Equals(target.MemberNick, edit.Alias, StringComparison.Ordinal)) flags |= GuildFrames.MemberEditAliasChanged;
        }
        var status = _rules.UpdateMemberInfo(target.CharacterId, (byte)(oldRank + GuildRules.MasterGrade), (byte)(newRank + GuildRules.MasterGrade), alias, contribution);
        return new GuildMemberEditResult((ushort)status, target.CharacterId, newRank, alias, target.CharName, flags, contribution, status != GuildRules.Ok);
    }

    private static int GradePointOf(GuildDetail detail, uint rank) =>
        detail.Grades.FirstOrDefault(g => g.GradeCode == rank + GuildRules.MasterGrade)?.GradePoint ?? 0;

    public GuildOutbox UpdateGrades(ulong characterId, IReadOnlyList<string> names, IReadOnlyList<int> points)
    {
        ArgumentNullException.ThrowIfNull(names);
        ArgumentNullException.ThrowIfNull(points);
        var outbox = new GuildOutbox();
        lock (_gate)
        {
            if (Session(characterId) is not { } member) return outbox;
            var detail = DetailOf(member);
            if (detail is null)
            {
                outbox.Add(new GuildMessage(characterId, GuildFrames.GradesUpdated, GuildFrames.GradesRefused(GuildFrames.GradesInvalidGuild)));
                return outbox;
            }
            if ((member.Rights & GuildFrames.RightGrades) == 0)
            {
                outbox.Add(new GuildMessage(characterId, GuildFrames.GradesUpdated, GuildFrames.GradesRefused(GuildFrames.GradesNoPermission)));
                return outbox;
            }
            var kept = names.Select(name => Fit(name, GuildFrames.GradeNameLength - 1)).ToArray();
            if (_rules.UpdateGrades(member.GuildCode, kept, points) != GuildRules.Ok)
            {
                outbox.Add(new GuildMessage(characterId, GuildFrames.GradesUpdated, GuildFrames.GradesRefused(GuildFrames.GradesInvalidGuild)));
                return outbox;
            }
            if (_rules.Detail(member.GuildCode) is not { } refreshed) return outbox;
            var saved = GuildFrames.GradesUpdatedFor(GradeNamesOf(refreshed), GradePointsOf(refreshed), _text);
            foreach (var recipient in OnlineMembers(member.GuildCode).ToArray())
            {
                if (Refresh(recipient) is not { } own) continue;
                outbox.Add(new GuildMessage(recipient.CharacterId, GuildFrames.GradesUpdated, saved));
                AddState(outbox, recipient, own);
            }
        }
        return outbox;
    }

    private static string[] GradeNamesOf(GuildDetail detail) => Enumerable.Range(1, GuildFrames.GradeCount)
        .Select(code => detail.Grades.FirstOrDefault(g => g.GradeCode == code)?.GradeName ?? string.Empty)
        .ToArray();

    private static int[] GradePointsOf(GuildDetail detail) => Enumerable.Range(1, GuildFrames.GradeCount)
        .Select(code => detail.Grades.FirstOrDefault(g => g.GradeCode == code)?.GradePoint ?? 0)
        .ToArray();

    public GuildOutbox SaveAuth(ulong characterId, byte[] table)
    {
        ArgumentNullException.ThrowIfNull(table);
        var outbox = new GuildOutbox();
        lock (_gate)
        {
            if (Session(characterId) is not { } member) return outbox;
            var detail = DetailOf(member);
            if (detail is null)
            {
                outbox.Add(new GuildMessage(characterId, GuildFrames.AuthSaved, GuildFrames.CodeOnly(GuildFrames.AuthInvalidGuild)));
                return outbox;
            }
            if (detail.Guild.MasterCharacterId != characterId)
            {
                outbox.Add(new GuildMessage(characterId, GuildFrames.AuthSaved, GuildFrames.CodeOnly(GuildFrames.AuthNoPermission)));
                return outbox;
            }
            if (!GuildAuthTable.IsValid(table) || _rules.UpdateAuth(member.GuildCode, GuildAuthTable.WithMasterRow(table)) != GuildRules.Ok)
            {
                outbox.Add(new GuildMessage(characterId, GuildFrames.AuthSaved, GuildFrames.CodeOnly(GuildFrames.AuthError)));
                return outbox;
            }
            outbox.Add(new GuildMessage(characterId, GuildFrames.AuthSaved, GuildFrames.AuthSavedFor(GuildAuthTable.WithMasterRow(table))));
            if (_rules.Detail(member.GuildCode) is not { } refreshed) return outbox;
            foreach (var recipient in OnlineMembers(member.GuildCode))
            {
                recipient.Rights = RightsOf(recipient, refreshed, 0);
                AddState(outbox, recipient, refreshed);
            }
        }
        return outbox;
    }

    private Member? Session(ulong characterId) =>
        _online.TryGetValue(characterId, out var member) && member.SessionOpen ? member : null;

    private IEnumerable<Member> OnlineMembers(uint guildCode) =>
        _online.Values.Where(m => m.State == GuildRules.Joined && m.GuildCode == guildCode);

    private DateTimeOffset Local(DateTimeOffset at) => TimeZoneInfo.ConvertTime(at, _time.LocalTimeZone);

    private (byte Type, string Date) PenaltyOf(GuildPenalty? penalty) =>
        penalty is null ? ((byte)0, string.Empty) : (penalty.PenaltyType, GuildFrames.ShortDate(Local(penalty.ReleaseAt)));

    private GuildMessage CreateRefusal(ulong characterId, byte code, GuildPenalty? penalty)
    {
        var (type, date) = PenaltyOf(penalty);
        return new GuildMessage(characterId, GuildFrames.Created, GuildFrames.CreateRefused(code, type, date, _text));
    }

    private static byte GradeIndexOf(byte gradeCode) =>
        gradeCode is >= GuildRules.MasterGrade and <= GuildRules.NewMemberGrade ? (byte)(gradeCode - GuildRules.MasterGrade) : (byte)(GuildRules.NewMemberGrade - GuildRules.MasterGrade);

    private static byte CreateCode(int error) => error switch
    {
        102 => GuildFrames.CreateExistingName,
        103 => GuildFrames.CreateOneMasterPerAccount,
        104 => GuildFrames.CreatePenalty,
        107 => GuildFrames.CreateCandidate,
        _ => GuildFrames.CreateError,
    };

    private static byte ApplyCode(int error) => error switch
    {
        101 => GuildFrames.ApplyOtherGuildMember,
        102 => GuildFrames.ApplyOnApplicant,
        103 => GuildFrames.ApplyPenalty,
        105 => GuildFrames.ApplyTargetFull,
        108 => GuildFrames.ApplyBlockedByGm,
        _ => GuildFrames.ApplyError,
    };

    private static uint AnswerCode(int error) => error switch
    {
        101 => GuildFrames.AnswerAlreadyMember,
        102 => GuildFrames.AnswerInvalidVolunteer,
        104 => GuildFrames.AnswerInvalidGuild,
        105 => GuildFrames.AnswerMemberFull,
        106 => GuildFrames.AnswerAlreadyOurMember,
        _ => GuildFrames.AnswerQueryFail,
    };

    private sealed class Member
    {
        public Member(ulong characterId, string name)
        {
            CharacterId = characterId;
            Name = name;
        }

        public ulong CharacterId { get; }

        public string Name { get; set; }

        public bool SessionOpen { get; set; }

        public byte State { get; set; }

        public uint GuildCode { get; set; }

        public string GuildName { get; set; } = string.Empty;

        public GuildEmblem Emblem { get; set; }

        public string Nick { get; set; } = string.Empty;

        public byte GradeCode { get; set; }

        public bool NewNotice { get; set; }

        public ushort Rights { get; set; }

        public void ClearGuild()
        {
            State = GuildRules.NotInGuild;
            GuildCode = 0;
            GuildName = string.Empty;
            Emblem = default;
            Nick = string.Empty;
            GradeCode = 0;
            NewNotice = false;
            Rights = 0;
        }
    }
}
