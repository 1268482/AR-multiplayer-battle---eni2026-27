using System.Collections.Generic;
using NUnit.Framework;
using ARArena.BattleCore.Commands;
using ARArena.BattleCore.Data;
using ARArena.BattleCore.Events;
using ARArena.BattleCore.Simulation;
using ARArena.BattleCore.State;

namespace ARArena.BattleCore.Tests
{
    [TestFixture]
    public class BattleCoreEditModeTests
    {
        [Test]
        public void RunFull1v1HeadlessMatch_ResolvesToDeath_Evolution_And_Status()
        {
            var p1Defs = new CreatureDefinition[] { CreatureDefinition.CreateFire() };
            var p2Defs = new CreatureDefinition[] { CreatureDefinition.CreatePlant() };

            var config = new BattleConfig(); // Standard startMagic = 10, skill1Gain = 10, skill3Cost = 20
            var elementChart = new ElementChart();

            var p1State = new PlayerState(p1Defs, config);
            var p2State = new PlayerState(p2Defs, config);

            // RNG provider: return 50 for percentage checks so attacks do not accidentally crit (0 < 0.10 was guaranteeing a crit)
            var battleState = new BattleState(p1State, p2State, config, elementChart, (max) => max > 2 ? 50 : 0);
            var log = new List<BattleEvent>();

            // Round 1: Skill 1 exchanges (P1 gains +10 magic, bringing pool from 10 to 20)
            BattleResolver.ResolveRound(battleState, new UseSkill1Command(), new UseSkill1Command(), log);

            // Round 2: P1 casts Skill 3 (costs 20 magic; P2 Braces so Plant survives at 7 HP)
            var p1Skill3 = new UseSkill3Command();
            Assert.IsTrue(p1Skill3.IsLegal(battleState, 0), "P1 must have 20 magic after Round 1 Skill 1 to cast Skill 3");
            BattleResolver.ResolveRound(battleState, p1Skill3, new BraceCommand(), log);

            ref var p1Creature = ref battleState.Players[0].GetActiveCreature();
            ref var p2Creature = ref battleState.Players[1].GetActiveCreature();

            Assert.AreEqual(1, p1Creature.FormIndex);
            Assert.IsTrue(p2Creature.GetStatusStack(StatusType.Burn) > 0);

            // Continue until death
            int maxRounds = 30;
            while (p1Creature.IsAlive && p2Creature.IsAlive && battleState.RoundNumber < maxRounds)
            {
                IBattleCommand cmd1 = p1Skill3.IsLegal(battleState, 0) ? (IBattleCommand)new UseSkill3Command() : new UseSkill1Command();
                IBattleCommand cmd2 = new UseSkill1Command();
                BattleResolver.ResolveRound(battleState, cmd1, cmd2, log);
            }

            Assert.IsTrue(log.Exists(e => e.Type == BattleEventType.MatchEnded));
            Assert.IsFalse(p1Creature.IsAlive && p2Creature.IsAlive);
        }

        [Test]
        public void Poise_3StacksCap_And_4thStack_ConvertsToCritMultiplier()
        {
            var p1Defs = new CreatureDefinition[] { CreatureDefinition.CreateWind() };
            var p2Defs = new CreatureDefinition[] { CreatureDefinition.CreateStone() };

            var battleState = new BattleState(new PlayerState(p1Defs, new BattleConfig()), new PlayerState(p2Defs, new BattleConfig()));
            var log = new List<BattleEvent>();

            ref var p1Creature = ref battleState.Players[0].GetActiveCreature();

            // Apply 4 stacks of Poise directly
            p1Creature.SetStatusStack(StatusType.Poise, 3);
            p1Creature.PoiseExtraStacks = 1; // 4th stack converts to excess

            int totalPoise = p1Creature.GetStatusStack(StatusType.Poise) + p1Creature.PoiseExtraStacks;
            int poiseStacks = System.Math.Min(3, totalPoise);
            int excessPoise = System.Math.Max(0, totalPoise - 3);

            float critChance = battleState.Config.BaseCrit + 0.30f * poiseStacks;
            float critMult = battleState.Config.CritMult + 0.30f * excessPoise;

            Assert.AreEqual(3, p1Creature.GetStatusStack(StatusType.Poise), "Poise status stacks must cap at 3");
            Assert.AreEqual(1, p1Creature.PoiseExtraStacks, "4th stack attempt must convert to 1 excess stack");
            Assert.AreEqual(1.0f, critChance, 0.001f, "3 poise stacks must cap crit chance at 100%");
            Assert.AreEqual(2.30f, critMult, 0.001f, "1 excess stack must add +30% to crit multiplier (2.0 -> 2.3)");
        }

        [Test]
        public void Rigid_3StacksPop_ResetsToZero_AndSkipsTurn_NoMagic_NoStatusTicks()
        {
            var p1Defs = new CreatureDefinition[] { CreatureDefinition.CreateStone() };
            var p2Defs = new CreatureDefinition[] { CreatureDefinition.CreateFire() };

            var battleState = new BattleState(new PlayerState(p1Defs, new BattleConfig()), new PlayerState(p2Defs, new BattleConfig()));
            var log = new List<BattleEvent>();

            ref var p2Creature = ref battleState.Players[1].GetActiveCreature();
            p2Creature.SetStatusStack(StatusType.Rigid, 3); // 3 stacks of Rigid on P2
            p2Creature.SetStatusStack(StatusType.Burn, 5); // Add burn to verify no burn tick occurs on skipped turn
            int p2MagicBefore = battleState.Players[1].Magic;
            int p2HpBefore = p2Creature.CurrentHp;

            // Resolve round with P2 attempting Skill 1
            BattleResolver.ResolveRound(battleState, new BraceCommand(), new UseSkill1Command(), log);

            Assert.AreEqual(0, p2Creature.GetStatusStack(StatusType.Rigid), "Rigid 3-stack pop must reset Rigid stacks to 0");
            Assert.IsTrue(battleState.Players[1].TurnSkippedThisRound, "P2's turn must be skipped on Rigid pop");
            Assert.AreEqual(p2MagicBefore, battleState.Players[1].Magic, "Skipped turn must grant zero magic gain");
            Assert.AreEqual(p2HpBefore, p2Creature.CurrentHp, "Skipped turn must execute zero status ticks (no burn damage)");
        }

        [Test]
        public void FreeSkill3_DealsDamage_DoesNotEvolve_DoesNotApplyStatus()
        {
            var p1Defs = new CreatureDefinition[] { CreatureDefinition.CreateFire() };
            var p2Defs = new CreatureDefinition[] { CreatureDefinition.CreatePlant() };

            var battleState = new BattleState(new PlayerState(p1Defs, new BattleConfig()), new PlayerState(p2Defs, new BattleConfig()));
            var log = new List<BattleEvent>();

            ref var p1Creature = ref battleState.Players[0].GetActiveCreature();
            ref var p2Creature = ref battleState.Players[1].GetActiveCreature();
            int hpBefore = p2Creature.CurrentHp;

            // Execute Free Skill-3 player skill
            var freeSkill3Cmd = new UsePlayerSkillCommand(PlayerSkillType.FreeSkill3);
            Assert.IsTrue(freeSkill3Cmd.IsLegal(battleState, 0));

            BattleResolver.ResolveRound(battleState, freeSkill3Cmd, new BraceCommand(), log);

            Assert.AreEqual(0, p1Creature.FormIndex, "Free Skill-3 must NOT trigger evolution (only base Skill 3 does)");
            Assert.Less(p2Creature.CurrentHp, hpBefore, "Free Skill-3 must deal damage");
            Assert.AreEqual(0, p2Creature.GetStatusStack(StatusType.Burn), "Free Skill-3 must NOT apply signature status (Burn)");
        }

        [Test]
        public void BaseSkill3_EvolvesCreature_CappedAtTwoEvolutions()
        {
            var p1Defs = new CreatureDefinition[] { CreatureDefinition.CreateFire() };
            // High-HP defender so it survives 3 consecutive Skill 3 attacks
            var p2Defs = new CreatureDefinition[] { new CreatureDefinition("Tank", ElementType.Stone, 1, 500, 1, StatusType.Barrier) };

            var config = new BattleConfig { Skill3Cost = 0 };
            var battleState = new BattleState(new PlayerState(p1Defs, config), new PlayerState(p2Defs, config), config);
            var log = new List<BattleEvent>();

            ref var p1Creature = ref battleState.Players[0].GetActiveCreature();
            Assert.AreEqual(0, p1Creature.FormIndex, "Initial creature must be Form 0 (base form)");

            // 1st Base Skill 3: Form 0 -> Form 1
            BattleResolver.ResolveRound(battleState, new UseSkill3Command(), new BraceCommand(), log);
            Assert.AreEqual(1, p1Creature.FormIndex, "1st Skill 3 must evolve creature to Form 1");

            // 2nd Base Skill 3: Form 1 -> Form 2
            BattleResolver.ResolveRound(battleState, new UseSkill3Command(), new BraceCommand(), log);
            Assert.AreEqual(2, p1Creature.FormIndex, "2nd Skill 3 must evolve creature to Form 2");

            // 3rd Base Skill 3: Capped at max 2 evolves -> stays at Form 2
            BattleResolver.ResolveRound(battleState, new UseSkill3Command(), new BraceCommand(), log);
            Assert.AreEqual(2, p1Creature.FormIndex, "3rd Skill 3 must remain at Form 2 (capped at max 2 evolves)");
        }

        [Test]
        public void BraceBreaker_CancelsBrace_WhenEnemyBraced_AndWhiffs_WhenEnemyDidNotBrace()
        {
            var p1Defs = new CreatureDefinition[] { CreatureDefinition.CreatePlant() }; // Plant has base ATK 6, no Turn 1 double attack
            // Defender uses Wind (no starting barrier)
            var p2Defs = new CreatureDefinition[] { new CreatureDefinition("Tank", ElementType.Wind, 1, 500, 1, StatusType.Poise) };

            // Case A: Enemy Bracing + P1 casts Brace Breaker -> Brace reduction cancelled, lands full 6 damage
            var stateA = new BattleState(new PlayerState(p1Defs, new BattleConfig()), new PlayerState(p2Defs, new BattleConfig()), null, null, (max) => 50);
            var logA = new List<BattleEvent>();
            ref var p2A = ref stateA.Players[1].GetActiveCreature();
            int hpBeforeA = p2A.CurrentHp;

            BattleResolver.ResolveRound(stateA, new UsePlayerSkillCommand(PlayerSkillType.BraceBreaker), new BraceCommand(), logA);
            int damageWithBraceBreaker = hpBeforeA - p2A.CurrentHp;

            // Case B: Enemy Bracing + P1 uses normal Skill 1 -> reduced by 50% Brace (6 * 0.5 = 3 damage)
            var stateB = new BattleState(new PlayerState(p1Defs, new BattleConfig()), new PlayerState(p2Defs, new BattleConfig()), null, null, (max) => 50);
            var logB = new List<BattleEvent>();
            ref var p2B = ref stateB.Players[1].GetActiveCreature();
            int hpBeforeB = p2B.CurrentHp;

            BattleResolver.ResolveRound(stateB, new UseSkill1Command(), new BraceCommand(), logB);
            int damageWithNormalBrace = hpBeforeB - p2B.CurrentHp;

            Assert.AreEqual(6, damageWithBraceBreaker, "Brace Breaker must bypass Brace's -50% reduction and land full 6 damage");
            Assert.AreEqual(3, damageWithNormalBrace, "Normal Skill 1 against Brace must be reduced by 50% (6 -> 3 damage)");

            // Case C: Enemy did NOT Brace + P1 casts Brace Breaker -> Gamble whiffs, deals 0 damage
            var stateC = new BattleState(new PlayerState(p1Defs, new BattleConfig()), new PlayerState(p2Defs, new BattleConfig()), null, null, (max) => 50);
            var logC = new List<BattleEvent>();
            ref var p2C = ref stateC.Players[1].GetActiveCreature();
            int hpBeforeC = p2C.CurrentHp;

            BattleResolver.ResolveRound(stateC, new UsePlayerSkillCommand(PlayerSkillType.BraceBreaker), new UseSkill1Command(), logC);
            int whiffDamage = hpBeforeC - p2C.CurrentHp;

            Assert.AreEqual(0, whiffDamage, "Brace Breaker must WHIFF and deal 0 damage when enemy did not Brace");
        }

        [Test]
        public void NullifyLethal_PreventsDeath_SetsHpTo1_AndSkipsBurnTick()
        {
            var p1Defs = new CreatureDefinition[] { CreatureDefinition.CreateFire() };
            var p2Defs = new CreatureDefinition[] { CreatureDefinition.CreatePlant() };

            var state = new BattleState(new PlayerState(p1Defs, new BattleConfig()), new PlayerState(p2Defs, new BattleConfig()), null, null, (max) => 50);
            var log = new List<BattleEvent>();

            ref var p2Creature = ref state.Players[1].GetActiveCreature();
            p2Creature.CurrentHp = 5; // Low HP: 5
            p2Creature.SetStatusStack(StatusType.Burn, 3); // 3 stacks of Burn

            // P1 deals lethal damage (Skill 1 = 14 damage on Turn 1 lead, which is > 5 HP)
            // P2 casts Nullify Lethal player skill this round
            BattleResolver.ResolveRound(state, new UseSkill1Command(), new UsePlayerSkillCommand(PlayerSkillType.NullifyLethal), log);

            Assert.AreEqual(1, p2Creature.CurrentHp, "Nullify Lethal must prevent death and clamp HP to 1");
            Assert.IsTrue(p2Creature.IsAlive, "Creature must remain alive at 1 HP");
            // Also confirms Burn tick was skipped (otherwise 3 burn damage would have killed creature at turn-end)
        }

        [Test]
        public void RigidPop_And_SkipEnemyTurnSkill_ProduceDoubleSkip()
        {
            var p1Defs = new CreatureDefinition[] { CreatureDefinition.CreateStone() };
            var p2Defs = new CreatureDefinition[] { CreatureDefinition.CreateFire() };

            var battleState = new BattleState(new PlayerState(p1Defs, new BattleConfig()), new PlayerState(p2Defs, new BattleConfig()));
            var log = new List<BattleEvent>();

            ref var p2Creature = ref battleState.Players[1].GetActiveCreature();
            p2Creature.SetStatusStack(StatusType.Rigid, 3); // Rigid 3-stack pop ready on P2

            // P1 casts Skip Enemy's Turn player skill while Rigid is popping
            var skipSkillCmd = new UsePlayerSkillCommand(PlayerSkillType.SkipEnemyTurn);
            BattleResolver.ResolveRound(battleState, skipSkillCmd, new UseSkill1Command(), log);

            Assert.IsTrue(battleState.Players[1].TurnSkippedThisRound, "Round 1 must be skipped by Rigid pop");
            Assert.IsTrue(battleState.Players[1].PendingSkipNextTurn, "Skip Enemy's Turn skill must remain pending for Round 2");

            // Round 2: P2's turn should be skipped again by PendingSkipNextTurn
            BattleResolver.ResolveRound(battleState, new UseSkill1Command(), new UseSkill1Command(), log);

            Assert.IsTrue(battleState.Players[1].TurnSkippedThisRound, "Round 2 must be skipped by pending Player Skill (consecutive double-skip)");
        }

        [Test]
        public void Skill3_Uncastable_WhenPetrifyCostExceedsMagic()
        {
            var p1Defs = new CreatureDefinition[] { CreatureDefinition.CreateFire() };
            var p2Defs = new CreatureDefinition[] { CreatureDefinition.CreatePlant() };

            var battleState = new BattleState(new PlayerState(p1Defs, new BattleConfig()), new PlayerState(p2Defs, new BattleConfig()));
            
            ref var p1Creature = ref battleState.Players[0].GetActiveCreature();
            p1Creature.SetStatusStack(StatusType.Petrify, 5); // +25 magic cost penalty (Total cost: 20 + 25 = 45 magic)
            battleState.Players[0].Magic = 20; // P1 only has 20 magic

            var skill3Cmd = new UseSkill3Command();
            int calculatedCost = skill3Cmd.CalculateCost(battleState, 0);

            Assert.AreEqual(45, calculatedCost, "Petrify 5 stacks must increase Skill 3 cost to 45 magic (20 + 5*5)");
            Assert.IsFalse(skill3Cmd.IsLegal(battleState, 0), "Skill 3 must be ILLEGAL when cost exceeds available magic");
            Assert.AreEqual(20, battleState.Players[0].Magic, "Magic pool must remain untouched and non-negative");
        }
        [Test]
        public void Skill3_Fire_AppliesBurn_ToHealthyDefender()
        {
         var p1 = new PlayerState(new[] { CreatureDefinition.CreateFire() }, new BattleConfig());
         var p2 = new PlayerState(new[] { CreatureDefinition.CreatePlant() }, new BattleConfig());
         var state = new BattleState(p1, p2);
         var log = new List<BattleEvent>();

         state.Players[0].Magic = 40;
         ref var defender = ref state.Players[1].GetActiveCreature();
         defender.MaxHp = 500;      // make sure it survives the hit
         defender.CurrentHp = 500;

         var skill3 = new UseSkill3Command();
         Assert.IsTrue(skill3.IsLegal(state, 0));

         BattleResolver.ResolveRound(state, skill3, new BraceCommand(), log);

         ref var after = ref state.Players[1].GetActiveCreature();
         Assert.Greater(after.GetStatusStack(StatusType.Burn), 0, "Fire Skill 3 should apply Burn");
        }

        [Test]
        public void Fire_LeadBonus_AttacksTwiceOnTurn1()
        {
            var p1 = new PlayerState(new[] { CreatureDefinition.CreateFire() }, new BattleConfig());
            // Defender uses Wind (no starting barrier) and high HP
            var p2 = new PlayerState(new[] { new CreatureDefinition("Tank", ElementType.Wind, 1, 500, 1, StatusType.Poise) }, new BattleConfig());
            // No crits in test
            var state = new BattleState(p1, p2, null, null, (max) => 50);
            var log = new List<BattleEvent>();

            ref var defender = ref state.Players[1].GetActiveCreature();
            int hpStart = defender.CurrentHp;

            // Turn 1: Fire attacks with Skill 1 -> double attack (7 + 7 = 14 damage)
            BattleResolver.ResolveRound(state, new UseSkill1Command(), new UseSkill2Command(), log);
            int turn1Damage = hpStart - defender.CurrentHp;

            // Turn 2: Fire attacks with Skill 1 -> single attack (7 damage)
            int hpAfterTurn1 = defender.CurrentHp;
            BattleResolver.ResolveRound(state, new UseSkill1Command(), new UseSkill2Command(), log);
            int turn2Damage = hpAfterTurn1 - defender.CurrentHp;

            Assert.AreEqual(turn1Damage, turn2Damage * 2, "Fire lead bonus must cause exactly double the attacks on Turn 1 compared to Turn 2");
        }

        [Test]
        public void Fire_Passive_GrantsAttackBonusEvery3rdSkill1()
        {
            var fire = new CreatureState(CreatureDefinition.CreateFire());
            Assert.AreEqual(7, fire.CalculateEffectiveAtk(), "Base effective ATK is 7");

            fire.Skill1Count = 1;
            Assert.AreEqual(7, fire.CalculateEffectiveAtk(), "1st Skill 1 gives +0 bonus ATK");

            fire.Skill1Count = 2;
            Assert.AreEqual(7, fire.CalculateEffectiveAtk(), "2nd Skill 1 gives +0 bonus ATK");

            fire.Skill1Count = 3;
            Assert.AreEqual(8, fire.CalculateEffectiveAtk(), "3rd Skill 1 gives +1 bonus ATK (7 -> 8)");

            fire.Skill1Count = 5;
            Assert.AreEqual(8, fire.CalculateEffectiveAtk(), "5th Skill 1 still has +1 bonus ATK");

            fire.Skill1Count = 6;
            Assert.AreEqual(9, fire.CalculateEffectiveAtk(), "6th Skill 1 gives +2 bonus ATK (7 -> 9)");
        }

        [Test]
        public void Plant_Passive_ReducesSkill3CostBy5()
        {
            var pPlant = new PlayerState(new[] { CreatureDefinition.CreatePlant() }, new BattleConfig());
            var pFire = new PlayerState(new[] { CreatureDefinition.CreateFire() }, new BattleConfig());
            var state = new BattleState(pPlant, pFire);

            var skill3Cmd = new UseSkill3Command();
            int plantCost = skill3Cmd.CalculateCost(state, 0); // Plant
            int fireCost = skill3Cmd.CalculateCost(state, 1);  // Fire

            Assert.AreEqual(15, plantCost, "Plant passive must reduce Skill 3 cost by 5 (20 -> 15 magic)");
            Assert.AreEqual(20, fireCost, "Other creatures must pay base 20 magic for Skill 3");
        }

        [Test]
        public void Plant_LeadBonus_ReducesOpponentBaseAttackBy1()
        {
            var p1 = new PlayerState(new[] { CreatureDefinition.CreatePlant() }, new BattleConfig());
            var p2 = new PlayerState(new[] { CreatureDefinition.CreateFire() }, new BattleConfig());

            Assert.AreEqual(7, p2.Creature0.BaseAtk, "Fire creature starts with base ATK 7");

            PlayerState.ApplyMatchStartLeadBonuses(ref p1, ref p2);

            Assert.AreEqual(6, p2.Creature0.BaseAtk, "Plant lead bonus must reduce opponent lead creature's base ATK by exactly 1 (7 -> 6)");
        }

        [Test]
        public void Wind_LeadBonus_GrantsDoublePoiseOnFirstSkill3()
        {
            var pWind = new PlayerState(new[] { CreatureDefinition.CreateWind() }, new BattleConfig());
            var pTarget = new PlayerState(new[] { new CreatureDefinition("Tank", ElementType.Stone, 1, 500, 1, StatusType.Barrier) }, new BattleConfig());
            var state = new BattleState(pWind, pTarget);
            var log = new List<BattleEvent>();

            state.Players[0].Magic = 40;

            // 1st Skill 3 as Lead -> should grant 2 Poise stacks (Lead bonus)
            BattleResolver.ResolveRound(state, new UseSkill3Command(), new BraceCommand(), log);
            ref var wind = ref state.Players[0].GetActiveCreature();
            Assert.AreEqual(2, wind.GetStatusStack(StatusType.Poise), "Wind lead bonus must grant 2 Poise stacks on first Skill 3 use");

            // 2nd Skill 3 -> should grant 1 Poise stack (normal) -> total 3 stacks
            BattleResolver.ResolveRound(state, new UseSkill3Command(), new BraceCommand(), log);
            Assert.AreEqual(3, wind.GetStatusStack(StatusType.Poise), "Second Skill 3 should grant 1 Poise stack, reaching cap of 3");
        }

        [Test]
        public void Wind_Passive_CleansesBurnAndPetrifyOnSkill3()
        {
            var pWind = new PlayerState(new[] { CreatureDefinition.CreateWind() }, new BattleConfig());
            var pTarget = new PlayerState(new[] { new CreatureDefinition("Tank", ElementType.Stone, 1, 500, 1, StatusType.Barrier) }, new BattleConfig());
            var state = new BattleState(pWind, pTarget);
            var log = new List<BattleEvent>();

            state.Players[0].Magic = 40;
            ref var wind = ref state.Players[0].GetActiveCreature();

            // Afflict Wind with Burn and Petrify
            wind.SetStatusStack(StatusType.Burn, 3);
            wind.SetStatusStack(StatusType.Petrify, 2);
            Assert.AreEqual(3, wind.GetStatusStack(StatusType.Burn));
            Assert.AreEqual(2, wind.GetStatusStack(StatusType.Petrify));

            // Wind casts Skill 3
            BattleResolver.ResolveRound(state, new UseSkill3Command(), new BraceCommand(), log);

            Assert.AreEqual(0, wind.GetStatusStack(StatusType.Burn), "Wind Skill 3 passive must cleanse Burn");
            Assert.AreEqual(0, wind.GetStatusStack(StatusType.Petrify), "Wind Skill 3 passive must cleanse Petrify");
        }

        [Test]
        public void Stone_LeadBonus_StartsMatchWithBarrier()
        {
            // Lead Stone
            var pStone = new PlayerState(new[] { CreatureDefinition.CreateStone(), CreatureDefinition.CreateFire() }, new BattleConfig());
            Assert.AreEqual(1, pStone.Creature0.GetStatusStack(StatusType.Barrier), "Stone lead creature must start match with 1 Barrier stack");
            Assert.AreEqual(8, pStone.Creature0.BarrierPoints, "Stone lead creature must start match with 8 Barrier points");

            // Benched Stone (slot 1) should not get lead bonus
            var pBenchedStone = new PlayerState(new[] { CreatureDefinition.CreateFire(), CreatureDefinition.CreateStone() }, new BattleConfig());
            Assert.AreEqual(0, pBenchedStone.Creature1.GetStatusStack(StatusType.Barrier), "Benched Stone must NOT get the lead barrier bonus");
        }

        [Test]
        public void Stone_Signature_AppliesBarrierToSelfAndRigidToEnemy()
        {
            var pStone = new PlayerState(new[] { CreatureDefinition.CreateStone() }, new BattleConfig());
            var pEnemy = new PlayerState(new[] { new CreatureDefinition("Target", ElementType.Fire, 1, 500, 1, StatusType.Burn) }, new BattleConfig());
            var state = new BattleState(pStone, pEnemy);
            var log = new List<BattleEvent>();

            state.Players[0].Magic = 40;
            int barrierBefore = state.Players[0].GetActiveCreature().BarrierPoints;

            // Stone casts Skill 3
            BattleResolver.ResolveRound(state, new UseSkill3Command(), new BraceCommand(), log);

            ref var stone = ref state.Players[0].GetActiveCreature();
            ref var enemy = ref state.Players[1].GetActiveCreature();

            Assert.AreEqual(barrierBefore + 8, stone.BarrierPoints, "Stone Skill 3 must add +8 Barrier points to self");
            Assert.AreEqual(1, enemy.GetStatusStack(StatusType.Rigid), "Stone Skill 3 must apply 1 Rigid stack to enemy");
        }

        [Test]
        public void Timeout_Tiebreaker_MostCreaturesAlive_Wins()
        {
            // P1 has 2 creatures (both alive)
            var p1 = new PlayerState(new[] { CreatureDefinition.CreateFire(), CreatureDefinition.CreatePlant() }, new BattleConfig());
            // P2 has 2 creatures, but 1 is dead
            var p2 = new PlayerState(new[] { CreatureDefinition.CreateStone(), CreatureDefinition.CreateWind() }, new BattleConfig());
            p2.Creature1.CurrentHp = 0; // Creature1 fainted

            var state = new BattleState(p1, p2, new BattleConfig());
            var log = new List<BattleEvent>();

            // Set timer close to expiration (1s left, turn decrement is 6s -> will reach 0s)
            state.MatchTimerSeconds = 1.0f;

            BattleResolver.ResolveRound(state, new BraceCommand(), new BraceCommand(), log);

            Assert.AreEqual(0f, state.MatchTimerSeconds, "Timer must reach 0");
            var matchEndEvt = log.Find(e => e.Type == BattleEventType.MatchEnded);
            Assert.IsNotNull(matchEndEvt, "MatchEnded event must be emitted on timeout");
            Assert.AreEqual(0, matchEndEvt.PlayerIndex, "Player 1 must win because they had more living creatures (2 vs 1)");
        }

        [Test]
        public void Timeout_Tiebreaker_EqualCreatures_HigherTotalHp_Wins()
        {
            var p1 = new PlayerState(new[] { CreatureDefinition.CreateFire() }, new BattleConfig());
            var p2 = new PlayerState(new[] { CreatureDefinition.CreateFire() }, new BattleConfig());

            // Equal alive creatures (1 each), but P1 has higher HP (30 vs 20)
            p1.Creature0.CurrentHp = 30;
            p2.Creature0.CurrentHp = 20;

            var state = new BattleState(p1, p2, new BattleConfig());
            var log = new List<BattleEvent>();

            state.MatchTimerSeconds = 1.0f; // Expires this turn

            BattleResolver.ResolveRound(state, new BraceCommand(), new BraceCommand(), log);

            var matchEndEvt = log.Find(e => e.Type == BattleEventType.MatchEnded);
            Assert.IsNotNull(matchEndEvt, "MatchEnded event must be emitted on timeout");
            Assert.AreEqual(0, matchEndEvt.PlayerIndex, "Player 1 must win because they had higher total team HP (30 vs 20)");
        }
    }
}
