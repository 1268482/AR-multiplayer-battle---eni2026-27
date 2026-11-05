using System;
using Fusion;
using ARArena.BattleCore.Data;

namespace ARArena.BattleCore.State
{
    // 19 words: Element(1), BaseAtk(1), BaseHp(1), BaseSpeed(1), SignatureStatus(1),
    //            CurrentHp(1), MaxHp(1), FormIndex(1), BarrierPoints(1),
    //            Skill1Count(1), Skill2Stacks(1), Skill3UsesLeft(1), PoiseExtraStacks(1),
    //            StatusBurn(1), StatusPetrify(1), StatusPoise(1), StatusBarrier(1), StatusRigid(1),
    //            IsBracing(1)
    [NetworkStructWeaved(19)]
    public struct CreatureState : INetworkStruct
    {
        public ElementType Element;
        public int BaseAtk;
        public int BaseHp;
        public int BaseSpeed;
        public StatusType SignatureStatus;

        public int CurrentHp;
        public int MaxHp;
        public int FormIndex; // 0 = base, 1 = 1st evolution, 2 = 2nd evolution
        public int BarrierPoints;

        public int Skill1Count; // Tracks Skill 1 uses
        public int Skill2Stacks; // Buff: +2 ATK per stack
        public int Skill3UsesLeft; // Capped at 3

        public int PoiseExtraStacks; // Crit overflow excess stacks
        
        public int StatusBurn;
        public int StatusPetrify;
        public int StatusPoise;
        public int StatusBarrier;
        public int StatusRigid;

        public NetworkBool IsBracing;
        public NetworkBool IsAlive => CurrentHp > 0;

        public CreatureState(CreatureDefinition definition)
        {
            Element = definition.Element;
            BaseAtk = definition.BaseAtk;
            BaseHp = definition.BaseHp;
            BaseSpeed = definition.BaseSpeed;
            SignatureStatus = definition.SignatureStatus;

            MaxHp = definition.BaseHp;
            CurrentHp = definition.BaseHp;
            FormIndex = 0;
            Skill3UsesLeft = 3;
            BarrierPoints = 0;
            Skill1Count = 0;
            Skill2Stacks = 0;
            PoiseExtraStacks = 0;

            StatusBurn = 0;
            StatusPetrify = 0;
            StatusPoise = 0;
            StatusBarrier = 0;
            StatusRigid = 0;
            IsBracing = false;
        }

        public int GetStatusStack(StatusType status)
        {
            switch (status)
            {
                case StatusType.Burn: return StatusBurn;
                case StatusType.Petrify: return StatusPetrify;
                case StatusType.Poise: return StatusPoise;
                case StatusType.Barrier: return StatusBarrier;
                case StatusType.Rigid: return StatusRigid;
                default: return 0;
            }
        }

        public void SetStatusStack(StatusType status, int count)
        {
            int safeCount = Math.Max(0, count);
            switch (status)
            {
                case StatusType.Burn: StatusBurn = safeCount; break;
                case StatusType.Petrify: StatusPetrify = safeCount; break;
                case StatusType.Poise: StatusPoise = safeCount; break;
                case StatusType.Barrier: StatusBarrier = safeCount; break;
                case StatusType.Rigid: StatusRigid = safeCount; break;
            }
        }

        public void AddStatusStack(StatusType status, int count)
        {
            SetStatusStack(status, GetStatusStack(status) + count);
        }

        public void ClearAllStatuses()
        {
            StatusBurn = 0;
            StatusPetrify = 0;
            StatusPoise = 0;
            StatusBarrier = 0;
            StatusRigid = 0;
            BarrierPoints = 0;
            PoiseExtraStacks = 0;
        }

        public int CalculateEffectiveAtk()
        {
            int skill2Bonus = Skill2Stacks * 2;
            int firePassiveBonus = (Element == ElementType.Fire) ? (Skill1Count / 3) : 0;
            int rawAtk = BaseAtk + skill2Bonus + firePassiveBonus;
            return (int)Math.Round(rawAtk * (1.0f + FormIndex * 1.0f));
        }

        public void Evolve(BattleConfig config)
        {
            if (FormIndex >= 2) return;
            FormIndex++;
            int hpIncrease = (int)Math.Round(BaseHp * config.HpPerEvolve);
            MaxHp += hpIncrease;
            CurrentHp += hpIncrease;
        }
    }

    // 86 words: 4×CreatureState(4×19=76) + ActiveIndex(1) + Magic(1)
    //           + UsedFreeSkill3(1) + UsedNullifyLethal(1) + UsedSkipEnemyTurn(1) + UsedBraceBreaker(1)
    //           + TurnSkippedThisRound(1) + PendingSkipNextTurn(1) + NullifyLethalActiveThisRound(1) + SkipBurnThisRound(1)
    [NetworkStructWeaved(86)]
    public struct PlayerState : INetworkStruct
    {
        public CreatureState Creature0;
        public CreatureState Creature1;
        public CreatureState Creature2;
        public CreatureState Creature3;

        public int ActiveIndex;
        public int Magic;

        public NetworkBool UsedFreeSkill3;
        public NetworkBool UsedNullifyLethal;
        public NetworkBool UsedSkipEnemyTurn;
        public NetworkBool UsedBraceBreaker;

        public NetworkBool TurnSkippedThisRound;
        public NetworkBool PendingSkipNextTurn;
        public NetworkBool NullifyLethalActiveThisRound;
        public NetworkBool SkipBurnThisRound;

        public NetworkBool IsActiveCreatureValid => ActiveIndex >= 0 && ActiveIndex < 4;

        public bool HasAliveCreature
        {
            get
            {
                return Creature0.IsAlive || Creature1.IsAlive || Creature2.IsAlive || Creature3.IsAlive;
            }
        }

        public PlayerState(CreatureDefinition[] creatureDefs, BattleConfig config)
        {
            Creature0 = creatureDefs.Length > 0 && creatureDefs[0] != null ? new CreatureState(creatureDefs[0]) : default;
            Creature1 = creatureDefs.Length > 1 && creatureDefs[1] != null ? new CreatureState(creatureDefs[1]) : default;
            Creature2 = creatureDefs.Length > 2 && creatureDefs[2] != null ? new CreatureState(creatureDefs[2]) : default;
            Creature3 = creatureDefs.Length > 3 && creatureDefs[3] != null ? new CreatureState(creatureDefs[3]) : default;

            ActiveIndex = 0;
            Magic = config.StartMagic;

            UsedFreeSkill3 = false;
            UsedNullifyLethal = false;
            UsedSkipEnemyTurn = false;
            UsedBraceBreaker = false;

            TurnSkippedThisRound = false;
            PendingSkipNextTurn = false;
            NullifyLethalActiveThisRound = false;
            SkipBurnThisRound = false;

            // Apply Stone lead bonus
            if (Creature0.Element == ElementType.Stone)
            {
                Creature0.AddStatusStack(StatusType.Barrier, 1);
                Creature0.BarrierPoints += 8;
            }
        }

        public bool SelectNextAliveCreature()
        {
            if (Creature0.IsAlive) { ActiveIndex = 0; return true; }
            if (Creature1.IsAlive) { ActiveIndex = 1; return true; }
            if (Creature2.IsAlive) { ActiveIndex = 2; return true; }
            if (Creature3.IsAlive) { ActiveIndex = 3; return true; }
            return false;
        }

        public bool GetSkillUsed(PlayerSkillType type)
        {
            switch (type)
            {
                case PlayerSkillType.FreeSkill3: return UsedFreeSkill3;
                case PlayerSkillType.NullifyLethal: return UsedNullifyLethal;
                case PlayerSkillType.SkipEnemyTurn: return UsedSkipEnemyTurn;
                case PlayerSkillType.BraceBreaker: return UsedBraceBreaker;
                default: return false;
            }
        }

        public void SetSkillUsed(PlayerSkillType type, bool value)
        {
            switch (type)
            {
                case PlayerSkillType.FreeSkill3: UsedFreeSkill3 = value; break;
                case PlayerSkillType.NullifyLethal: UsedNullifyLethal = value; break;
                case PlayerSkillType.SkipEnemyTurn: UsedSkipEnemyTurn = value; break;
                case PlayerSkillType.BraceBreaker: UsedBraceBreaker = value; break;
            }
        }

        public static void ApplyMatchStartLeadBonuses(ref PlayerState p1, ref PlayerState p2)
        {
            // Plant lead bonus: Reduces enemy lead creature's base attack by 1 at match start
            if (p1.Creature0.Element == ElementType.Plant)
                p2.Creature0.BaseAtk = Math.Max(1, p2.Creature0.BaseAtk - 1);
            if (p2.Creature0.Element == ElementType.Plant)
                p1.Creature0.BaseAtk = Math.Max(1, p1.Creature0.BaseAtk - 1);
        }
    }

    public static class PlayerStateExtensions
    {
        public static ref CreatureState GetCreature(this ref PlayerState player, int index)
        {
            switch (index)
            {
                case 0: return ref player.Creature0;
                case 1: return ref player.Creature1;
                case 2: return ref player.Creature2;
                case 3: return ref player.Creature3;
                default: throw new IndexOutOfRangeException();
            }
        }

        public static ref CreatureState GetActiveCreature(this ref PlayerState player)
        {
            return ref player.GetCreature(player.ActiveIndex);
        }
    }

    public class BattleState
    {
        public PlayerState[] Players = new PlayerState[2];
        public int RoundNumber { get; set; }
        public float MatchTimerSeconds { get; set; }
        
        // Use an external RNG callback or deterministic hash for tests/standalone.
        // In Fusion, this will be wired to a tick-based seed.
        public Func<int, int> RngProvider { get; set; }
        
        public BattleConfig Config { get; set; }
        public ElementChart ElementChart { get; set; }

        public BattleState(PlayerState p1, PlayerState p2, BattleConfig config = null, ElementChart chart = null, Func<int, int> rngProvider = null)
        {
            Players[0] = p1;
            Players[1] = p2;
            RoundNumber = 1;
            Config = config ?? new BattleConfig();
            ElementChart = chart ?? new ElementChart();
            MatchTimerSeconds = Config.MatchTimerSeconds;
            
            // Default RNG if none provided (unit-test path)
            if (rngProvider == null)
            {
                var rng = new Random(1337);
                RngProvider = (max) => rng.Next(max);
            }
            else
            {
                RngProvider = rngProvider;
            }

            // NOTE: Lead bonuses are NOT applied here.
            // In the networked game they are applied exactly once in NetworkBattleManager.StartBattle().
            // In unit tests, callers are responsible for applying them to the initial PlayerState before constructing BattleState.
        }
    }
}
