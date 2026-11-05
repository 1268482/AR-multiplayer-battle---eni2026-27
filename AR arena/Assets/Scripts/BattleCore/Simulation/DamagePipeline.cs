using System;
using System.Collections.Generic;
using ARArena.BattleCore.Data;
using ARArena.BattleCore.Events;
using ARArena.BattleCore.State;

namespace ARArena.BattleCore.Simulation
{
    public static class DamagePipeline
    {
        public static float ResolveAttack(
            BattleState state,
            int attackerIndex,
            int defenderIndex,
            bool isSkill3,
            bool isFreeSkill3,
            bool isBraceBreakerActive,
            List<BattleEvent> log)
        {
            ref var pAttacker = ref state.Players[attackerIndex];
            ref var pDefender = ref state.Players[defenderIndex];
            
            if (!pAttacker.IsActiveCreatureValid || !pDefender.IsActiveCreatureValid) return 0f;

            ref var attacker = ref pAttacker.GetActiveCreature();
            ref var defender = ref pDefender.GetActiveCreature();

            if (!attacker.IsAlive || !defender.IsAlive) return 0f;

            // 1. Calculate Base Effective Attack
            int effectiveAtk = attacker.CalculateEffectiveAtk();

            // 2. Skill Power Multiplier
            float skillPowerMult = isSkill3 ? state.Config.Skill3PowerMult : 1.0f;
            float rawDamage = effectiveAtk * skillPowerMult;

            // 3. Elemental Advantage (Skill 3 only)
            if (isSkill3)
            {
                float elemMult = state.ElementChart.GetMultiplier(attacker.Element, defender.Element);
                rawDamage *= elemMult;
            }

            // 4. Crit Calculation & Poise Overflow Rule
            int totalPoise = attacker.GetStatusStack(StatusType.Poise) + attacker.PoiseExtraStacks;
            int poiseStacks = Math.Min(3, totalPoise);
            int excessPoise = Math.Max(0, totalPoise - 3);

            float critChance = state.Config.BaseCrit + 0.30f * poiseStacks; 
            float effectiveCritMult = state.Config.CritMult + 0.30f * excessPoise; 

            // Use BattleState's injected deterministic RNG provider
            bool isCrit = (state.RngProvider(100) / 100f) < critChance;
            if (isCrit)
            {
                rawDamage *= effectiveCritMult;
            }

            // 5. Defender Brace Check (Brace Breaker cancels -50% reduction)
            bool braceEffective = defender.IsBracing && !isBraceBreakerActive;
            if (braceEffective)
            {
                rawDamage *= state.Config.BraceReduction; // -50% incoming damage
            }

            // 6. Barrier Absorption
            int damageInt = (int)Math.Round(rawDamage);
            int absorbedByBarrier = Math.Min(damageInt, defender.BarrierPoints);
            defender.BarrierPoints -= absorbedByBarrier;
            damageInt -= absorbedByBarrier;

            // 7. Nullify Lethal Check
            bool nullifyLethalActive = pDefender.NullifyLethalActiveThisRound;
            if (nullifyLethalActive && damageInt >= defender.CurrentHp)
            {
                defender.CurrentHp = 1;
                pDefender.SkipBurnThisRound = true;
                log.Add(new BattleEvent(BattleEventType.DamageDealt, attackerIndex)
                {
                    TargetPlayerIndex = defenderIndex,
                    Amount = damageInt,
                    Flag = isCrit,
                    Message = $"Nullify Lethal prevented death of Player {defenderIndex}'s creature! HP set to 1 and Burn skipped this turn."
                });
            }
            else
            {
                defender.CurrentHp = Math.Max(0, defender.CurrentHp - damageInt);
                log.Add(DamageEvent(attackerIndex, defenderIndex, damageInt, isCrit, absorbedByBarrier > 0));
            }

            // 8. Apply Signature Statuses if Skill 3 (and NOT Free Skill-3)
            if (isSkill3 && !isFreeSkill3)
            {
                ApplySignatureStatus(state, attackerIndex, defenderIndex, ref attacker, ref defender, log);
            }

            return damageInt;
        }

        private static void ApplySignatureStatus(BattleState state, int attackerIndex, int defenderIndex, ref CreatureState attacker, ref CreatureState defender, List<BattleEvent> log)
        {
            switch (attacker.Element)
            {
                case ElementType.Fire:
                    defender.AddStatusStack(StatusType.Burn, 1);
                    log.Add(BattleEvent.CreateStatus(attackerIndex, defenderIndex, StatusType.Burn, 1));
                    break;

                case ElementType.Plant:
                    defender.AddStatusStack(StatusType.Petrify, 1);
                    log.Add(BattleEvent.CreateStatus(attackerIndex, defenderIndex, StatusType.Petrify, 1));
                    break;

                case ElementType.Wind:
                    int poiseStacksGained = 1;
                    bool isLeadCreature = (state.Players[attackerIndex].ActiveIndex == 0);
                    if (isLeadCreature && attacker.GetStatusStack(StatusType.Poise) == 0 && attacker.PoiseExtraStacks == 0)
                    {
                        poiseStacksGained = 2; // Wind lead bonus
                    }

                    int currentPoise = attacker.GetStatusStack(StatusType.Poise);
                    if (currentPoise + poiseStacksGained > 3)
                    {
                        int excess = (currentPoise + poiseStacksGained) - 3;
                        attacker.SetStatusStack(StatusType.Poise, 3);
                        attacker.PoiseExtraStacks += excess;
                    }
                    else
                    {
                        attacker.AddStatusStack(StatusType.Poise, poiseStacksGained);
                    }

                    attacker.SetStatusStack(StatusType.Burn, 0);
                    attacker.SetStatusStack(StatusType.Petrify, 0);

                    log.Add(BattleEvent.CreateStatus(attackerIndex, attackerIndex, StatusType.Poise, poiseStacksGained));
                    log.Add(new BattleEvent(BattleEventType.StatusRemoved, attackerIndex) { Message = $"Wind cleansed Burn & Petrify from self." });
                    break;

                case ElementType.Stone:
                    attacker.AddStatusStack(StatusType.Barrier, 1);
                    attacker.BarrierPoints += 8;
                    defender.AddStatusStack(StatusType.Rigid, 1);

                    log.Add(BattleEvent.CreateStatus(attackerIndex, attackerIndex, StatusType.Barrier, 1));
                    log.Add(BattleEvent.CreateStatus(attackerIndex, defenderIndex, StatusType.Rigid, 1));
                    break;
            }
        }

        private static BattleEvent DamageEvent(int attacker, int defender, float damage, bool isCrit, bool absorbedByBarrier)
        {
            return new BattleEvent(BattleEventType.DamageDealt, attacker)
            {
                TargetPlayerIndex = defender,
                Amount = damage,
                Flag = isCrit,
                Message = $"Player {attacker} dealt {damage} damage to Player {defender} (Crit: {isCrit}, Barrier Absorbed: {absorbedByBarrier})"
            };
        }
    }
}
