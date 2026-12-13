using System.Collections.Concurrent;
using System.Text;
using tPoseidon.Core.Common;
using tPoseidon.Core.Data;
using tPoseidon.Core.Game.PvP;
using tPoseidon.Core.InterServer;
using tPoseidon.Core.LibConfig;
using tPoseidon.Core.Net.World;

internal sealed class PvpDuelController : IDisposable
{
    private sealed class ActiveDuel
    {
        public ActiveDuel(PvpDuel duel, byte[] previousModes, ulong matchKey)
        {
            Duel = duel;
            PreviousModes = previousModes;
            MatchKey = matchKey;
        }

        public ulong MatchKey { get; }
        public PvpDuel Duel { get; }
        public byte[] PreviousModes { get; }
        public DateTimeOffset BattleBegan { get; set; }
    }

    private readonly MasterPvp _master;
    private readonly Func<ushort, int> _zoneTypeOf;
    private readonly Func<IReadOnlyCollection<InGameSessionState>> _sessions;
    private readonly Func<InGameSessionState, Task> _reenterLoser;
    private readonly Func<PvpRewardTables> _rewards;
    private readonly GuildGameRewardGranter _granter;
    private readonly Encoding _text;
    private readonly string _logTag;
    private readonly PvpDuelRequests _requests = new();
    private readonly ConcurrentDictionary<ulong, ActiveDuel> _byCharacter = new();
    private readonly ConcurrentDictionary<ulong, PvpRecord> _records = new();
    private long _matchSerial;

    public bool IsPreparing(ulong characterId) =>
        _byCharacter.TryGetValue(characterId, out var active) && active.Duel.Phase == PvpDuelPhase.Prepare;
    private readonly List<ActiveDuel> _duels = new();
    private readonly SemaphoreSlim _sync = new(1, 1);
    private readonly Random _rng = new();
    private DateTimeOffset _lastTick;

    public PvpDuelController(
        MasterPvp master, Func<ushort, int> zoneTypeOf, Func<IReadOnlyCollection<InGameSessionState>> sessions, Func<InGameSessionState, Task> reenterLoser,
        Func<PvpRewardTables> rewards, GuildGameRewardGranter granter, Encoding text, string logTag)
    {
        _rewards = rewards ?? throw new ArgumentNullException(nameof(rewards));
        _granter = granter ?? throw new ArgumentNullException(nameof(granter));
        _master = master ?? throw new ArgumentNullException(nameof(master));
        _zoneTypeOf = zoneTypeOf ?? throw new ArgumentNullException(nameof(zoneTypeOf));
        _sessions = sessions ?? throw new ArgumentNullException(nameof(sessions));
        _reenterLoser = reenterLoser ?? throw new ArgumentNullException(nameof(reenterLoser));
        _text = text ?? throw new ArgumentNullException(nameof(text));
        _logTag = logTag ?? throw new ArgumentNullException(nameof(logTag));
    }

    public void Dispose() => _sync.Dispose();

    public bool HasRecord(ulong characterId) => _records.ContainsKey(characterId);

    public bool MayStrike(InGameSessionState attacker, InGameSessionState victim)
    {
        var attackerDuel = DuelOf(attacker);
        var victimDuel = DuelOf(victim);
        if (attackerDuel is null && victimDuel is null) return true;
        return ReferenceEquals(attackerDuel, victimDuel);
    }

    public void NoteHit(InGameSessionState attacker, long damage)
    {
        if (attacker.Character is not { } character || !_byCharacter.TryGetValue(character.CharacterId, out var active)) return;
        active.Duel.AddHit(character.CharacterId, damage);
    }

    public async Task RequestAsync(InGameSessionState st, ReadOnlyMemory<byte> payload)
    {
        await EnsureLoadedAsync(st).ConfigureAwait(false);
        await RequestLockedAsync(st, payload).ConfigureAwait(false);
    }

    private Task RequestLockedAsync(InGameSessionState st, ReadOnlyMemory<byte> payload) => Locked(async () =>
    {
        if (st.Character is not { } requester || !PvpDuelFrames.TryReadName(payload.Span, _text, out var targetName)) return;
        if (_byCharacter.ContainsKey(requester.CharacterId)) return;
        var target = SessionNamed(targetName);
        if (target?.Character is not { } targetCharacter)
        {
            await SendAsync(st, Opcode.S2C_PVP_DUEL_NO_REQUEST_TARGET, Array.Empty<byte>()).ConfigureAwait(false);
            return;
        }
        if (ReferenceEquals(target, st) || target.MapId != st.MapId) return;
        if (_byCharacter.ContainsKey(targetCharacter.CharacterId))
        {
            await SendAsync(st, Opcode.PVP_DUEL_ANSWER, PvpDuelFrames.Answer(PvpDuelFrames.AnswerBusy, null)).ConfigureAwait(false);
            return;
        }
        _requests.Ask(requester.CharacterId, targetCharacter.CharacterId);
        await SendAsync(target, Opcode.PVP_DUEL_REQUEST, ParticipantOf(st)).ConfigureAwait(false);
        Log($"0x{st.PlayerEntityId:X4} challenges 0x{target.PlayerEntityId:X4}");
    });

    public async Task AnswerAsync(InGameSessionState st, ReadOnlyMemory<byte> payload)
    {
        await EnsureLoadedAsync(st).ConfigureAwait(false);
        await AnswerLockedAsync(st, payload).ConfigureAwait(false);
    }

    private Task AnswerLockedAsync(InGameSessionState st, ReadOnlyMemory<byte> payload) => Locked(async () =>
    {
        if (st.Character is not { } responder || !PvpDuelFrames.TryReadNamedCode(payload.Span, _text, out var requesterName, out var answer)) return;
        var requester = SessionNamed(requesterName);
        if (requester?.Character is not { } requesterCharacter)
        {
            await SendAsync(st, Opcode.S2C_PVP_DUEL_NO_ANSWER_TARGET, Array.Empty<byte>()).ConfigureAwait(false);
            return;
        }
        if (requester.MapId != st.MapId) return;
        var accepted = answer == PvpDuelFrames.AnswerAccepted;
        if (!_requests.Answer(responder.CharacterId, requesterCharacter.CharacterId, accepted)) return;
        await SendAsync(requester, Opcode.PVP_DUEL_ANSWER, PvpDuelFrames.Answer(answer, accepted ? ParticipantOf(st) : null)).ConfigureAwait(false);
        Log($"0x{st.PlayerEntityId:X4} answers 0x{requester.PlayerEntityId:X4} with {answer}");
    });

    public async Task ControlAsync(InGameSessionState st, ReadOnlyMemory<byte> payload)
    {
        if (st.Character is not null && PvpDuelFrames.TryReadNamedCode(payload.Span, _text, out var peerName, out _) && SessionNamed(peerName) is { } peer)
        {
            await EnsureLoadedAsync(st).ConfigureAwait(false);
            await EnsureLoadedAsync(peer).ConfigureAwait(false);
        }
        await ControlLockedAsync(st, payload).ConfigureAwait(false);
    }

    private Task ControlLockedAsync(InGameSessionState st, ReadOnlyMemory<byte> payload) => Locked(async () =>
    {
        if (st.Character is not { } sender || !PvpDuelFrames.TryReadNamedCode(payload.Span, _text, out var targetName, out var code)) return;
        var target = SessionNamed(targetName);
        if (target?.Character is not { } targetCharacter)
        {
            await SendAsync(st, Opcode.S2C_PVP_DUEL_NO_START_TARGET, Array.Empty<byte>()).ConfigureAwait(false);
            return;
        }
        switch (code)
        {
            case PvpDuelFrames.ControlStart:
                await StartAsync(st, sender, target, targetCharacter).ConfigureAwait(false);
                break;
            case PvpDuelFrames.ControlCancel:
                _requests.Cancel(sender.CharacterId, targetCharacter.CharacterId);
                await SendAsync(target, Opcode.PVP_DUEL_CONTROL, PvpDuelFrames.Cancelled()).ConfigureAwait(false);
                break;
        }
    });

    public Task PlayerDiedAsync(InGameSessionState victim) => Locked(async () =>
    {
        if (victim.Character is not { } character || !_byCharacter.TryGetValue(character.CharacterId, out var active)) return;
        await ApplyAsync(active, active.Duel.Died(character.CharacterId), DateTimeOffset.UtcNow).ConfigureAwait(false);
    });

    public Task LeftAsync(InGameSessionState st) => Locked(async () =>
    {
        if (st.Character is not { } character) return;
        _requests.Forget(character.CharacterId);
        if (!_byCharacter.TryGetValue(character.CharacterId, out var active))
        {
            _records.TryRemove(character.CharacterId, out _);
            return;
        }
        await ApplyAsync(active, active.Duel.Left(character.CharacterId), DateTimeOffset.UtcNow).ConfigureAwait(false);
        _records.TryRemove(character.CharacterId, out _);
    });

    public Task EnteredZoneAsync(InGameSessionState st)
    {
        if (st.Character is not null && _zoneTypeOf((ushort)st.MapId) == PkRules.DuelZoneType) Background(() => LoadAsync(st), "ladder load");
        return EnteredZoneLockedAsync(st);
    }

    private Task EnteredZoneLockedAsync(InGameSessionState st) => Locked(async () =>
    {
        if (st.Character is not { } character || !_byCharacter.TryGetValue(character.CharacterId, out var active)) return;
        if (st.MapId == active.Duel.ZoneOf(active.Duel.SeatOf(character.CharacterId))) return;
        await ApplyAsync(active, active.Duel.Left(character.CharacterId), DateTimeOffset.UtcNow).ConfigureAwait(false);
    });

    public Task TickAsync(DateTimeOffset now) => Locked(async () =>
    {
        var elapsed = _lastTick == default ? 0 : (int)Math.Clamp((now - _lastTick).TotalMilliseconds, 0, int.MaxValue);
        _lastTick = now;
        foreach (var active in _duels.ToArray()) await ApplyAsync(active, active.Duel.Tick(elapsed), now).ConfigureAwait(false);
    });

    private async Task StartAsync(InGameSessionState starter, Character sender, InGameSessionState target, Character targetCharacter)
    {
        if (!_requests.Start(sender.CharacterId, targetCharacter.CharacterId)) return;
        if (_byCharacter.ContainsKey(sender.CharacterId) || _byCharacter.ContainsKey(targetCharacter.CharacterId)) return;
        if (starter.MapId != target.MapId || starter.IsDead || target.IsDead) return;
        var duel = new PvpDuel(
            sender.CharacterId, starter.MapId, RecordOf(sender.CharacterId),
            targetCharacter.CharacterId, target.MapId, RecordOf(targetCharacter.CharacterId));
        var active = new ActiveDuel(duel, new[] { starter.PvpMode, target.PvpMode }, (ulong)Interlocked.Increment(ref _matchSerial));
        _duels.Add(active);
        _byCharacter[sender.CharacterId] = active;
        _byCharacter[targetCharacter.CharacterId] = active;
        starter.PvpMode = PvpDuel.Mode;
        target.PvpMode = PvpDuel.Mode;
        await SendAsync(starter, Opcode.S2C_PVP_DUEL_PREPARE, PvpDuelFrames.Prepare(PvpDuel.PrepareMs, targetCharacter.Name, PvpDuel.Mode, _text)).ConfigureAwait(false);
        await SendAsync(target, Opcode.S2C_PVP_DUEL_PREPARE, PvpDuelFrames.Prepare(PvpDuel.PrepareMs, sender.Name, PvpDuel.Mode, _text)).ConfigureAwait(false);
        Log($"duel between 0x{starter.PlayerEntityId:X4} and 0x{target.PlayerEntityId:X4} is preparing");
    }

    private async Task ApplyAsync(ActiveDuel active, IReadOnlyList<PvpDuelEvent> events, DateTimeOffset now)
    {
        foreach (var raised in events)
        {
            switch (raised)
            {
                case PvpDuelBattleBegan:
                    active.BattleBegan = now;
                    for (var seat = 0; seat < PvpDuel.Seats; seat++)
                    {
                        if (SessionOf(active, seat) is { } fighter) await SendAsync(fighter, Opcode.S2C_PVP_DUEL_BATTLE, PvpDuelFrames.Battle(PvpDuel.BattleMs)).ConfigureAwait(false);
                    }
                    Log($"duel of character {active.Duel.CharacterOf(0)} and {active.Duel.CharacterOf(1)} is on");
                    break;
                case PvpDuelPrepareLost lost:
                    if (SessionOf(active, lost.NotifiedSeat) is { } notified && SessionOf(active, lost.LostSeat)?.Character is { } gone)
                    {
                        await SendAsync(notified, Opcode.S2C_PVP_DUEL_CANCELLED, PvpDuelFrames.PrepareLost(gone.Name, _text)).ConfigureAwait(false);
                    }
                    break;
                case PvpDuelFinished finished:
                    await FinishAsync(active, finished.Outcome, now).ConfigureAwait(false);
                    break;
            }
        }
    }

    private async Task FinishAsync(ActiveDuel active, PvpDuelOutcome outcome, DateTimeOffset now)
    {
        _duels.Remove(active);
        for (var seat = 0; seat < PvpDuel.Seats; seat++)
        {
            var characterId = active.Duel.CharacterOf(seat);
            _byCharacter.TryRemove(characterId, out _);
            _requests.Forget(characterId);
        }
        if (!outcome.Cancelled) SubmitMatch(active, outcome, now);
        for (var seat = 0; seat < PvpDuel.Seats; seat++)
        {
            if (SessionOf(active, seat) is not { } fighter) continue;
            fighter.PvpMode = active.PreviousModes[seat];
            if (!outcome.Cancelled) await SendAsync(fighter, Opcode.S2C_PVP_DUEL_RESULT, PvpDuelFrames.Result(outcome.Seats[seat])).ConfigureAwait(false);
            await SendAsync(fighter, Opcode.S2C_PVP_DUEL_END, PvpDuelFrames.End(fighter.PvpMode)).ConfigureAwait(false);
        }
        if (outcome.RevivedSeat is { } revived && SessionOf(active, revived) is { IsDead: true } loser) await _reenterLoser(loser).ConfigureAwait(false);
        RewardWinner(active, outcome);
        Log($"duel of character {active.Duel.CharacterOf(0)} and {active.Duel.CharacterOf(1)} ended (cancelled {outcome.Cancelled})");
    }

    private void SubmitMatch(ActiveDuel active, PvpDuelOutcome outcome, DateTimeOffset now)
    {
        foreach (var seat in outcome.Seats) _records[seat.CharacterId] = seat.Record;
        var match = PvpMatchReports.Match(active.BattleBegan, now);
        var host = PvpMatchReports.Participant(outcome.Seats[0]);
        var guest = PvpMatchReports.Participant(outcome.Seats[1]);
        Background(async () =>
        {
            var stored = await _master.UpdateMatchAsync(match, host, guest, CancellationToken.None).ConfigureAwait(false);
            Log($"match of {host.CharacterId} and {guest.CharacterId} recorded at the master: {stored}");
        }, "match update");
    }

    private void RewardWinner(ActiveDuel active, PvpDuelOutcome outcome)
    {
        if (outcome.WinnerSeat is not { } winnerSeat || SessionOf(active, winnerSeat) is not { Character: { } winnerCharacter } winner) return;
        var characterId = winnerCharacter.CharacterId;
        var zone = (ushort)winner.MapId;
        var sessionIndex = winner.PlayerEntityId;
        Background(() => RewardWinnerAsync(active.MatchKey, characterId, zone, sessionIndex, winnerSeat), "reward");
    }

    private async Task RewardWinnerAsync(ulong matchKey, ulong characterId, ushort zone, ushort sessionIndex, int winnerSeat)
    {
        int random;
        lock (_rng) random = _rng.Next(PvpRewardTables.RandomSpan);
        var rewardItem = _rewards().Pick(random);
        if (rewardItem <= 0 || !_granter.Knows(rewardItem)) return;
        var key = (uint)rewardItem;
        var plan = _granter.Plan(characterId, rewardItem, 1);
        if (plan is null)
        {
            Log($"duel reward: character {characterId} cannot take item {rewardItem}");
            return;
        }
        var header = new PvpRewardHeader(zone, matchKey, characterId, sessionIndex, key, (ushort)winnerSeat);
        var answer = await _master.RewardAsync(new PvpRewardRequest(header, PvpMessages.RewardOperateReason, new[] { plan.Value }), CancellationToken.None).ConfigureAwait(false);
        if (answer is null)
        {
            Log($"duel reward: the master did not answer for character {characterId}");
            return;
        }
        var winner = _sessions().FirstOrDefault(session => session.Character?.CharacterId == characterId);
        var operations = answer.Granted ? _granter.Complete(answer.Operations) : answer.Operations;
        if (!answer.Granted || operations.Count == 0)
        {
            if (winner is not null) await SendAsync(winner, Opcode.S2C_OP_02C5_TBD, PvpDuelFrames.RewardResult(key, false)).ConfigureAwait(false);
            Log($"duel reward: the master cancelled item {rewardItem} for character {characterId}");
            return;
        }
        if (winner is null) return;
        await SendAsync(winner, Opcode.S2C_PRESENT_OPENED, ItemUseFrames.PresentOpened(key, operations)).ConfigureAwait(false);
        for (var given = 0; given < operations.Count; given++)
        {
            foreach (var watcher in _sessions())
            {
                if (watcher.MapId != winner.MapId || watcher.InstanceKey != winner.InstanceKey) continue;
                await SendAsync(watcher, (Opcode)BossGiveItemFrames.GivenOpcode, PvpDuelFrames.RewardMark(winner.PlayerEntityId, key)).ConfigureAwait(false);
            }
        }
        await SendAsync(winner, Opcode.S2C_OP_02C5_TBD, PvpDuelFrames.RewardResult(key, true)).ConfigureAwait(false);
        Log($"duel reward: item {rewardItem} to character {characterId} ({operations.Count} bag operations)");
    }

    private async Task EnsureLoadedAsync(InGameSessionState st)
    {
        if (st.Character is not { } character || _records.ContainsKey(character.CharacterId)) return;
        await LoadAsync(st).ConfigureAwait(false);
    }

    private async Task LoadAsync(InGameSessionState st)
    {
        if (st.Character is not { } character) return;
        var record = await _master.LoadLadderAsync((ushort)st.MapId, character.CharacterId, CancellationToken.None).ConfigureAwait(false);
        if (record is { } loaded)
        {
            _records[character.CharacterId] = loaded;
            return;
        }
        Log($"ladder of character {character.CharacterId} did not load from the master");
    }

    private void Background(Func<Task> job, string what) => _ = Task.Run(async () =>
    {
        try
        {
            await job().ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Log($"{what} failed: {ex.GetType().Name}: {ex.Message}");
        }
    });

    private byte[] ParticipantOf(InGameSessionState st)
    {
        var character = st.Character!;
        var record = RecordOf(character.CharacterId);
        return PvpDuelFrames.Participant(character.Name, st.Stats?.Level ?? character.Level, record, _text);
    }

    private PvpRecord RecordOf(ulong characterId) => _records.TryGetValue(characterId, out var record) ? record : default;

    private ActiveDuel? DuelOf(InGameSessionState st) =>
        st.Character is { } character && _byCharacter.TryGetValue(character.CharacterId, out var active) ? active : null;

    private InGameSessionState? SessionOf(ActiveDuel active, int seat)
    {
        var characterId = active.Duel.CharacterOf(seat);
        return _sessions().FirstOrDefault(session => session.Character?.CharacterId == characterId);
    }

    private InGameSessionState? SessionNamed(string name) =>
        _sessions().FirstOrDefault(session => session.Character is { } character && character.Name == name);

    private void Log(string message) => Console.WriteLine($"{_logTag} [pvp duel] {message}");

    private async Task Locked(Func<Task> action)
    {
        await _sync.WaitAsync().ConfigureAwait(false);
        try
        {
            await action().ConfigureAwait(false);
        }
        finally
        {
            _sync.Release();
        }
    }

    private Task SendAsync(InGameSessionState player, Opcode opcode, byte[] payload)
    {
        byte randKey;
        lock (_rng) randKey = (byte)_rng.Next(1, 256);
        return player.SendFrameAsync(opcode, payload, randKey, default);
    }
}
