using tPoseidon.Core.Data;
using tPoseidon.Core.Game.Monsters;
using tPoseidon.Core.LibConfig;

namespace tPoseidon.Core.Game.Combat;

public readonly record struct PlayerMeleeAttacker(
    ushort EntityId,
    ushort TargetEntityId,
    ushort X,
    ushort Y,
    long Ap,
    long Ac,
    long Lk,
    DateTimeOffset NextSwingAt,
    int CriticalBonus = 0,
    IReadOnlyList<int>? ElementAttack = null,
    int Level = 0);

public sealed class PlayerMeleeTicker
{
    private readonly MonsterManager _monsters;
    private readonly IMonsterParamLookup _catalog;
    private readonly Random _rng;
    private readonly Dictionary<ushort, byte> _armedByAttacker = new();

    public PlayerMeleeTicker(MonsterManager monsters, IMonsterParamLookup catalog, Random? rng = null)
    {
        ArgumentNullException.ThrowIfNull(monsters);
        ArgumentNullException.ThrowIfNull(catalog);
        _monsters = monsters;
        _catalog = catalog;
        _rng = rng ?? new Random();
    }

    public const double HardenedShare = 0.5;

    public IReadOnlyList<PlayerStrike> Tick(
        IReadOnlyList<PlayerMeleeAttacker> attackers, DateTimeOffset now, Func<ushort, bool>? halvesHits = null, Func<ushort, bool>? defenceParalysed = null,
        Func<MonsterEntity, ushort, Skills.Effects.IncomingHit, Skills.Effects.IncomingHit>? intercept = null,
        Func<ushort, bool>? holdsCriticalShield = null)
    {
        ArgumentNullException.ThrowIfNull(attackers);
        if (attackers.Count == 0) return Array.Empty<PlayerStrike>();

        var strikes = new List<PlayerStrike>();
        foreach (var attacker in attackers)
        {
            if (attacker.TargetEntityId == 0 || attacker.NextSwingAt > now) continue;
            var monster = _monsters.Get(attacker.TargetEntityId);
            if (monster is null || monster.IsDead) continue;
            var definition = _catalog.GetById(monster.MonsterParamId);
            if (Skills.SkillActions.RefusesNormalAttack(monster, definition)) continue;

            _armedByAttacker.TryGetValue(attacker.EntityId, out var armed);
            var criticalsCancelled = CriticalShield.Cancels(holdsCriticalShield?.Invoke(monster.EntityId) == true, attacker.Level, monster.Level);
            var outcome = MeleeResolution.PlayerAgainstMonster(
                attacker.Ap,
                attacker.Ac,
                attacker.Lk,
                armed,
                (definition?.DpLv ?? 0) + monster.StatDelta(MonsterStat.Dp),
                (definition?.HvLv ?? 0) + monster.StatDelta(MonsterStat.Hv),
                (definition?.LkLv ?? 0) + monster.StatDelta(MonsterStat.Lk),
                monster.CurrentHp,
                _rng,
                attacker.CriticalBonus,
                defenceParalysed?.Invoke(monster.EntityId) == true,
                criticalsCancelled);
            _armedByAttacker[attacker.EntityId] = outcome.ArmedNext;
            if (monster.Guarded) outcome = outcome with { Damage = 0, Result = MeleeResolution.ResultBlock };
            var elementMask = 0;
            long absorbed = 0;
            if (outcome.Damage > 0 && definition is not null && (criticalsCancelled || armed != MeleeResolution.ResultCritical))
            {
                var elemental = ElementalAttack.Apply(
                    outcome.Damage,
                    attacker.ElementAttack ?? Array.Empty<int>(),
                    element => Skills.SkillActions.ResistOf(definition, element) - monster.ResistLoss(element),
                    definition.PhysicalR - monster.ResistLoss(Skills.SkillActions.NoElement));
                outcome = outcome with { Damage = elemental.Damage };
                elementMask = elemental.ElementMask;
                absorbed = elemental.Absorbed;
            }
            if (outcome.Damage > 0 && halvesHits?.Invoke(monster.EntityId) == true)
            {
                var halved = (long)(outcome.Damage * HardenedShare);
                outcome = outcome with
                {
                    Damage = halved,
                    Result = (byte)((outcome.Result & MeleeResolution.ResultKindMask)
                        | (halved >= monster.CurrentHp ? MeleeResolution.ResultFinishingFlag : 0)),
                };
            }

            ushort guardLeft = 0;
            if (intercept is not null)
            {
                var incoming = new Skills.Effects.IncomingHit(
                    outcome.Damage, Skills.Effects.IncomingHits.BasicAttackType, outcome.Result & MeleeResolution.ResultKindMask, Skills.SkillActions.NoElement, 0);
                var received = intercept(monster, attacker.EntityId, incoming);
                if (received != incoming)
                {
                    outcome = outcome with
                    {
                        Damage = received.Damage,
                        Result = (byte)(received.Kind | (received.Damage >= monster.CurrentHp ? MeleeResolution.ResultFinishingFlag : 0)),
                    };
                    if (received.Kind == Skills.Effects.IncomingHits.KindBlockedByGuard) guardLeft = received.Extra;
                }
            }

            var (targetX, targetY) = monster.GetInterpolatedPosition(now);
            monster.Absorb(absorbed);
            var hpBefore = monster.CurrentHp;
            monster.AddAttacker(attacker.EntityId);
            if (monster.Boss is not null && definition is not null)
            {
                BossMeleeTally.Record(monster, outcome.Damage, attacker.ElementAttack ?? Array.Empty<int>(), definition);
            }
            monster.ApplyDamage(outcome.Damage);
            strikes.Add(new PlayerStrike(
                AttackerEntityId: attacker.EntityId,
                TargetEntityId: monster.EntityId,
                AttackerX: attacker.X,
                AttackerY: attacker.Y,
                TargetX: targetX,
                TargetY: targetY,
                Damage: outcome.Damage,
                MobHpAfter: monster.CurrentHp, MobBars: monster.HpBarsField, MobBoss: MonsterVampiricHeal.IsBossFlagged(monster.Atype),
                HitFlags: 0,
                HitKind: outcome.Result,
                ElementMask: elementMask,
                Killed: monster.IsDead,
                NextSwingAtUtc: now,
                MonsterParamId: monster.MonsterParamId,
                MobMaxHp: monster.MaxHp,
                MobHpBefore: hpBefore,
                GuardLeft: guardLeft));
        }
        return strikes;
    }
}
