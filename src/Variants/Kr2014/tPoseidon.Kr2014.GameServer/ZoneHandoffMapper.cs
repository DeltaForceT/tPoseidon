using System.Collections.Concurrent;
using tPoseidon.Core.Data;
using tPoseidon.Core.Game.Characters;
using tPoseidon.Core.Game.Drilling;
using tPoseidon.Core.Game.Missions;
using tPoseidon.Core.Game.Party;
using tPoseidon.Core.Game.Skills.Effects;
using tPoseidon.Core.InterServer;
using tPoseidon.Core.LibConfig;

internal sealed record ZoneHandoffStores(
    EffectHandoff Effects,
    DisguiseHandoff Disguises,
    SurpriseSpotHandoff Spots,
    ConcurrentDictionary<ulong, CrazyDrillCarry> Crazy,
    ConcurrentDictionary<ulong, ushort> FiestaReturn,
    ConcurrentDictionary<ulong, MissionRun> Missions,
    PartyFollowResumes FollowResumes,
    tPoseidon.Core.Game.Skills.CooldownHandoff Cooldowns,
    tPoseidon.Core.Game.SoulSeed.SoulSeedHandoff SoulSeeds);

internal sealed record ZoneHandoffApplied(int EffectsRestored, int EffectsListed, bool MissionRestored, bool MissionListed);

internal static class ZoneHandoffMapper
{
    public static CarriedZoneState Capture(InGameSessionState player, ushort fiestaReturnZone, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(player);
        var crazy = player.Crazy.Carry(now);
        return new CarriedZoneState
        {
            LeftAtUnixMs = now.ToUnixTimeMilliseconds(),
            SourceEntityId = player.PlayerEntityId,
            Effects = player.Effects.Snapshot().Where(EffectHandoff.Carries).Select(ToCarried).ToArray(),
            DisguiseShownType = player.Disguise.Disguised && !player.Disguise.WearsDress ? player.Disguise.ShownType : null,
            SurpriseSpot = player.SurpriseSpot is { } spot
                ? new CarriedSurpriseSpot(spot.ItemId, spot.Zone, spot.X, spot.Y, spot.EndsAt.ToUnixTimeMilliseconds(), spot.IsTreasure, spot.CreviceFound)
                : null,
            Crazy = new CarriedCrazyGauge(crazy.Active, crazy.DrillId, crazy.RemainingMs, crazy.HalfMs, crazy.QuarterMs, crazy.HalfPending, crazy.QuarterPending, crazy.LastPending, crazy.Gauge),
            FiestaReturnZone = fiestaReturnZone,
            Mission = player.Mission is { } run
                ? new CarriedMissionRun(
                    run.Mission.Id, run.ReturnMap, run.ReturnX, run.ReturnY, (byte)run.Phase, run.WaveIndex,
                    run.EndsAt.ToUnixTimeMilliseconds(), run.ExitAt.ToUnixTimeMilliseconds(), run.Result, run.WaveMonsters.ToArray())
                : null,
            FollowResume = player.PartyFollow is { } following && following.PortalPendingUntil > now
                ? new CarriedFollowResume(following.TargetCharacterId, following.PortalPendingUntil.ToUnixTimeMilliseconds())
                : null,
            Cooldowns = player.Cooldowns.Snapshot().Select(running => new CarriedCooldown(running.SkillId, running.Elapsed, running.Total)).ToArray(),
            SoulSeed = player.Seed.Carry() is { } seed
                ? new CarriedSoulSeed(seed.Counters, seed.Buff.Group, seed.Buff.MillisecondsLeft, seed.Buff.Stacks, seed.Buff.Values)
                : null,
        };
    }

    public static ZoneHandoffApplied Apply(CarriedZoneState state, ulong characterId, ZoneHandoffStores stores, MissionTables missions)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(stores);
        ArgumentNullException.ThrowIfNull(missions);
        var leftAt = DateTimeOffset.FromUnixTimeMilliseconds(state.LeftAtUnixMs);
        var restored = state.Effects.Select(FromCarried).Where(effect => effect is not null).Select(effect => effect!).ToArray();
        if (restored.Length > 0) stores.Effects.Store(characterId, state.SourceEntityId, restored, leftAt);
        stores.Cooldowns.Store(characterId, state.Cooldowns.Select(carried => (carried.SkillId, carried.ElapsedMs, carried.TotalMs)).ToArray(), leftAt);
        if (state.SoulSeed is { } seed)
        {
            stores.SoulSeeds.Store(
                characterId,
                new tPoseidon.Core.Game.SoulSeed.SoulSeedCarry(
                    seed.Counters,
                    new tPoseidon.Core.Game.SoulSeed.SoulSeedBuff(seed.BuffGroup, seed.BuffMillisecondsLeft, seed.BuffStacks, seed.BuffValues)),
                leftAt);
        }
        if (state.DisguiseShownType is { } shown) stores.Disguises.StoreShown(characterId, shown, leftAt);
        if (state.SurpriseSpot is { } spot)
        {
            stores.Spots.Store(characterId, new SurpriseSpot(spot.ItemId, spot.Zone, spot.X, spot.Y, DateTimeOffset.FromUnixTimeMilliseconds(spot.EndsAtUnixMs), spot.Treasure) { CreviceFound = spot.CreviceFound }, leftAt);
        }
        if (state.Crazy is { } crazy)
        {
            stores.Crazy[characterId] = new CrazyDrillCarry(crazy.Active, crazy.DrillId, crazy.RemainingMs, crazy.HalfMs, crazy.QuarterMs, crazy.HalfPending, crazy.QuarterPending, crazy.LastPending, crazy.Gauge);
        }
        if (state.FiestaReturnZone != 0) stores.FiestaReturn[characterId] = state.FiestaReturnZone;
        var missionRestored = false;
        if (state.Mission is { } carriedMission
            && missions.Missions.TryGetValue(carriedMission.MissionId, out var mission)
            && missions.Waves.TryGetValue(mission.MonsterTable, out var waves))
        {
            stores.Missions[characterId] = MissionRun.Restore(
                mission, waves, carriedMission.ReturnMap, carriedMission.ReturnX, carriedMission.ReturnY,
                (MissionPhase)carriedMission.Phase, carriedMission.WaveIndex,
                DateTimeOffset.FromUnixTimeMilliseconds(carriedMission.EndsAtUnixMs), DateTimeOffset.FromUnixTimeMilliseconds(carriedMission.ExitAtUnixMs),
                carriedMission.Result, carriedMission.WaveMonsters);
            missionRestored = true;
        }
        if (state.FollowResume is { } resume)
        {
            stores.FollowResumes.Remember(characterId, resume.LeaderCharacterId, DateTimeOffset.FromUnixTimeMilliseconds(resume.UntilUnixMs));
        }
        return new ZoneHandoffApplied(restored.Length, state.Effects.Count, missionRestored, state.Mission is not null);
    }

    private static CarriedEffect ToCarried(SkillEffect effect) => new(
        effect.Kind.ActionId, effect.SkillId, effect.EsClass, effect.CasterEntityId, effect.Amount, effect.Flat, effect.Extra,
        effect.SecondAmount, effect.ThirdAmount, effect.TailFloat, effect.TailStrings, effect.Charges, effect.Slow, effect.SetSpeed,
        effect.Threshold, effect.Magnitude, effect.TickMs, effect.RemainingMs, (byte)effect.Mode, effect.ResistDeltas, effect.FixedDeltas,
        effect.Action is { } action
            ? new CarriedActionRow(action.Table, action.Level, action.Columns.Select(column => (column.Key, column.Value)).ToArray())
            : null);

    private static SkillEffect? FromCarried(CarriedEffect carried)
    {
        if (SkillEffectKinds.Find(carried.ActionId) is not { } kind) return null;
        return new SkillEffect
        {
            ObjectId = 0,
            Kind = kind,
            SkillId = carried.SkillId,
            EsClass = carried.EsClass,
            CasterEntityId = carried.CasterEntityId,
            OwnerEntityId = 0,
            Amount = carried.Amount,
            Flat = carried.Flat,
            Extra = carried.Extra,
            SecondAmount = carried.SecondAmount,
            ThirdAmount = carried.ThirdAmount,
            TailFloat = carried.TailFloat,
            TailStrings = carried.TailStrings,
            Charges = carried.Charges,
            Slow = carried.Slow,
            SetSpeed = carried.SetSpeed,
            Threshold = carried.Threshold,
            Magnitude = carried.Magnitude,
            TickMs = carried.TickMs,
            DurationMs = carried.RemainingMs,
            Mode = (SkillEffectMode)carried.Mode,
            ResistDeltas = carried.ResistDeltas,
            FixedDeltas = carried.FixedDeltas,
            Action = carried.Action is { } row
                ? new SkillTableRow { Table = row.Table, Level = row.Level, Columns = row.Columns.ToDictionary(column => column.Column, column => column.Value) }
                : null,
        };
    }
}
