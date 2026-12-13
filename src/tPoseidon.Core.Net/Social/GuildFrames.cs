using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using tPoseidon.Core.Common;
using tPoseidon.Core.Data;

namespace tPoseidon.Core.Net.Social;

public sealed record GuildBlock(ulong CharacterId, uint GuildCode, string GuildName, string MasterName, string Greeting);

public sealed record GuildInfoRecord(int Point, string Name, string Created, ulong MasterId, string MasterName, uint Members, string Notice, uint Code);

public sealed record GuildManagerCandidate(ulong CharacterId, string Name);

public sealed record GuildManagerEntry(ulong CharacterId, string Name, ushort Right);

public sealed record GuildMemberEdit(ulong CharacterId, uint GradeIndex, string Alias, byte Flags, ushort Status = 0, string CharacterName = "", int Contribution = 0);

public sealed record GuildMemberEditResult(ushort Status, ulong CharacterId, uint GradeIndex, string Alias, string CharacterName, byte Flags, int Contribution, bool Rejected);

public sealed record GuildNoticeRow(uint Code, string Created, string Content);

public sealed record GuildStateView(
    GuildBlock Block, ushort MaxMembers, byte GradeIndex, ushort Rights, IReadOnlyList<string> GradeNames, byte DepotTabs = 0, uint Coins = 0,
    IReadOnlyList<GuildNoticeRow>? Notices = null, byte[]? Auth = null, IReadOnlyList<int>? GradePoints = null, int Point = 0, byte MemberCount = 0);

public sealed record GuildMemberRow(
    ulong CharacterId,
    byte GradeIndex,
    byte Job,
    ushort Level,
    int MemberPoint,
    DateTimeOffset JoinedAt,
    string Name,
    DateTimeOffset? LastLoginAt,
    string Alias,
    string GradeName,
    ushort Right);

public sealed record GuildVolunteerRow(ulong CharacterId, ushort Level, string Name, uint Job, DateTimeOffset AppliedAt);

public sealed record GuildDetailView(uint GuildCode, string GuildName, string MasterName, int GuildPoint, int MemberCount, string Intro, byte Level, string Founded, string Url);

public sealed record GuildCreateRequest(string GuildName, string Intro);

public static class GuildFrames
{
    public const ushort SessionOpen = (ushort)Opcode.HANDSHAKE_STEP_5;
    public const ushort Create = (ushort)Opcode.C2S_GUILD_CREATE;
    public const ushort Apply = (ushort)Opcode.C2S_GUILD_APPLY;
    public const ushort Leave = (ushort)Opcode.C2S_GUILD_LEAVE;
    public const ushort CancelApply = (ushort)Opcode.C2S_GUILD_CANCEL_APPLY;
    public const ushort MemberList = (ushort)Opcode.C2S_GUILD_MEMBER_LIST;
    public const ushort VolunteerList = (ushort)Opcode.C2S_GUILD_VOLUNTEER_LIST;
    public const ushort ForceOut = (ushort)Opcode.C2S_GUILD_FORCE_OUT;
    public const ushort AnswerApply = (ushort)Opcode.C2S_GUILD_ANSWER_APPLY;
    public const ushort Dissolve = (ushort)Opcode.C2S_GUILD_DISSOLVE;
    public const ushort OwnInfo = (ushort)Opcode.CHAR_SELECT;
    public const ushort DetailByCode = (ushort)Opcode.C2S_GUILD_DETAIL_BY_CODE;
    public const ushort DetailByCharacter = (ushort)Opcode.C2S_GUILD_DETAIL_BY_CHARACTER;

    public const ushort Chat = 0x2C57;
    public const ushort ChatLine = 0x2C58;

    public const ushort NoticeAdd = 0x2BC8;
    public const ushort NoticeAdded = 0x2BC9;
    public const ushort NoticeDelete = 0x2BCA;
    public const ushort NoticeDeleted = 0x2BCB;

    public const ushort GreetingUpdate = 0x2BBB;
    public const ushort GreetingUpdated = 0x2BBC;
    public const ushort IntroUpdate = 0x2BCC;
    public const ushort IntroUpdated = 0x2BCD;
    public const ushort UrlUpdate = 0x2BCE;
    public const ushort UrlUpdated = 0x2BCF;
    public const ushort ManagerSettingsOpen = 0x2BD0;
    public const ushort ManagerSettingsOpened = 0x2BD1;
    public const ushort MemberEdit = 0x2BB5;
    public const ushort MemberEdited = 0x2BB6;
    public const ushort GradesUpdate = 0x2BC4;
    public const ushort GradesUpdated = 0x2BC5;
    public const ushort AuthSave = 0x2BD2;
    public const ushort AuthSaved = 0x2BD3;
    public const ushort PasswordChange = 0x2C47;
    public const ushort PasswordChanged = 0x2C48;
    public const ushort HistoryRequest = 0x2C63;
    public const ushort HistoryReply = 0x2C64;
    public const int HistoryRequestLength = sizeof(uint);
    public const string HistoryDateFormat = "yyyy-MM-dd HH:mm:ss.fff";
    public const ushort GuildMemberSms = 0x2B88;
    public const int MemberSmsHeaderBytes = 0x35;
    public const int MemberSmsTextBytes = 0x33;
    public const ushort GuildMemo = 0x2B89;
    public const ushort GuildMemoNoGuild = 0x2B8A;
    public const ushort GuildSms = 0x2B8B;
    public const ushort GuildSmsOwnGuild = 0x2B8D;
    public const int GuildSmsMinimum = sizeof(uint) + 1;

    public const ushort Created = (ushort)Opcode.S2C_GUILD_CREATED;
    public const ushort ApplyResult = (ushort)Opcode.S2C_GUILD_APPLY_RESULT;
    public const ushort NewVolunteer = (ushort)Opcode.S2C_GUILD_NEW_VOLUNTEER;
    public const ushort LeaveResult = (ushort)Opcode.S2C_GUILD_LEAVE_RESULT;
    public const ushort MasterAnswered = (ushort)Opcode.S2C_GUILD_MASTER_ANSWERED;
    public const ushort CancelApplyResult = (ushort)Opcode.S2C_GUILD_CANCEL_APPLY_RESULT;
    public const ushort MemberListResult = (ushort)Opcode.S2C_GUILD_MEMBER_LIST;
    public const ushort MembersRemoved = (ushort)Opcode.S2C_GUILD_MEMBERS_REMOVED;
    public const ushort MemberJoined = (ushort)Opcode.S2C_GUILD_MEMBER_JOINED;
    public const ushort MemberLogin = 0x2C5B;
    public const ushort VolunteerListResult = (ushort)Opcode.S2C_GUILD_VOLUNTEER_LIST;
    public const ushort ForceOutResult = (ushort)Opcode.S2C_GUILD_FORCE_OUT_RESULT;
    public const ushort AnswerApplyResult = (ushort)Opcode.S2C_GUILD_ANSWER_APPLY_RESULT;
    public const ushort DissolveResult = (ushort)Opcode.S2C_GUILD_DISSOLVE_RESULT;
    public const ushort DissolvedInfo = 0x2C31;
    public const int DissolvedInfoLength = 0x90;
    public const ushort DissolvedByGameMaster = 0x2C33;
    public const ushort MemberLogout = 0x2C61;
    public const ushort MemberRenamed = 0x2B8F;
    public const ushort MemberDetailRequest = 0x2B86;
    public const ushort MemberDetail = 0x2B87;
    public const int MemberDetailRequestLength = 0x14;
    public const int MemberDetailLength = 0x2E;
    public const byte MemberDetailInvalidGuild = 0;
    public const byte MemberDetailInvalidMember = 1;
    public const byte MemberDetailInvalidDetail = 2;
    public const ushort MasterSms = 0x2BB7;
    public const ushort MasterSmsResult = 0x2BB8;
    public const int MasterSmsRequestLength = 0x54;
    public const int MasterSmsTextOffset = 0x14;
    public const int MasterSmsTextLength = 0x33;
    public const uint MasterSmsOk = 0;
    public const uint MasterSmsFailed = 1;
    public const uint MasterSmsInvalidGuild = 0;
    public const uint MasterSmsInvalidMaster = 1;
    public const ushort OwnInfoResult = (ushort)Opcode.CHAR_DATA;
    public const ushort State = (ushort)Opcode.S2C_GUILD_STATE;
    public const ushort Detail = (ushort)Opcode.S2C_GUILD_DETAIL;

    public const int RequestHeaderLength = 12;
    public const int OwnInfoRequestLength = 8;
    public const int CreateRequestLength = 0x9A;
    public const int ApplyRequestLength = 0x2C;
    public const int MemberListRequestLength = 0x10;
    public const int ForceOutHeaderLength = 0x0D;
    public const int ForceOutEntryLength = 0x18;
    public const int AnswerApplyRequestLength = 0x18;
    public const int DetailByCodeRequestLength = 4;
    public const int DetailByCharacterRequestLength = 0x14;

    public const int OwnInfoLength = 0x37;
    public const int StateLength = 0x308;
    public const int CreatedLength = 0xCB;
    public const int ApplyResultLength = 0x18;
    public const int NewVolunteerLength = 0x30;
    public const int LeaveResultLength = 0x22;
    public const int MasterAnsweredLength = 0x1A;
    public const int MemberListHeaderLength = 0x10;
    public const int MemberEntryLength = 0x68;
    public const int MemberGradeNameLength = 25;
    public const int MemberRightOffset = 0x64;
    public const int MemberRightLastGrade = 2;
    public const int RemovedEntryLength = 0x28;
    public const int VolunteerHeaderLength = 4;
    public const int ForceOutResultHeaderLength = 0x0E;
    public const int AnswerApplyResultLength = 0x14;
    public const int DetailLength = 0x110;
    public const int NameOrderLength = 0x2E + 6;
    public const int GradeCount = 7;
    public const int GradeRightsStride = 8;
    public const int GradeTableLength = 0x6C;
    public const int GradeTableHeadLength = 0x1C;
    public const int GradeNameLength = 11;
    public const int NoticeSlots = 3;
    public const int NoticeEntryLength = 0x90;
    public const int NoticeCreatedLength = 17;
    public const int NoticeContentLength = 121;
    public const int NoticeAddRequestLength = NoticeContentLength;
    public const int GreetingRequestLength = RequestHeaderLength + GreetingLength;
    public const int GreetingReplyLength = 2 + GreetingLength;
    public const int IntroRequestLength = 0x65;
    public const int AuthRequestLength = GradeCount * GradeRightsStride;
    public const int MemberEditEntryLength = 0x48;
    public const int MemberEditStatusOffset = 0x00;
    public const int MemberEditUidOffset = 0x08;
    public const int MemberEditGradeOffset = 0x10;
    public const int MemberEditAliasOffset = 0x14;
    public const int MemberEditAliasLength = 21;
    public const int MemberEditContributionOffset = 0x2C;
    public const int MemberEditNameOffset = 0x30;
    public const int MemberEditFlagsOffset = 0x44;
    public const int MemberEditRejectedOffset = 0x45;
    public const byte MemberEditContributionChanged = 4;
    public const int MemberEditContributionLimit = 99;
    public const int MemberEditPointLimit = 99999;
    public const uint MemberEditRankLimit = 2;
    public const int MemberEditReplyRequesterOffset = 0x02;
    public const int MemberEditReplyGuildOffset = 0x0A;
    public const int MemberEditReplyHeaderLength = 0x0F;
    public const int MemberEditCountOffset = 0x0E;
    public const byte MemberEditGradeChanged = 1;
    public const byte MemberEditAliasChanged = 2;
    public const byte MemberEditInvalidGuild = 0;
    public const byte MemberEditNotMaster = 1;
    public const byte MemberEditNoPermission = 3;
    public const int GradesRequestLength = RequestHeaderLength + GradeTableLength;
    public const int GradesReplyLength = 2 + GradeTableLength;
    public const byte GradesInvalidGuild = 1;
    public const byte GradesNoPermission = 4;
    public const byte GreetingQueryFailed = 0;
    public const byte GreetingInvalidGuild = 1;
    public const byte GreetingInvalidMaster = 2;
    public const byte IntroNotMember = 1;
    public const byte IntroNotMaster = 2;
    public const byte UrlFailed = 1;
    public const byte UrlNotMaster = 2;
    public const byte ManagerSettingsInvalidGuild = 1;
    public const byte ManagerSettingsWrongPassword = 2;
    public const byte ManagerSettingsNoPermission = 3;
    public const byte AuthInvalidGuild = 1;
    public const byte AuthNoPermission = 3;
    public const byte AuthError = 4;
    public const byte PasswordInvalidGuild = 1;
    public const byte PasswordOldMismatch = 2;
    public const byte PasswordWrongType = 3;
    public const byte PasswordNoPermission = 4;
    public const byte PasswordError = 5;
    public const int NoticeDeleteRequestLength = sizeof(uint);
    public const string NoticeCreatedFormat = "yyyy-MM-dd HH:mm";

    public const byte NoticeFailed = 1;
    public const byte NoticeUnknownCode = 3;
    public const byte AddNoticeNoRight = 3;
    public const byte DeleteNoticeNoRight = 4;

    public const int GuildNameLength = 25;
    public const int BlockGuildNameLength = 24;
    public const int AliasLength = 21;
    public const int CharacterNameLength = 20;
    public const int ManagerEntryLength = 32;
    public const int ManagerCandidateGradeLimit = 3;
    public const int IntroLength = 101;
    public const int GreetingLength = 0x3D;
    public const int DateLength = 9;
    public const int DetailMasterNameLength = 0x23;
    public const int DetailIntroLength = 0x65;
    public const int DetailUrlLength = 0x43;
    public const int DetailDateLength = DateLength;

    public const byte Ok = 0;
    public const byte Failed = 1;
    public const byte InGuildFlag = 1;

    public const byte OwnInfoNotMyCharacter = 1;
    public const byte OwnInfoNoGuild = 2;
    public const byte OwnInfoApplying = 3;

    public const byte CreateExistingName = 1;
    public const byte CreateOneMasterPerAccount = 2;
    public const byte CreatePenalty = 3;
    public const byte CreateCandidate = 4;
    public const byte CreateAlreadyMember = 5;
    public const byte CreateError = 6;

    public const byte ApplyOtherGuildMember = 1;
    public const byte ApplyOnApplicant = 2;
    public const byte ApplyPenalty = 3;
    public const byte ApplyTargetFull = 4;
    public const byte ApplyBlockedByGm = 5;
    public const byte ApplyError = 6;

    public const byte CancelNotApplying = 1;
    public const byte CancelAlreadyMember = 2;
    public const byte CancelError = 3;

    public const byte LeaveInvalidGuild = 0;
    public const byte LeaveMaster = 1;
    public const byte LeaveNotInGuild = 2;

    public const uint MemberListNotMember = 0;

    public const byte VolunteerNoPermission = 2;

    public const byte ForceOutInvalidGuild = 1;
    public const byte ForceOutNoPermission = 4;
    public const uint ForceOutRemoved = 0;
    public const uint ForceOutSkipped = 1;

    public const uint AnswerInvalidGuild = 0;
    public const uint AnswerAlreadyMember = 1;
    public const uint AnswerInvalidVolunteer = 2;
    public const uint AnswerMemberFull = 4;
    public const uint AnswerQueryFail = 5;
    public const uint AnswerNoRight = 6;
    public const uint AnswerAlreadyOurMember = 7;
    public const uint AnswerAccept = 0;

    public const byte MasterAnswerOk = 0;
    public const byte MasterAnswerCancel = 1;

    public const byte DissolveInvalidGuild = 0;
    public const byte DissolveNotMaster = 1;
    public const byte DissolveError = 2;

    public const byte DetailNoCharacter = 1;
    public const byte DetailNotFound = 2;

    public const ushort RightEditMembers = 0x01;
    public const ushort RightVolunteers = 0x02;
    public const ushort RightGrades = 0x04;
    public const ushort RightNotices = 0x10;
    public const ushort RightEmblem = GuildEmblemRules.PermissionRight;
    public const int RightEmblemIndex = GuildEmblemRules.PermissionRightIndex;
    public const ushort RightDepot = GuildDepotRules.DepotRight;
    public const int RightDepotIndex = 6;
    public const ushort RightShop = GuildShopRules.ShopRight;
    public const int RightShopIndex = GuildShopRules.ShopRightIndex;
    public const ushort MasterRights = 0xFFFF;
    public const int MostMembersToAccept = 0x7E;

    private const int ForceOutEntryUidOffset = 8;
    private const int ForceOutEntryStatusOffset = 0x10;

    public static string ShortDate(DateTimeOffset at) => at.ToString("yy-MM-dd", CultureInfo.InvariantCulture);

    public static string LocalDate(DateTimeOffset at, TimeZoneInfo zone) => ShortDate(TimeZoneInfo.ConvertTime(at, zone));

    public static byte[] OwnInfoFor(uint guildCode, ulong characterId, string alias, byte gradeIndex, bool newNotice, bool inGuild, Encoding text)
    {
        ArgumentNullException.ThrowIfNull(alias);
        ArgumentNullException.ThrowIfNull(text);
        var w = new PacketWriter(OwnInfoLength);
        w.WriteByte(Ok);
        w.WriteByte(0);
        w.WriteByte(newNotice ? (byte)1 : (byte)0);
        w.WriteByte(inGuild ? InGuildFlag : (byte)0);
        w.WriteByte(inGuild ? InGuildFlag : (byte)0);
        w.WriteZero(2);
        w.WriteUInt32(guildCode);
        w.WriteUInt64(characterId);
        WriteText(w, alias, AliasLength, text);
        w.WriteZero(3);
        w.WriteUInt32(gradeIndex);
        w.WriteZero(OwnInfoLength - 0x2F);
        return w.ToArray();
    }

    public static byte[] OwnInfoFailed(byte reason)
    {
        var payload = new byte[OwnInfoLength];
        payload[0] = Failed;
        payload[1] = reason;
        return payload;
    }

    public static byte[] StateFor(GuildStateView state, Encoding text)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(text);
        var w = new PacketWriter(StateLength);
        w.WriteZero(0x0C);
        w.WriteInt32(state.Point);
        w.WriteByte(state.MemberCount);
        w.WriteUInt16(state.MaxMembers);
        w.WriteByte(state.DepotTabs);
        w.WriteUInt32(state.Coins);
        w.WriteZero(0x23 - 0x18);
        w.WriteUInt32(0);
        w.WriteUInt32(Ok);
        WriteBlock(w, state.Block, text);
        w.WriteZero(8);
        WriteGradeRights(w, state.GradeIndex, state.Rights, state.Auth);
        WriteGradeTable(w, state.GradeNames, state.GradePoints, text);
        var notices = (state.Notices ?? Array.Empty<GuildNoticeRow>()).Take(NoticeSlots).ToArray();
        w.WriteByte((byte)notices.Length);
        foreach (var notice in notices) WriteNotice(w, notice, text);
        w.WriteZero((NoticeSlots - notices.Length) * NoticeEntryLength);
        return w.ToArray();
    }

    public static byte[] CreatedFor(GuildBlock block, byte gradeIndex, ushort rights, Encoding text)
    {
        ArgumentNullException.ThrowIfNull(block);
        ArgumentNullException.ThrowIfNull(text);
        var w = new PacketWriter(CreatedLength);
        w.WriteByte(Ok);
        w.WriteZero(0x0B - 1);
        WriteBlock(w, block, text);
        w.WriteZero(8);
        WriteGradeRights(w, gradeIndex, rights);
        return w.ToArray();
    }

    public static byte[] CreateRefused(byte code, byte penaltyType, string releaseDate, Encoding text)
    {
        ArgumentNullException.ThrowIfNull(releaseDate);
        ArgumentNullException.ThrowIfNull(text);
        var w = new PacketWriter(CreatedLength);
        w.WriteByte(code);
        w.WriteByte(penaltyType);
        WriteText(w, releaseDate, DateLength, text);
        w.WriteZero(CreatedLength - 2 - DateLength);
        return w.ToArray();
    }

    public static byte[] ApplyResultFor(byte code, bool someoneToAnswer, byte penaltyType, string releaseDate, Encoding text)
    {
        ArgumentNullException.ThrowIfNull(releaseDate);
        ArgumentNullException.ThrowIfNull(text);
        var w = new PacketWriter(ApplyResultLength);
        w.WriteByte(code);
        w.WriteByte(someoneToAnswer ? (byte)1 : (byte)0);
        w.WriteZero(0x0E - 2);
        w.WriteByte(penaltyType);
        WriteText(w, releaseDate, DateLength, text);
        return w.ToArray();
    }

    public static byte[] NewVolunteerNotice(ulong applicantId)
    {
        var payload = new byte[NewVolunteerLength];
        BinaryPrimitives.WriteUInt64LittleEndian(payload, applicantId);
        return payload;
    }

    public static byte[] LeaveResultFor(ulong characterId, string name, Encoding text)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(text);
        var w = new PacketWriter(LeaveResultLength);
        w.WriteZero(4);
        w.WriteUInt64(characterId);
        WriteText(w, name, CharacterNameLength, text);
        w.WriteByte(0);
        w.WriteByte(Ok);
        return w.ToArray();
    }

    public static byte[] LeaveRefused(byte reason)
    {
        var payload = new byte[LeaveResultLength];
        payload[0x20] = reason;
        payload[0x21] = Failed;
        return payload;
    }

    public static byte[] MasterAnsweredFor(string guildName, byte answer, Encoding text)
    {
        ArgumentNullException.ThrowIfNull(guildName);
        ArgumentNullException.ThrowIfNull(text);
        var w = new PacketWriter(MasterAnsweredLength);
        WriteText(w, guildName, GuildNameLength, text);
        w.WriteByte(answer);
        return w.ToArray();
    }

    public static byte[] CancelApplyResultFor(byte code) => new[] { code };

    public static byte[] MemberListFor(IReadOnlyList<GuildMemberRow> members, uint mode, Encoding text)
    {
        ArgumentNullException.ThrowIfNull(members);
        ArgumentNullException.ThrowIfNull(text);
        var w = new PacketWriter(MemberListHeaderLength + members.Count * MemberEntryLength);
        w.WriteUInt32(Ok);
        w.WriteUInt32(0);
        w.WriteUInt32((uint)members.Count);
        w.WriteUInt32(mode);
        foreach (var member in members)
        {
            w.WriteUInt64(member.CharacterId);
            w.WriteByte(member.GradeIndex);
            w.WriteByte(member.Job);
            w.WriteUInt16(member.Level);
            w.WriteInt32(member.MemberPoint);
            WriteText(w, member.Alias, MemberEditAliasLength, text);
            WriteText(w, ShortDate(member.JoinedAt), DateLength, text);
            WriteText(w, member.Name, CharacterNameLength, text);
            WriteText(w, member.LastLoginAt is { } loggedOut ? ShortDate(loggedOut) : string.Empty, DateLength, text);
            WriteText(w, member.GradeName, MemberGradeNameLength, text);
            w.WriteUInt16(member.GradeIndex > MemberRightLastGrade ? (ushort)0 : member.Right);
            w.WriteZero(MemberEntryLength - MemberRightOffset - sizeof(ushort));
        }
        return w.ToArray();
    }

    public static byte[] MemberListRefused(uint mode)
    {
        var w = new PacketWriter(MemberListHeaderLength);
        w.WriteUInt32(Failed);
        w.WriteUInt32(MemberListNotMember);
        w.WriteUInt32(0);
        w.WriteUInt32(mode);
        return w.ToArray();
    }

    public static byte[] MembersRemovedFor(IReadOnlyList<ulong> characterIds)
    {
        ArgumentNullException.ThrowIfNull(characterIds);
        var w = new PacketWriter(4 + characterIds.Count * RemovedEntryLength);
        w.WriteUInt32((uint)characterIds.Count);
        foreach (var characterId in characterIds)
        {
            w.WriteUInt64(characterId);
            w.WriteZero(RemovedEntryLength - 8);
        }
        return w.ToArray();
    }

    public static byte[] MemberJoinedFor(ulong characterId, string name, ushort level, byte job, string joinedDate, string lastLoginDate, Encoding text)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(joinedDate);
        ArgumentNullException.ThrowIfNull(lastLoginDate);
        ArgumentNullException.ThrowIfNull(text);
        var w = new PacketWriter(48);
        w.WriteUInt64(characterId);
        w.WriteNulTerminated(name, text);
        w.WriteUInt16(level);
        w.WriteByte(job);
        w.WriteNulTerminated(joinedDate, text);
        w.WriteNulTerminated(lastLoginDate, text);
        return w.ToArray();
    }

    public static byte[] MemberLoginFor(string name, Encoding text)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(text);
        var w = new PacketWriter(name.Length + 8);
        w.WriteNulTerminated(name, text);
        w.WriteUInt16(0);
        w.WriteUInt32(0);
        return w.ToArray();
    }

    public static byte[] VolunteerListFor(IReadOnlyList<GuildVolunteerRow> volunteers, Encoding text)
    {
        ArgumentNullException.ThrowIfNull(volunteers);
        ArgumentNullException.ThrowIfNull(text);
        if (volunteers.Count > byte.MaxValue) throw new ArgumentException($"An applicant list holds at most {byte.MaxValue} entries.", nameof(volunteers));
        var w = new PacketWriter(VolunteerHeaderLength + volunteers.Count * 48);
        w.WriteByte(Ok);
        w.WriteByte(0);
        w.WriteByte((byte)volunteers.Count);
        w.WriteByte((byte)volunteers.Count);
        foreach (var volunteer in volunteers)
        {
            w.WriteUInt64(volunteer.CharacterId);
            w.WriteUInt16(volunteer.Level);
            w.WriteNulTerminated(volunteer.Name, text);
            w.WriteUInt32(volunteer.Job);
            w.WriteNulTerminated(ShortDate(volunteer.AppliedAt), text);
        }
        return w.ToArray();
    }

    public static byte[] VolunteerListRefused(byte reason) => new[] { Failed, reason, (byte)0, (byte)0 };

    public static byte[] ForceOutResultFor(byte code, IReadOnlyList<(byte[] Entry, uint Status)> entries, ulong requesterId = 0, uint guildCode = 0)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var w = new PacketWriter(ForceOutResultHeaderLength + entries.Count * ForceOutEntryLength);
        w.WriteUInt64(requesterId);
        w.WriteUInt32(guildCode);
        w.WriteByte((byte)entries.Count);
        w.WriteByte(code);
        foreach (var (entry, status) in entries)
        {
            if (entry.Length != ForceOutEntryLength) throw new ArgumentException($"A force-out entry is {ForceOutEntryLength} bytes.", nameof(entries));
            var copy = (byte[])entry.Clone();
            BinaryPrimitives.WriteUInt32LittleEndian(copy.AsSpan(ForceOutEntryStatusOffset), status);
            w.WriteBytes(copy);
        }
        return w.ToArray();
    }

    public static byte[] AnswerApplyResultFor(uint code, bool isError, ulong applicantId, uint answer)
    {
        var w = new PacketWriter(AnswerApplyResultLength);
        w.WriteUInt32(code);
        w.WriteUInt32(isError ? 1u : 0u);
        w.WriteUInt64(applicantId);
        w.WriteUInt32(answer);
        return w.ToArray();
    }

    public static byte[] DissolvedInfoFor(GuildInfoRecord info, Encoding text)
    {
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(text);
        var payload = new byte[DissolvedInfoLength];
        BinaryPrimitives.WriteInt32LittleEndian(payload, info.Point);
        PutText(payload, 4, GuildNameLength, info.Name, text);
        PutText(payload, 29, DateLength, info.Created, text);
        BinaryPrimitives.WriteUInt64LittleEndian(payload.AsSpan(40), info.MasterId);
        PutText(payload, 52, CharacterNameLength, info.MasterName, text);
        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(72), info.Members);
        PutText(payload, 76, GreetingLength, info.Notice, text);
        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(140), info.Code);
        return payload;
    }

    public static byte[] DissolvedByGameMasterFor(GuildInfoRecord info, Encoding text)
    {
        var payload = DissolvedInfoFor(info, text);
        payload[4] = 0;
        payload[29] = 0;
        payload[52] = 0;
        payload[76] = 0;
        return payload;
    }

    public static byte[] MemberLogoutFor(string name, Encoding text)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(text);
        var w = new PacketWriter(name.Length + 2);
        w.WriteNulTerminated(name, text);
        return w.ToArray();
    }

    public static byte[] MemberRenamedFor(ulong characterId, bool master, string newName, Encoding text)
    {
        ArgumentNullException.ThrowIfNull(newName);
        ArgumentNullException.ThrowIfNull(text);
        var w = new PacketWriter(newName.Length + 12);
        w.WriteUInt64(characterId);
        w.WriteByte(master ? (byte)1 : (byte)0);
        w.WriteNulTerminated(newName, text);
        return w.ToArray();
    }

    public static ulong? ReadMemberDetailRequest(ReadOnlySpan<byte> payload) =>
        payload.Length < MemberDetailRequestLength ? null : BinaryPrimitives.ReadUInt64LittleEndian(payload[RequestHeaderLength..]);

    public static byte[] MemberDetailFailed(ulong requesterId, uint guildCode, ulong targetId, byte reason)
    {
        var payload = new byte[MemberDetailLength];
        BinaryPrimitives.WriteUInt64LittleEndian(payload, requesterId);
        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(8), guildCode);
        BinaryPrimitives.WriteUInt64LittleEndian(payload.AsSpan(12), targetId);
        payload[0x14] = 1;
        payload[0x15] = reason;
        return payload;
    }

    public static byte[] MemberDetailFor(ulong requesterId, uint guildCode, ulong targetId, ushort level, uint zone, byte gradeIndex)
    {
        var payload = new byte[MemberDetailLength];
        BinaryPrimitives.WriteUInt64LittleEndian(payload, requesterId);
        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(8), guildCode);
        BinaryPrimitives.WriteUInt64LittleEndian(payload.AsSpan(12), targetId);
        BinaryPrimitives.WriteUInt16LittleEndian(payload.AsSpan(0x22), level);
        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(0x26), zone);
        payload[0x2A] = gradeIndex;
        return payload;
    }

    public static string? ReadMasterSmsRequest(ReadOnlySpan<byte> payload, Encoding text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return payload.Length < MasterSmsRequestLength ? null : ReadText(payload, MasterSmsTextOffset, MasterSmsTextLength, text);
    }

    public static byte[] MasterSmsResultFor(uint code, uint sub)
    {
        var payload = new byte[8];
        BinaryPrimitives.WriteUInt32LittleEndian(payload, code);
        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(4), sub);
        return payload;
    }

    public static byte[] DissolveResultFor(bool failed, byte reason) => new[] { failed ? Failed : Ok, failed ? reason : (byte)0 };

    public static byte[] DetailFor(GuildDetailView detail, Encoding text)
    {
        ArgumentNullException.ThrowIfNull(detail);
        ArgumentNullException.ThrowIfNull(text);
        var w = new PacketWriter(1 + DetailLength);
        w.WriteByte(Ok);
        WriteText(w, detail.GuildName, GuildNameLength, text);
        WriteText(w, detail.MasterName, DetailMasterNameLength, text);
        w.WriteInt32(detail.GuildPoint);
        w.WriteByte(detail.Level);
        w.WriteZero(0x4E - 0x41);
        WriteText(w, detail.Founded, DetailDateLength, text);
        w.WriteZero(0x58 - 0x57);
        w.WriteInt32(detail.MemberCount);
        WriteText(w, detail.Intro, DetailIntroLength, text);
        WriteText(w, detail.Url, DetailUrlLength, text);
        w.WriteUInt32(detail.GuildCode);
        w.WriteZero(DetailLength - 0x108);
        return w.ToArray();
    }

    public static byte[] DetailRefused(byte code) => new[] { code };

    public static byte[] NoticeAddRefused(byte code) => new[] { code };

    public static byte[] NoticeAddedFor(GuildNoticeRow notice, Encoding text)
    {
        ArgumentNullException.ThrowIfNull(notice);
        var w = new PacketWriter(1 + NoticeEntryLength);
        w.WriteByte(Ok);
        WriteNotice(w, notice, text);
        return w.ToArray();
    }

    public static byte[] NoticeDeleteRefused(byte code) => new[] { code };

    public static byte[] CodeOnly(byte code) => new[] { code };

    public static byte[] GreetingUpdatedFor(string greeting, Encoding text)
    {
        ArgumentNullException.ThrowIfNull(greeting);
        ArgumentNullException.ThrowIfNull(text);
        var w = new PacketWriter(GreetingReplyLength);
        w.WriteByte(Ok);
        w.WriteByte(0);
        WriteText(w, greeting, GreetingLength, text);
        return w.ToArray();
    }

    public static byte[] GreetingRefused(byte reason)
    {
        var payload = new byte[GreetingReplyLength];
        payload[0] = Failed;
        payload[1] = reason;
        return payload;
    }

    public static IReadOnlyList<GuildMemberEdit>? ReadMemberEditRequest(ReadOnlySpan<byte> payload, Encoding text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (payload.Length < 1) return null;
        var count = payload[0];
        if (payload.Length < 1 + count * MemberEditEntryLength) return null;
        var edits = new List<GuildMemberEdit>(count);
        for (var i = 0; i < count; i++)
        {
            var entry = payload.Slice(1 + i * MemberEditEntryLength, MemberEditEntryLength);
            edits.Add(new GuildMemberEdit(
                BinaryPrimitives.ReadUInt64LittleEndian(entry[MemberEditUidOffset..]),
                BinaryPrimitives.ReadUInt32LittleEndian(entry[MemberEditGradeOffset..]),
                ReadText(entry, MemberEditAliasOffset, MemberEditAliasLength, text),
                entry[MemberEditFlagsOffset],
                BinaryPrimitives.ReadUInt16LittleEndian(entry[MemberEditStatusOffset..]),
                ReadText(entry, MemberEditNameOffset, CharacterNameLength, text),
                BinaryPrimitives.ReadInt32LittleEndian(entry[MemberEditContributionOffset..])));
        }
        return edits;
    }

    public static byte[] MemberEditedFor(ulong requesterId, uint guildCode, IReadOnlyList<GuildMemberEditResult> results, Encoding text)
    {
        ArgumentNullException.ThrowIfNull(results);
        ArgumentNullException.ThrowIfNull(text);
        var payload = new byte[MemberEditReplyHeaderLength + results.Count * MemberEditEntryLength];
        BinaryPrimitives.WriteUInt64LittleEndian(payload.AsSpan(MemberEditReplyRequesterOffset), requesterId);
        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(MemberEditReplyGuildOffset), guildCode);
        payload[MemberEditCountOffset] = (byte)results.Count;
        for (var i = 0; i < results.Count; i++)
        {
            var entry = payload.AsSpan(MemberEditReplyHeaderLength + i * MemberEditEntryLength, MemberEditEntryLength);
            var result = results[i];
            BinaryPrimitives.WriteUInt16LittleEndian(entry[MemberEditStatusOffset..], result.Status);
            BinaryPrimitives.WriteUInt64LittleEndian(entry[MemberEditUidOffset..], result.CharacterId);
            BinaryPrimitives.WriteUInt32LittleEndian(entry[MemberEditGradeOffset..], result.GradeIndex);
            PutText(entry, MemberEditAliasOffset, MemberEditAliasLength, result.Alias, text);
            BinaryPrimitives.WriteInt32LittleEndian(entry[MemberEditContributionOffset..], result.Contribution);
            PutText(entry, MemberEditNameOffset, CharacterNameLength, result.CharacterName, text);
            entry[MemberEditFlagsOffset] = result.Flags;
            entry[MemberEditRejectedOffset] = result.Rejected ? (byte)1 : (byte)0;
        }
        return payload;
    }

    public static byte[] MemberEditRefused(byte reason)
    {
        var payload = new byte[MemberEditReplyHeaderLength];
        payload[0] = Failed;
        payload[1] = reason;
        return payload;
    }

    private static void PutText(Span<byte> target, int offset, int field, string value, Encoding text)
    {
        var length = value.Length;
        while (length > 0 && text.GetByteCount(value.AsSpan(0, length)) > field - 1) length--;
        text.GetBytes(value[..length]).CopyTo(target[offset..]);
    }

    public static byte[] GradesUpdatedFor(IReadOnlyList<string> gradeNames, IReadOnlyList<int> gradePoints, Encoding text)
    {
        ArgumentNullException.ThrowIfNull(gradeNames);
        ArgumentNullException.ThrowIfNull(gradePoints);
        ArgumentNullException.ThrowIfNull(text);
        var w = new PacketWriter(GradesReplyLength);
        w.WriteByte(Ok);
        w.WriteByte(0);
        WriteGradeTable(w, gradeNames, gradePoints, text);
        return w.ToArray();
    }

    public static byte[] GradesRefused(byte reason)
    {
        var payload = new byte[GradesReplyLength];
        payload[0] = Failed;
        payload[1] = reason;
        return payload;
    }

    public static (string[] Names, int[] Points)? ReadGradesRequest(ReadOnlySpan<byte> payload, Encoding text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (payload.Length < GradesRequestLength) return null;
        var table = payload.Slice(RequestHeaderLength, GradeTableLength);
        var points = new int[GradeCount];
        var names = new string[GradeCount];
        for (var grade = 0; grade < GradeCount; grade++)
        {
            points[grade] = (int)BinaryPrimitives.ReadUInt32LittleEndian(table[(grade * sizeof(uint))..]);
            names[grade] = ReadText(table, GradeTableHeadLength + grade * GradeNameLength, GradeNameLength, text);
        }
        return (names, points);
    }

    public static byte[] ManagerSettingsFor(IReadOnlyList<GuildManagerCandidate> candidates, IReadOnlyList<GuildManagerEntry> managers, Encoding text)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        ArgumentNullException.ThrowIfNull(managers);
        ArgumentNullException.ThrowIfNull(text);
        var w = new PacketWriter(3 + candidates.Count * (sizeof(ulong) + CharacterNameLength) + managers.Count * ManagerEntryLength);
        w.WriteByte(Ok);
        w.WriteByte((byte)candidates.Count);
        foreach (var candidate in candidates)
        {
            w.WriteUInt64(candidate.CharacterId);
            w.WriteBytes(text.GetBytes(candidate.Name));
            w.WriteByte(0);
        }
        w.WriteByte((byte)managers.Count);
        foreach (var manager in managers)
        {
            w.WriteUInt64(manager.CharacterId);
            WriteText(w, manager.Name, CharacterNameLength, text, terminated: false);
            w.WriteUInt16(manager.Right);
            w.WriteUInt16(0);
        }
        return w.ToArray();
    }

    public static byte[] AuthSavedFor(ReadOnlySpan<byte> table)
    {
        var payload = new byte[1 + table.Length];
        payload[0] = Ok;
        table.CopyTo(payload.AsSpan(1));
        return payload;
    }

    public static string? ReadGreetingRequest(ReadOnlySpan<byte> payload, Encoding text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return payload.Length < GreetingRequestLength ? null : ReadText(payload, RequestHeaderLength, GreetingLength, text);
    }

    public static string? ReadIntroRequest(ReadOnlySpan<byte> payload, Encoding text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return payload.Length < IntroRequestLength ? null : ReadText(payload, 0, IntroRequestLength, text);
    }

    public static byte[]? ReadAuthRequest(ReadOnlySpan<byte> payload) =>
        payload.Length < AuthRequestLength ? null : payload[..AuthRequestLength].ToArray();

    public static (string Old, string New)? ReadPasswordChange(ReadOnlySpan<byte> payload, Encoding text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var firstEnd = payload.IndexOf((byte)0);
        if (firstEnd < 0) return null;
        var rest = payload[(firstEnd + 1)..];
        var secondEnd = rest.IndexOf((byte)0);
        if (secondEnd < 0) return null;
        return (text.GetString(payload[..firstEnd]), text.GetString(rest[..secondEnd]));
    }

    public static byte[] NoticeDeletedFor(uint noticeCode)
    {
        var w = new PacketWriter(1 + sizeof(uint));
        w.WriteByte(Ok);
        w.WriteUInt32(noticeCode);
        return w.ToArray();
    }

    public static string? ReadNoticeAddRequest(ReadOnlySpan<byte> payload, Encoding text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return payload.Length < NoticeAddRequestLength ? null : ReadText(payload, 0, NoticeContentLength, text);
    }

    public static uint? ReadNoticeDeleteRequest(ReadOnlySpan<byte> payload) =>
        payload.Length < NoticeDeleteRequestLength ? null : BinaryPrimitives.ReadUInt32LittleEndian(payload);

    public static byte[] NameTagFor(ushort entityId, GuildTag tag, Encoding text)
    {
        ArgumentNullException.ThrowIfNull(tag);
        ArgumentNullException.ThrowIfNull(text);
        var w = new PacketWriter(16 + tag.GuildName.Length + tag.Alias.Length);
        w.WriteUInt16(entityId);
        w.WriteNulTerminated(tag.GuildName, text);
        w.WriteNulTerminated(tag.Alias, text);
        w.WriteByte(tag.Emblem.Template);
        w.WriteByte(tag.Emblem.Colour);
        w.WriteUInt32(tag.Emblem.Icon);
        w.WriteByte(GuildEmblemFrames.NoTitle);
        return w.ToArray();
    }

    public static byte[] NameOrderFor(string guildName, string alias, GuildEmblem emblem, Encoding text)
    {
        ArgumentNullException.ThrowIfNull(guildName);
        ArgumentNullException.ThrowIfNull(alias);
        ArgumentNullException.ThrowIfNull(text);
        var w = new PacketWriter(NameOrderLength);
        WriteText(w, guildName, GuildNameLength, text);
        WriteText(w, alias, AliasLength, text);
        w.WriteByte(emblem.Template);
        w.WriteByte(emblem.Colour);
        w.WriteUInt32(emblem.Icon);
        return w.ToArray();
    }

    public static GuildTag ReadNameOrder(ReadOnlySpan<byte> data, Encoding text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (data.Length < NameOrderLength) throw new ArgumentException($"A guild name order is {NameOrderLength} bytes.", nameof(data));
        var emblemAt = GuildNameLength + AliasLength;
        return new GuildTag(
            ReadText(data, 0, GuildNameLength, text),
            ReadText(data, GuildNameLength, AliasLength, text),
            new GuildEmblem(data[emblemAt], data[emblemAt + 1], BinaryPrimitives.ReadUInt32LittleEndian(data[(emblemAt + 2)..])));
    }

    public static ulong? ReadOwnInfoRequest(ReadOnlySpan<byte> payload) =>
        payload.Length < OwnInfoRequestLength ? null : BinaryPrimitives.ReadUInt64LittleEndian(payload);

    public static GuildCreateRequest? ReadCreateRequest(ReadOnlySpan<byte> payload, Encoding text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (payload.Length < CreateRequestLength) return null;
        return new GuildCreateRequest(ReadText(payload, 0, GuildNameLength, text), ReadText(payload, 0x2D, IntroLength, text));
    }

    public static uint? ReadHistoryRequest(ReadOnlySpan<byte> payload) =>
        payload.Length < HistoryRequestLength ? null : BinaryPrimitives.ReadUInt32LittleEndian(payload);

    public static byte[] HistoryFor(IReadOnlyList<(string Date, string Message)> rows, Encoding text)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(text);
        var w = new PacketWriter(1 + rows.Count * 48);
        w.WriteByte((byte)rows.Count);
        foreach (var (date, message) in rows)
        {
            w.WriteNulTerminated(date, text);
            w.WriteNulTerminated(message, text);
        }
        return w.ToArray();
    }

    public static (string Text, IReadOnlyList<ulong> Targets)? ReadMemberSms(ReadOnlySpan<byte> payload, Encoding text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (payload.Length < MemberSmsHeaderBytes) return null;
        var count = BinaryPrimitives.ReadUInt16LittleEndian(payload);
        if (payload.Length < MemberSmsHeaderBytes + count * sizeof(ulong)) return null;
        var targets = new ulong[count];
        for (var i = 0; i < count; i++) targets[i] = BinaryPrimitives.ReadUInt64LittleEndian(payload[(MemberSmsHeaderBytes + i * sizeof(ulong))..]);
        return (ReadText(payload, sizeof(ushort), MemberSmsTextBytes, text), targets);
    }

    public static (string TargetName, string Text)? ReadGuildMemo(ReadOnlySpan<byte> payload, Encoding text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var nameEnd = payload.IndexOf((byte)0);
        if (nameEnd < 0) return null;
        var body = payload[(nameEnd + 1)..];
        var textEnd = body.IndexOf((byte)0);
        if (textEnd < 0) return null;
        return (text.GetString(payload[..nameEnd]), text.GetString(body[..textEnd]));
    }

    public static (uint GuildCode, string Text)? ReadGuildSms(ReadOnlySpan<byte> payload, Encoding text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (payload.Length < GuildSmsMinimum) return null;
        var body = payload[sizeof(uint)..];
        var end = body.IndexOf((byte)0);
        if (end < 0) return null;
        return (BinaryPrimitives.ReadUInt32LittleEndian(payload), text.GetString(body[..end]));
    }

    public static string? ReadChat(ReadOnlySpan<byte> payload, Encoding text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var end = payload.IndexOf((byte)0);
        return end < 0 ? null : text.GetString(payload[..end]);
    }

    public static byte[] ChatLineFor(string senderName, string message, Encoding text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var w = new PacketWriter(senderName.Length + message.Length + 2);
        w.WriteNulTerminated(senderName, text);
        w.WriteNulTerminated(message, text);
        return w.ToArray();
    }

    public static uint? ReadApplyRequest(ReadOnlySpan<byte> payload) =>
        payload.Length < ApplyRequestLength ? null : BinaryPrimitives.ReadUInt32LittleEndian(payload);

    public static uint? ReadMemberListRequest(ReadOnlySpan<byte> payload) =>
        payload.Length < MemberListRequestLength ? null : BinaryPrimitives.ReadUInt32LittleEndian(payload[RequestHeaderLength..]);

    public static (ulong ApplicantId, uint Answer)? ReadAnswerApplyRequest(ReadOnlySpan<byte> payload) =>
        payload.Length < AnswerApplyRequestLength
            ? null
            : (BinaryPrimitives.ReadUInt64LittleEndian(payload[RequestHeaderLength..]), BinaryPrimitives.ReadUInt32LittleEndian(payload[0x14..]));

    public static IReadOnlyList<byte[]>? ReadForceOutRequest(ReadOnlySpan<byte> payload)
    {
        if (payload.Length < ForceOutHeaderLength) return null;
        var count = payload[RequestHeaderLength];
        if (payload.Length < ForceOutHeaderLength + count * ForceOutEntryLength) return null;
        var entries = new byte[count][];
        for (var i = 0; i < count; i++)
        {
            entries[i] = payload.Slice(ForceOutHeaderLength + i * ForceOutEntryLength, ForceOutEntryLength).ToArray();
        }
        return entries;
    }

    public static ulong ForceOutTarget(ReadOnlySpan<byte> entry) =>
        BinaryPrimitives.ReadUInt64LittleEndian(entry[ForceOutEntryUidOffset..]);

    public static uint? ReadDetailByCodeRequest(ReadOnlySpan<byte> payload) =>
        payload.Length < DetailByCodeRequestLength ? null : BinaryPrimitives.ReadUInt32LittleEndian(payload);

    public static string? ReadDetailByCharacterRequest(ReadOnlySpan<byte> payload, Encoding text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return payload.Length < DetailByCharacterRequestLength ? null : ReadText(payload, 0, CharacterNameLength, text);
    }

    public static string ReadText(ReadOnlySpan<byte> payload, int offset, int field, Encoding text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var slot = payload.Slice(offset, field);
        var end = slot.IndexOf((byte)0);
        return text.GetString(end < 0 ? slot : slot[..end]);
    }

    private static void WriteBlock(PacketWriter w, GuildBlock block, Encoding text)
    {
        w.WriteUInt64(block.CharacterId);
        w.WriteUInt32(block.GuildCode);
        WriteText(w, block.GuildName, BlockGuildNameLength, text, terminated: false);
        w.WriteZero(0x2E - 0x24);
        WriteText(w, block.MasterName, CharacterNameLength, text);
        WriteText(w, block.Greeting, GreetingLength, text);
        w.WriteByte(0);
    }

    private static void WriteNotice(PacketWriter w, GuildNoticeRow notice, Encoding text)
    {
        w.WriteUInt32(notice.Code);
        WriteText(w, notice.Created, NoticeCreatedLength, text);
        WriteText(w, notice.Content, NoticeContentLength, text);
        w.WriteZero(NoticeEntryLength - sizeof(uint) - NoticeCreatedLength - NoticeContentLength);
    }

    private static void WriteGradeRights(PacketWriter w, byte gradeIndex, ushort rights, byte[]? auth = null)
    {
        w.WriteBytes(auth is { Length: GradeCount * GradeRightsStride } ? auth : GuildAuthTable.OwnRow(gradeIndex, rights));
    }

    private static void WriteGradeTable(PacketWriter w, IReadOnlyList<string> gradeNames, IReadOnlyList<int>? gradePoints, Encoding text)
    {
        ArgumentNullException.ThrowIfNull(gradeNames);
        for (var grade = 0; grade < GradeCount; grade++)
        {
            w.WriteUInt32(gradePoints is not null && grade < gradePoints.Count ? (uint)gradePoints[grade] : 0);
        }
        for (var grade = 0; grade < GradeCount; grade++)
        {
            WriteText(w, grade < gradeNames.Count ? gradeNames[grade] : string.Empty, GradeNameLength, text);
        }
        w.WriteZero(GradeTableLength - GradeTableHeadLength - GradeCount * GradeNameLength);
    }

    private static void WriteText(PacketWriter w, string value, int field, Encoding text, bool terminated = true)
    {
        var limit = terminated ? field - 1 : field;
        var length = value.Length;
        while (length > 0 && text.GetByteCount(value.AsSpan(0, length)) > limit) length--;
        var bytes = text.GetBytes(value[..length]);
        w.WriteBytes(bytes);
        w.WriteZero(field - bytes.Length);
    }
}
