using tPoseidon.Core.Common;
using tPoseidon.Core.Crypto.Trident;
using tPoseidon.Core.Data;
using tPoseidon.Core.Data.Postgres;
using tPoseidon.Core.Net.Packets;
using tPoseidon.Core.Net.Trident;
using tPoseidon.Kr2014.Common;
using ChannelIntroPacket = tPoseidon.Kr2014.Wire.ChannelIntroPacket;
using CharacterListBuilder = tPoseidon.Kr2014.Wire.CharacterListBuilder;
using CharCreatedReplyPacket = tPoseidon.Kr2014.Wire.CharCreatedReplyPacket;
using tPoseidon.Kr2014.Wire;

ConsoleFileLog.EnableIfConfigured();
var port = args.Length > 0 && int.TryParse(args[0], out var p) ? p : ServerEndpointConfig.ChannelPort;
const string LogTag = "[channel]";
ClientText.ConfigureFromEnvironment();
Console.WriteLine($"{LogTag} client text: {ClientText.Describe()}");
const byte SecondPasswordRandKey = 0x4D;
var CharDeleteNotFoundPayload = new byte[] { 0x01, 0x04, 0x00, 0x00 };
Console.WriteLine($"{LogTag} {ServerEndpointConfig.Summary()}");


var kr2014LoginIni = ServerIniLocator.TryLoad(
    ServerIniLocator.ServerKind.Login,
    ServerIniLocator.Variant.Kr2014,
    1,
    msg => Console.WriteLine($"{LogTag} {msg}"));
if (kr2014LoginIni is not null)
{
    var iniMaxClient = kr2014LoginIni.GetInt("MaxClient", -1);
    var iniHeartbeat = kr2014LoginIni.GetInt("Heartbeat", -1);
    var iniServerId = kr2014LoginIni.GetString("ServerID") ?? "?";
    var iniWorld = kr2014LoginIni.GetString("ServerWorld") ?? "?";
    var iniFreeCreate = kr2014LoginIni.GetBool("FreeCreate", false);
    var iniFreeLogin = kr2014LoginIni.GetBool("FreeLogin", false);
    Console.WriteLine($"{LogTag} LoginServer.ini knobs: ServerID={iniServerId}, World={iniWorld}, MaxClient={iniMaxClient}, Heartbeat={iniHeartbeat}ms, FreeCreate={iniFreeCreate}, FreeLogin={iniFreeLogin}");
}
var iniVersion = kr2014LoginIni?.GetString("Version");
var expectedClientVersion = ClientVersion.TryParse(iniVersion, out var configuredVersion) ? configuredVersion : ClientVersion.Kr2014;
Console.WriteLine($"{LogTag} client version {expectedClientVersion} ({(iniVersion is null ? "the KR 2014 client" : "LoginServer.ini Version")}); ChannelIntro with another version is refused with 0x{ChannelLogin.RefusalOpcode:X4} [0x{(uint)ChannelLoginRefusal.VersionMismatch:X}]");
var heartbeatAnswerTimeout = ClientHeartbeat.AnswerTimeoutFromIni(kr2014LoginIni?.GetInt("Heartbeat", -1) ?? -1);
Console.WriteLine($"{LogTag} heartbeat: S2C 0x07EC after {ClientHeartbeat.FirstPingDelay.TotalSeconds:0}s, then every {ClientHeartbeat.PingInterval.TotalSeconds:0}s; no answer within {heartbeatAnswerTimeout.TotalMilliseconds:0}ms closes the session");

var pg = await PostgresStoreBootstrap.InitializeAsync();
var accountStore = pg.Store;

IItemStore itemStore = new PostgresItemStore(pg.DataSource);
var itemPropertyStore = new PostgresItemPropertyStore(pg.DataSource);
ISkillStore skillStore = new PostgresSkillStore(pg.DataSource);
IMyCampStore myCampStore = new PostgresMyCampStore(pg.DataSource);
var deletedCharStore = new PostgresDeletedCharStore(pg.DataSource);
var safetyPasswordStore = new PostgresSafetyPasswordStore(pg.DataSource);
var secondPasswords = new tPoseidon.Core.Net.Social.SecondPasswordService(safetyPasswordStore, tPoseidon.Core.Common.ClientText.Encoding, TimeProvider.System);
var gmBlockStore = new PostgresGmBlockStore(pg.DataSource);
var charHackStore = new PostgresCharHackStore(pg.DataSource);
var characterSlotLimit = tPoseidon.Core.Data.CharacterSlotRules.FromEnvironment(Environment.GetEnvironmentVariable(tPoseidon.Core.Data.CharacterSlotRules.Variable));
var slotCoupons = new PostgresSlotCouponStore(pg.DataSource);
var slotLimits = new tPoseidon.Core.Data.AccountSlotLimits(slotCoupons, characterSlotLimit);
var slotExpansion = new SlotExpansionService(slotCoupons, slotLimits);
var characterCreationManager = new tPoseidon.Core.Game.Characters.CharacterCreationManager(
    accountStore, itemStore, skillStore, myCampStore, characterSlotLimit, slotLimits.For);
var timeCapsule = new TimeCapsuleService(
    new PostgresTimeCapsuleStore(pg.DataSource), accountStore, itemStore, charHackStore,
    item => itemPropertyStore.ForItem(item.ItemUid), slotLimits.For);
var newAccountsOpen = NewAccountService.OpenFromEnvironment(Environment.GetEnvironmentVariable(NewAccountService.OpenVariable));
var newAccounts = new NewAccountService(accountStore, newAccountsOpen);
Console.WriteLine($"{LogTag} account store ready (Postgres-backed); ChannelIntro is checked against the lobby authcode");

var LocalHostIp = ServerEndpointConfig.PublicIp;
var zoneRouting = tPoseidon.Core.InterServer.ZoneRoutingConfig.Load(
    ServerIniLocator.Resolve(ServerIniLocator.ServerKind.Master, ServerIniLocator.Variant.Kr2014),
    RepoRoot.Data("master-zone-routing.json"),
    msg => Console.WriteLine($"{LogTag} {msg}"));
var LoginServerPort = ServerEndpointConfig.LoginPort;

var channelSessions = new System.Collections.Concurrent.ConcurrentDictionary<uint, TridentSessionContext>();
var handedOff = new System.Collections.Concurrent.ConcurrentDictionary<TridentSessionContext, byte>();
var worldStatesReset = accountStore.ResetWorldStates(ChannelLogin.World, ChannelLogin.Island);
Console.WriteLine($"{LogTag} channel start: {worldStatesReset} account(s) still marked logged in set to 0, as the KR LoginServer restart does");

var host = new TridentServerHost
{
    LogTag = LogTag,
    Port = port,
    KeyTablePath = TridentServerHost.DefaultKeyTablePath(),
    SessionsLogIn = true,
    ClientsKeepAlive = true,
    OnSessionClosed = ctx =>
    {
        foreach (var entry in channelSessions)
        {
            if (ReferenceEquals(entry.Value, ctx) && channelSessions.TryRemove(entry))
            {
                if (handedOff.TryRemove(ctx, out _))
                {
                    continue;
                }
                accountStore.TransitionToOffline(entry.Key);
                Console.WriteLine($"{LogTag} {ctx.Remote} account {entry.Key} left the channel without selecting a character -> state 0");
            }
        }
        return Task.CompletedTask;
    },
    OnSessionAccepted = (ctx, sessionCt) =>
    {
        uint? sessionAccountId = null;
        string? sessionUsername = null;
        var heartbeat = new ClientHeartbeat(heartbeatAnswerTimeout);
        _ = RunHeartbeatAsync(ctx, heartbeat, sessionCt);

        ctx.Dispatcher.Register(Opcode.C2S_HEARTBEAT_INIT, async (_, payload, innerCt) =>
        {
            ChannelIntroPacket intro;
            try
            {
                intro = ChannelIntroPacket.DecodePayload(payload.Span);
            }
            catch (InvalidPacketException ex)
            {
                Console.Error.WriteLine($"{LogTag} {ctx.Remote} bad ChannelIntro: {ex.Message}");
                return;
            }
            Console.WriteLine($"{LogTag} {ctx.Remote} ChannelIntro user='{intro.Username}' (pw {intro.Password.Length} chars)");

            var loginGate = ctx.Guard.CheckLogin(intro.Username);
            if (loginGate.LockedOut)
            {
                Console.Error.WriteLine($"{LogTag} {ctx.Remote} ChannelIntro for '{intro.Username}' refused: too many failed logins");
                await Task.Delay(loginGate.Delay, innerCt).ConfigureAwait(false);
                return;
            }

            var versionRefusal = ChannelLogin.CheckVersion(intro.Version, expectedClientVersion);
            if (versionRefusal != ChannelLoginRefusal.None)
            {
                Console.Error.WriteLine($"{LogTag} {ctx.Remote} ChannelIntro user='{intro.Username}' refused: client version {intro.Version}, server {expectedClientVersion} ({versionRefusal}, 0x{(uint)versionRefusal:X})");
                await SendRawFrameAsync(ctx, ChannelLogin.RefusalOpcode, randKey: 0x4D, ChannelLogin.RefusalPayload(versionRefusal), innerCt);
                return;
            }

            var token = ChannelLoginToken.Read(intro.LoginResultToken);
            if (channelSessions.TryGetValue(token.AccountId, out var holder) && !ReferenceEquals(holder, ctx))
            {
                Console.Error.WriteLine($"{LogTag} {ctx.Remote} ChannelIntro account={token.AccountId} already on the channel from {holder.Remote}: refusing the new session and closing the old one");
                await SendRawFrameAsync(ctx, ChannelLogin.RefusalOpcode, randKey: 0x4D, ChannelLogin.RefusalPayload(ChannelLoginRefusal.DuplicateUser), innerCt);
                await holder.Session.DisposeAsync().ConfigureAwait(false);
                return;
            }

            var gameLogin = accountStore.GetGameLogin(token.AccountId);
            var refusal = ChannelLogin.Check(token, gameLogin);
            if (refusal == ChannelLoginRefusal.None && !accountStore.JoinGame(token.AccountId, token.Authcode, ChannelLogin.Island))
            {
                refusal = ChannelLoginRefusal.InvalidAccountState;
            }
            var account = refusal == ChannelLoginRefusal.None ? accountStore.GetAccountById(token.AccountId) : null;
            if (account is null)
            {
                var code = refusal == ChannelLoginRefusal.None ? ChannelLoginRefusal.AccountNotFound : refusal;
                if (gameLogin is not null && gameLogin.AccountId == token.AccountId)
                {
                    accountStore.ResetGameState(token.AccountId);
                }
                Console.Error.WriteLine($"{LogTag} {ctx.Remote} ChannelIntro user='{intro.Username}' account={token.AccountId} refused: {code} ({(uint)code}){(gameLogin is null ? string.Empty : "; account state set to 0")}");
                await Task.Delay(ctx.Guard.LoginFailed(intro.Username), innerCt).ConfigureAwait(false);
                await SendRawFrameAsync(ctx, ChannelLogin.RefusalOpcode, randKey: 0x4D, ChannelLogin.RefusalPayload(code), innerCt);
                return;
            }

            if (!string.Equals(account.Username, intro.Username, StringComparison.OrdinalIgnoreCase))
            {
                Console.WriteLine($"{LogTag} {ctx.Remote} ChannelIntro typed user '{intro.Username}' differs from account {account.AccountId} '{account.Username}'; the lobby authcode decides");
            }

            channelSessions[account.AccountId] = ctx;
            sessionAccountId = account.AccountId;
            sessionUsername = account.Username;
            ctx.Guard.LoginSucceeded(intro.Username);

            foreach (var info in secondPasswords.InfoAtLogin(account.AccountId))
            {
                await SendRawFrameAsync(ctx, info.Opcode, randKey: SecondPasswordRandKey, info.Payload, innerCt);
            }
            var characters = accountStore.GetCharactersForAccount(account.AccountId);
            var hackIndexes = charHackStore.HackIndexes(characters.Select(c => c.CharacterId));
            var slotQuota = tPoseidon.Core.Data.CharacterSlotRules.Quota(slotLimits.For(account.AccountId), characters.Select(c => (int)c.Slot));
            var charListPayload = CharacterListBuilder.Build(characters, itemStore, slotQuota: (byte)slotQuota, padlockState: secondPasswords.StateAtLogin(account.AccountId), itemProperties: item => itemPropertyStore.ForItem(item.ItemUid), hackIndexes: hackIndexes).EncodePayload();
            await SendFrameAsync(ctx, Opcode.CHAR_LIST, randKey: 0xB3, charListPayload, innerCt);
            Console.WriteLine($"{LogTag} {ctx.Remote} sent CHAR_LIST account={account.AccountId} ({charListPayload.Length}B, {characters.Count} chars, slot quota={slotQuota}, limit={slotLimits.For(account.AccountId)})");
            heartbeat.Start();
        });

        ctx.Dispatcher.Register(Opcode.HEARTBEAT_ACK, (_, _, _) =>
        {
            heartbeat.Answered();
            return Task.CompletedTask;
        });

        async Task AnswerTimeCapsuleAsync(string what, Func<uint, TimeCapsuleReply> answer, CancellationToken innerCt)
        {
            if (sessionAccountId is null)
            {
                Console.Error.WriteLine($"{LogTag} {ctx.Remote} {what} before channel-intro auth; dropping");
                return;
            }
            var reply = answer(sessionAccountId.Value);
            await SendRawFrameAsync(ctx, reply.Opcode, randKey: 0x12, reply.Payload, innerCt);
            Console.WriteLine($"{LogTag} {ctx.Remote} {what} answered with 0x{reply.Opcode:X4} ({reply.Payload.Length}B)");
        }

        ctx.Dispatcher.Register(TimeCapsuleFrames.CouponRequest, (_, _, innerCt) =>
            AnswerTimeCapsuleAsync("time capsule coupon count", timeCapsule.CouponCount, innerCt));
        ctx.Dispatcher.Register(TimeCapsuleFrames.ListRequest, (_, _, innerCt) =>
            AnswerTimeCapsuleAsync("time capsule list", timeCapsule.List, innerCt));
        ctx.Dispatcher.Register(TimeCapsuleFrames.IntoRequest, (_, payload, innerCt) =>
        {
            var request = payload.ToArray();
            return AnswerTimeCapsuleAsync("time capsule into", account => timeCapsule.Into(account, request), innerCt);
        });
        ctx.Dispatcher.Register(TimeCapsuleFrames.OutRequest, (_, payload, innerCt) =>
        {
            var request = payload.ToArray();
            return AnswerTimeCapsuleAsync("time capsule out", account => timeCapsule.Out(account, request), innerCt);
        });
        ctx.Dispatcher.Register(TimeCapsuleFrames.CutReasonRequest, (_, payload, _) =>
        {
            if (sessionAccountId is { } account)
            {
                var cleared = timeCapsule.CutReason(account, payload.Span);
                Console.WriteLine($"{LogTag} {ctx.Remote} cut reason report {(cleared ? "stored" : "ignored")}");
            }
            return Task.CompletedTask;
        });
        ctx.Dispatcher.Register(SlotExpansionFrames.CouponQuery, (_, _, innerCt) =>
            AnswerTimeCapsuleAsync("slot coupon count", slotExpansion.CouponCount, innerCt));
        ctx.Dispatcher.Register(SlotExpansionFrames.Request, (_, _, innerCt) =>
            AnswerTimeCapsuleAsync("slot expansion", account =>
                slotExpansion.Add(account, accountStore.GetCharactersForAccount(account).Select(c => (int)c.Slot)), innerCt));
        ctx.Dispatcher.Register(NewAccountService.Request, async (_, payload, innerCt) =>
        {
            var reply = newAccounts.Handle(payload.Span);
            await SendRawFrameAsync(ctx, reply.Opcode, randKey: 0x4D, reply.Payload, innerCt);
            Console.WriteLine($"{LogTag} {ctx.Remote} new id request answered with 0x{reply.Opcode:X4}");
        });

        ctx.Dispatcher.Register(Opcode.C2S_CHAR_CREATE_REQUEST, async (_, payload, innerCt) =>
        {
            async Task SendCreateFailAsync(uint errorCode, string reason)
            {
                Console.Error.WriteLine($"{LogTag} {ctx.Remote} CharCreate failed (0x{errorCode:X3}): {reason}");
                var failPayload = new byte[]
                {
                    (byte)(errorCode & 0xFF),
                    (byte)((errorCode >> 8) & 0xFF),
                    (byte)((errorCode >> 16) & 0xFF),
                    (byte)((errorCode >> 24) & 0xFF),
                };
                await SendFrameAsync(ctx, Opcode.CHAR_CREATE_FAIL, randKey: 0x4D, failPayload, innerCt);
            }

            CharCreateRequestPacket req;
            try
            {
                req = CharCreateRequestPacket.DecodePayload(payload.Span);
            }
            catch (InvalidPacketException ex)
            {
                await SendCreateFailAsync(0x3FB, $"bad CharCreateRequest: {ex.Message}");
                return;
            }

            Console.WriteLine($"{LogTag} {ctx.Remote} CharCreateRequest name='{req.Name}' species={req.SpeciesEnum} ftype={req.FType} stats=[{req.StatA},{req.StatB},{req.StatC},{req.StatD}] hair={req.Hair}");

            const int MaxNameChars = CharCreatedReplyPacket.MaxCharacterNameChars;
            if (string.IsNullOrEmpty(req.Name) || tPoseidon.Core.Common.ClientText.Encoding.GetByteCount(req.Name) > MaxNameChars)
            {
                await SendCreateFailAsync(0x3FB, $"name length {(req.Name is null ? 0 : tPoseidon.Core.Common.ClientText.Encoding.GetByteCount(req.Name))} bytes not in 1..{MaxNameChars}");
                return;
            }

            var validation = req.ValidateRules();
            if (validation is not null)
            {
                await SendCreateFailAsync(0x3FB, $"validator: {validation}");
                return;
            }

            if (sessionAccountId is null)
            {
                Console.Error.WriteLine($"{LogTag} {ctx.Remote} CharCreate before channel-intro auth; closing");
                return;
            }
            var existingChars = accountStore.GetCharactersForAccount(sessionAccountId.Value);

            var usedSlots = existingChars.Select(c => c.Slot).ToHashSet();
            var accountSlotLimit = slotLimits.For(sessionAccountId.Value);
            var freeSlot = existingChars.Count >= accountSlotLimit ? -1 : tPoseidon.Core.Data.CharacterSlotRules.FirstFreeSlot(accountSlotLimit, usedSlots.Select(s => (int)s));
            if (freeSlot < 0)
            {
                await SendCreateFailAsync(0x3FC, $"no free slot (the account is at the limit of {accountSlotLimit} characters)");
                return;
            }
            var freshSlot = (byte)freeSlot;

            var freshCharId = 0x10000001ul + ((ulong)sessionAccountId.Value << 3) + freshSlot;

            var creationRequest = new tPoseidon.Core.Game.Characters.CharacterCreationRequest
            {
                CharacterId = freshCharId,
                OwnerAccountId = sessionAccountId.Value,
                Slot = freshSlot,
                Name = req.Name,
                Species = req.SpeciesEnum,

                FType = (FType)(req.FType + 1),
                Hair = req.Hair,
                GrowthGraph = (req.StatA, req.StatB, req.StatC, req.StatD),
            };

            CharCreationOutcome creationOutcome;
            try
            {
                creationOutcome = characterCreationManager.CreateCharacter(creationRequest);
            }
            catch (InvalidOperationException ex)
            {
                await SendCreateFailAsync(0x3FE, $"persist failed: {ex.Message}");
                return;
            }
            if (!creationOutcome.IsSuccess || creationOutcome.Snapshot is null)
            {
                Console.WriteLine($"{LogTag} {ctx.Remote} char-create rejected: error={creationOutcome.Error}");
                await SendCreateFailAsync((ushort)creationOutcome.Error, $"create failed: {creationOutcome.Error}");
                return;
            }
            var character = creationOutcome.Snapshot.Character;
            Console.WriteLine($"{LogTag} {ctx.Remote} created char {character.Name} (uid=0x{character.CharacterId:X16}, slot={character.Slot})");

            byte[] replyBytes;
            try
            {
                var reply = CharCreatedReplyPacket.FromNewCharacter(character, sessionUsername ?? string.Empty);
                replyBytes = reply.EncodePayload();
            }
            catch (InvalidOperationException ex)
            {
                accountStore.DeleteCharacter(character.CharacterId, character.OwnerAccountId);
                await SendCreateFailAsync(0x3FE, $"reply encode failed: {ex.Message}");
                return;
            }

            await SendFrameAsync(ctx, Opcode.CHAR_CREATED, randKey: 0x4D, replyBytes, innerCt);
            Console.WriteLine($"{LogTag} {ctx.Remote} sent CHAR_CREATED uid=0x{character.CharacterId:X16} slot={character.Slot} (now {existingChars.Count + 1} characters on account)");

            var hex = string.Join(" ", replyBytes[..16].Select(b => $"{b:X2}"));
            Console.WriteLine($"{LogTag}   CHAR_CREATED [0..15]: {hex}");
        });

        ctx.Dispatcher.Register(Opcode.C2S_HEARTBEAT_CHAR_SELECT, async (_, payload, innerCt) =>
        {
            if (payload.Length < 8)
            {
                Console.Error.WriteLine($"{LogTag} {ctx.Remote} ChannelSelect payload too short ({payload.Length}B); dropping");
                return;
            }
            ulong selectedCharUid = 0;
            for (var i = 0; i < 8; i++) selectedCharUid |= (ulong)payload.Span[i] << (i * 8);

            var hex = string.Join(" ", payload.Span.ToArray().Select(b => $"{b:X2}"));
            Console.WriteLine($"{LogTag} {ctx.Remote} ChannelSelect raw payload ({payload.Length}B): {hex} (uid=0x{selectedCharUid:X16})");

            if (sessionAccountId is null)
            {
                Console.Error.WriteLine($"{LogTag} {ctx.Remote} CharSelect before channel-intro auth; closing");
                return;
            }

            var character = accountStore.GetCharacterById(selectedCharUid);
            if (character is null || character.OwnerAccountId != sessionAccountId.Value)
            {
                Console.Error.WriteLine($"{LogTag} {ctx.Remote} CharSelect uid=0x{selectedCharUid:X16} not owned by account {sessionAccountId.Value}; refusing handoff");
                await SendFrameAsync(ctx, Opcode.CHAR_SELECT_FAIL, randKey: 0x4D, new byte[] { 0x04, 0x04, 0x00, 0x00 }, innerCt);
                return;
            }

            if (tPoseidon.Core.Game.Characters.CharacterEntryRules.Refusal(character) is { } enterRefusal)
            {
                Console.Error.WriteLine($"{LogTag} {ctx.Remote} CharSelect uid=0x{selectedCharUid:X16} failure create Client, errResult:{enterRefusal}; refusing handoff");
                await SendFrameAsync(ctx, Opcode.S2C_OP_0002_TBD, randKey: 0x12,
                    new ChannelEnterRefusedPacket { CharacterId = selectedCharUid, Code = enterRefusal }.EncodePayload(), innerCt);
                return;
            }

            var clientIp = ctx.Remote?.Address ?? System.Net.IPAddress.None;
            var (joinIndex, joinCrc) = tPoseidon.Core.Net.Trident.GameJoinReservation.Issue();
            accountStore.TransitionToWorldSelected(sessionAccountId.Value, clientIp, world: ChannelLogin.World, island: ChannelLogin.Island, selectedCharUid: selectedCharUid, loginIndex: joinIndex, loginCrc: joinCrc);
            handedOff[ctx] = 0;

            var sessionToken = accountStore.IssueSessionToken(sessionAccountId.Value, TimeSpan.FromMinutes(5));

            var gameServer = tPoseidon.Core.InterServer.ZoneRoutingConfig.ResolveLoginServer(zoneRouting.Table, character.MapId);
            var gameServerPort = gameServer.GameListenPort;
            var runningBlock = gmBlockStore.LatestRunningBlock(selectedCharUid);
            var handoff = new ChannelHandoffReplyPacket
            {
                BaseBytes = ChannelHandoffReplyPacket.SnapshotBytes,
                SelectedCharUid = selectedCharUid,
                IpAddress = LocalHostIp,
                GamePort = gameServerPort,
                LoginIndex = joinIndex,
                LoginCrc = joinCrc,
                BlockMinutes = GmBlockRules.LoginBlockMinutes(runningBlock),
            };
            if (runningBlock is { } block)
            {
                Console.WriteLine($"{LogTag} {ctx.Remote} uid=0x{selectedCharUid:X16} has a running block: type {block.Type}, {block.MinutesLeft} minute(s) left{(block.Type is >= GmBlockRules.FirstLoginBlockType and <= GmBlockRules.LastLoginBlockType ? string.Empty : " (not a login block type; not sent)")}");
            }
            await SendFrameAsync(ctx, Opcode.CHANNEL_HANDOFF_REPLY, randKey: 0xB3,
                handoff.EncodePayload(), innerCt);

            await SendFrameAsync(ctx, Opcode.CHANNEL_PRE_HANDOFF, randKey: 0x12,
                ChannelPreHandoffPacket.SnapshotDefault.EncodePayload(), innerCt);

            var sessionParam = new SessionParam1Packet
            {
                SelectedCharUid = selectedCharUid,
                IpAddress = LocalHostIp,
                LoginPort = LoginServerPort,
                SessionToken = sessionToken.Value,
            };
            await SendFrameAsync(ctx, Opcode.SESSION_PARAM_1, randKey: 0x4D,
                sessionParam.EncodePayload(), innerCt);

            Console.WriteLine($"{LogTag} {ctx.Remote} sent 3-frame handoff bundle (uid=0x{selectedCharUid:X16}, GameServer={LocalHostIp}:{gameServerPort} ({gameServer.Name} hosts zone {character.MapId}), account={sessionAccountId.Value} state=4 token=0x{sessionToken.Value:X8})");
        });

        ctx.Dispatcher.Register(tPoseidon.Core.Net.Social.SecondPasswordFrames.Envelope, async (_, payload, innerCt) =>
        {
            if (sessionAccountId is null)
            {
                Console.Error.WriteLine($"{LogTag} {ctx.Remote} second password request before channel-intro auth; closing");
                return;
            }
            foreach (var reply in secondPasswords.Handle(sessionAccountId.Value, payload.Span))
            {
                await SendRawFrameAsync(ctx, reply.Opcode, randKey: SecondPasswordRandKey, reply.Payload, innerCt);
            }
        });

        ctx.Dispatcher.Register(Opcode.C2S_CHAR_DELETE, async (_, payload, innerCt) =>
        {
            tPoseidon.Kr2014.Wire.CharDeleteRequestPacket request;
            try
            {
                request = tPoseidon.Kr2014.Wire.CharDeleteRequestPacket.DecodePayload(payload.Span);
            }
            catch (InvalidPacketException ex)
            {
                Console.Error.WriteLine($"{LogTag} {ctx.Remote} bad CharDelete: {ex.Message} payload={Convert.ToHexString(payload.Span)} — sending CHAR_DELETE_FAIL(0x401)");
                await SendFrameAsync(ctx, Opcode.CHAR_DELETE_FAIL, randKey: 0x4D, CharDeleteNotFoundPayload, innerCt);
                return;
            }
            var charId = request.CharacterUid;

            if (sessionAccountId is null)
            {
                Console.Error.WriteLine($"{LogTag} {ctx.Remote} CharDelete before channel-intro auth; closing");
                return;
            }
            Console.WriteLine($"{LogTag} {ctx.Remote} CharDelete request uid=0x{charId:X16} (second password digest {request.SecondPasswordDigest.Length} chars)");
            if (!secondPasswords.PermitsCharacterDelete(sessionAccountId.Value, request.SecondPasswordDigest))
            {
                Console.Error.WriteLine($"{LogTag} {ctx.Remote} CharDelete uid=0x{charId:X16} refused: the second password does not match");
                var refusal = tPoseidon.Core.Net.Social.SecondPasswordFrames.RefusedReply(tPoseidon.Core.Net.Social.SecondPasswordCodes.WrongPassword);
                await SendRawFrameAsync(ctx, refusal.Opcode, randKey: SecondPasswordRandKey, refusal.Payload, innerCt);
                return;
            }
            var snapshot = accountStore.GetCharacterById(charId);
            var deleted = accountStore.DeleteCharacter(charId, sessionAccountId.Value);
            if (deleted && snapshot is not null)
            {
                var clientIp = ctx.Remote is System.Net.IPEndPoint ep ? ep.Address : null;
                deletedCharStore.SoftDelete(charId, sessionAccountId.Value, snapshot.Name, clientIp);
            }
            if (!deleted)
            {
                Console.Error.WriteLine($"{LogTag} {ctx.Remote} CharDelete uid=0x{charId:X16} not found or wrong owner — sending CHAR_DELETE_FAIL(0x401)");
                await SendFrameAsync(ctx, Opcode.CHAR_DELETE_FAIL, randKey: 0x4D, CharDeleteNotFoundPayload, innerCt);
                return;
            }

            Console.WriteLine($"{LogTag} {ctx.Remote} CharDelete uid=0x{charId:X16} OK — sending CHAR_DELETE_OK");
            await SendFrameAsync(ctx, Opcode.CHAR_DELETE_OK, randKey: 0x4D, Array.Empty<byte>(), innerCt);
        });

        ctx.Dispatcher.Register(Opcode.C2S_CHANNEL_CRASH_REPORT, (_, payload, _) =>
        {
            var bytes = payload.ToArray();
            string text;
            try
            {
                text = tPoseidon.Core.Common.ClientText.Encoding.GetString(bytes).TrimEnd('\0');
            }
            catch (System.ArgumentException)
            {
                var sb = new System.Text.StringBuilder(bytes.Length);
                foreach (var b in bytes)
                {
                    if (b == 0) break;
                    if (b is >= 0x20 and < 0x7F) sb.Append((char)b);
                    else if (b is 0x0A or 0x0D) sb.Append((char)b);
                    else sb.Append('?');
                }
                text = sb.ToString();
            }
            Console.WriteLine($"{LogTag} {ctx.Remote} CLIENT CRASH ({payload.Length}B):\n{text}");
            return Task.CompletedTask;
        });

        ctx.Dispatcher.Register(Opcode.C2S_CHANNEL_ANTIDEBUG_TELEMETRY, (_, _, _) => Task.CompletedTask);

        ctx.Dispatcher.Register(Opcode.C2S_SESSION_CONTROL_ACK, async (_, _, innerCt) =>
        {
            var reply = SessionControlFrames.Reply();
            await SendRawFrameAsync(ctx, reply.Opcode, randKey: (byte)Random.Shared.Next(1, 256), reply.Payload, innerCt);
        });

        return Task.CompletedTask;

        static async Task RunHeartbeatAsync(TridentSessionContext c, ClientHeartbeat beat, CancellationToken ct)
        {
            try
            {
                await beat.RunAsync(
                    pingCt => SendFrameAsync(c, Opcode.HEARTBEAT_ACK, randKey: 0x12, Array.Empty<byte>(), pingCt),
                    async () =>
                    {
                        Console.Error.WriteLine($"{LogTag} {c.Remote} heartbeat time over: no 0x07EC answer within {beat.AnswerTimeout.TotalMilliseconds:0}ms; closing");
                        await c.Session.DisposeAsync().ConfigureAwait(false);
                    },
                    () => c.IsConnected,
                    ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex) when (ex is IOException or ObjectDisposedException or System.Net.Sockets.SocketException)
            {
                Console.Error.WriteLine($"{LogTag} {c.Remote} heartbeat stopped: {ex.Message}");
            }
        }

        static Task SendFrameAsync(TridentSessionContext c, Opcode op, byte randKey, byte[] payload, CancellationToken ct)
            => SendRawFrameAsync(c, (ushort)op, randKey, payload, ct);

        static async Task SendRawFrameAsync(TridentSessionContext c, ushort op, byte randKey, byte[] payload, CancellationToken ct)
        {
            var frame = c.Cipher.Encrypt(
                opcode: op,
                sequence: 0,
                randKey: randKey,
                flags: PackingFlags.PayloadEncrypted,
                plaintextPayload: payload,
                session: c.SessionInfo);
            await c.Session.SendAsync(frame, ct).ConfigureAwait(false);
        }
    },
};

using var stopSignal = TridentServerHost.WireCtrlC();

tPoseidon.Core.InterServer.MasterServerClient? masterClient = null;
try
{
    var meshPassword = SiblingIdParser.Parse(kr2014LoginIni?.GetString("MasterServerID") ?? string.Empty).Password;
    masterClient = await tPoseidon.Core.InterServer.MasterServerRegistration.ConnectAndRegisterAsync(
        ServerEndpointConfig.MasterHost,
        ServerEndpointConfig.MasterPort,
        tPoseidon.Core.InterServer.ServerIdentity.Login1,
        msg => Console.WriteLine(msg),
        stopSignal.Token,
        onBrokeredFrame: null,
        password: meshPassword).ConfigureAwait(false);

    if (Environment.GetEnvironmentVariable("MT_CHAR_VIA_MASTER") == "1")
    {
        var routedCharStore = new tPoseidon.Core.InterServer.MasterRoutedCharStore(
            masterClient,
            new PostgresCharStore(pg.DataSource),
            tPoseidon.Core.InterServer.ServerIdentity.Login1.ServerIndex,
            msg => Console.WriteLine($"{LogTag} {msg}"));
        accountStore = new PostgresAccountStore(pg.DataSource, charStore: routedCharStore);
        Console.WriteLine($"{LogTag} char store: master-routed (Pass 4) with PostgresCharStore fallback; accountStore rewrapped to delegate char ops");
    }
    else
    {
        Console.WriteLine($"{LogTag} char store: direct PostgresCharStore via IAccountStore (set MT_CHAR_VIA_MASTER=1 to route via Master)");
    }
}
catch (Exception ex) when (ex is not OperationCanceledException)
{
    Console.Error.WriteLine($"{LogTag} MasterServer registration failed: {ex.Message} — continuing without mesh");
}

var islandHeartbeat = ReportIslandAsync(stopSignal.Token);
try
{
    await host.RunAsync(stopSignal.Token);
    await islandHeartbeat;
}
finally
{
    if (masterClient is not null)
    {
        await masterClient.DisposeAsync().ConfigureAwait(false);
    }
}

async Task ReportIslandAsync(CancellationToken ct)
{
    var interval = TimeSpan.FromSeconds(15);
    using var timer = new PeriodicTimer(interval);
    try
    {
        do
        {
            var users = pg.Registry.CountIslandUsers(ChannelLogin.World, ChannelLogin.Island);
            if (!pg.Registry.ReportIslandUsers(1, ChannelLogin.World, ChannelLogin.Island, users))
            {
                Console.Error.WriteLine($"{LogTag} island heartbeat: no tbl_island row for world {ChannelLogin.World} island {ChannelLogin.Island}");
            }
        }
        while (await timer.WaitForNextTickAsync(ct).ConfigureAwait(false));
    }
    catch (OperationCanceledException)
    {
    }
}
