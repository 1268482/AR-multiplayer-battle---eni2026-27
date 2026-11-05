using System;
using System.Collections.Generic;
using ARArena.BattleCore.Commands;
using ARArena.BattleCore.Data;
using ARArena.BattleCore.Events;
using ARArena.BattleCore.State;

namespace ARArena.BattleCore.Simulation
{
    public static class BattleResolver
    {
        public static void ResolveRound(
            BattleState state,
            IBattleCommand p1Cmd,
            IBattleCommand p2Cmd,
            List<BattleEvent> log)
        {
            if (state == null) return;

            // 1. Fallback default to BraceCommand on null/timeout
            p1Cmd = p1Cmd ?? new BraceCommand();
            p2Cmd = p2Cmd ?? new BraceCommand();

            // Clear previous bracing flags
            if (state.Players[0].IsActiveCreatureValid) state.Players[0].GetActiveCreature().IsBracing = false;
            if (state.Players[1].IsActiveCreatureValid) state.Players[1].GetActiveCreature().IsBracing = false;
            state.Players[0].TurnSkippedThisRound = false;
            state.Players[1].TurnSkippedThisRound = false;
            state.Players[0].NullifyLethalActiveThisRound = false;
            state.Players[1].NullifyLethalActiveThisRound = false;
            state.Players[0].SkipBurnThisRound = false;
            state.Players[1].SkipBurnThisRound = false;

            // Apply Bracing stance at round start so it protects against faster attackers throughout the round
            if (p1Cmd is BraceCommand && state.Players[0].IsActiveCreatureValid)
                state.Players[0].GetActiveCreature().IsBracing = true;
            if (p2Cmd is BraceCommand && state.Players[1].IsActiveCreatureValid)
                state.Players[1].GetActiveCreature().IsBracing = true;

            // 2. Check Rigid Pop & Player Skill Skip Flags
            CheckAndApplyTurnSkips(state, log);

            // 3. Determine Speed & Initiative (Coin Flip Tiebreak on Equal Speed)
            int p1Speed = state.Players[0].IsActiveCreatureValid ? state.Players[0].GetActiveCreature().BaseSpeed : 0;
            int p2Speed = state.Players[1].IsActiveCreatureValid ? state.Players[1].GetActiveCreature().BaseSpeed : 0;

            int firstPlayer = 0;
            int secondPlayer = 1;

            if (p1Speed > p2Speed)
            {
                firstPlayer = 0;
                secondPlayer = 1;
            }
            else if (p2Speed > p1Speed)
            {
                firstPlayer = 1;
                secondPlayer = 0;
            }
            else
            {
                // Equal speed: coin flip tiebreak using state.RngProvider
                bool coinFlipResult = state.RngProvider(2) == 0;
                firstPlayer = coinFlipResult ? 0 : 1;
                secondPlayer = 1 - firstPlayer;

                log.Add(new BattleEvent(BattleEventType.CoinFlipped, firstPlayer)
                {
                    Message = $"Equal Speed tiebreak! Coin flip won by Player {firstPlayer}."
                });
            }

            // 4. Resolve First Player's Action
            ExecutePlayerAction(state, firstPlayer, secondPlayer, firstPlayer == 0 ? p1Cmd : p2Cmd, secondPlayer == 0 ? p1Cmd : p2Cmd, log);

            // 5. Resolve Second Player's Action (if still alive and not skipped)
            if (state.Players[secondPlayer].IsActiveCreatureValid && state.Players[secondPlayer].GetActiveCreature().IsAlive)
            {
                ExecutePlayerAction(state, secondPlayer, firstPlayer, secondPlayer == 0 ? p1Cmd : p2Cmd, firstPlayer == 0 ? p1Cmd : p2Cmd, log);
            }

            // 6. Turn End Resolution: Burn Ticks, Rigid Pop-Check, Status Durations, Death Checks, Auto-Swaps
            ResolveTurnEnd(state, log);

            // 7. Advance Round Number & Match Timer
            state.RoundNumber++;
            state.MatchTimerSeconds = Math.Max(0f, state.MatchTimerSeconds - state.Config.TurnTimerSeconds);

            // 8. Match End Check
            CheckMatchEndConditions(state, log);
        }

        private static void CheckAndApplyTurnSkips(BattleState state, List<BattleEvent> log)
        {
            for (int p = 0; p < 2; p++)
            {
                ref var player = ref state.Players[p];
                if (!player.IsActiveCreatureValid) continue;
                
                ref var creature = ref player.GetActiveCreature();
                if (!creature.IsAlive) continue;

                bool skipTurn = false;
                string reason = "";

                // Check Rigid pop at 3 stacks
                if (creature.GetStatusStack(StatusType.Rigid) >= 3)
                {
                    creature.SetStatusStack(StatusType.Rigid, 0); // Pop and reset to 0
                    skipTurn = true;
                    reason = "Rigid 3-stack pop";
                }
                else if (player.PendingSkipNextTurn)
                {
                    // Chain into consecutive double-skip if Rigid popped in previous turn
                    player.PendingSkipNextTurn = false;
                    skipTurn = true;
                    reason = "Skip Enemy's Turn player skill";
                }

                if (skipTurn)
                {
                    player.TurnSkippedThisRound = true;
                    log.Add(new BattleEvent(BattleEventType.TurnSkipped, p)
                    {
                        Message = $"Player {p}'s turn is fully SKIPPED due to: {reason}!"
                    });
                }
            }
        }

        private static void ExecutePlayerAction(
            BattleState state,
            int playerIndex,
            int opponentIndex,
            IBattleCommand cmd,
            IBattleCommand opponentCmd,
            List<BattleEvent> log)
        {
            ref var player = ref state.Players[playerIndex];
            if (!player.IsActiveCreatureValid) return;
            ref var creature = ref player.GetActiveCreature();

            if (!creature.IsAlive) return;

            // Skipped turn: No action, no passive magic gain, no status ticks for them
            if (player.TurnSkippedThisRound)
            {
                return;
            }

            if (cmd != null && cmd.IsLegal(state, playerIndex))
            {
                cmd.Execute(state, playerIndex, log);

                if (cmd is UseSkill1Command)
                {
                    bool isFireLeadTurn1 = (creature.Element == ElementType.Fire && player.ActiveIndex == 0 && state.RoundNumber == 1);
                    int attackCount = isFireLeadTurn1 ? 2 : 1; // Fire lead bonus: Double attack on turn 1

                    for (int i = 0; i < attackCount; i++)
                    {
                        DamagePipeline.ResolveAttack(state, playerIndex, opponentIndex, false, false, false, log);
                    }
                }
                else if (cmd is UseSkill3Command)
                {
                    DamagePipeline.ResolveAttack(state, playerIndex, opponentIndex, true, false, false, log);
                }
                else if (cmd is UsePlayerSkillCommand playerCmd)
                {
                    if (playerCmd.SkillType == PlayerSkillType.FreeSkill3)
                    {
                        DamagePipeline.ResolveAttack(state, playerIndex, opponentIndex, true, true, false, log);
                    }
                    else if (playerCmd.SkillType == PlayerSkillType.BraceBreaker)
                    {
                        // Brace Breaker: replaces normal attack.
                        // If enemy used Brace this round, cancel Brace's -50% reduction and land full hit!
                        // If enemy did NOT use Brace, the gamble whiffs and deals 0 damage.
                        ref var opponent = ref state.Players[opponentIndex];
                        bool opponentBraced = opponentCmd is BraceCommand || (opponent.IsActiveCreatureValid && opponent.GetActiveCreature().IsBracing);
                        if (opponentBraced)
                        {
                            DamagePipeline.ResolveAttack(state, playerIndex, opponentIndex, false, false, true, log);
                        }
                        else
                        {
                            log.Add(new BattleEvent(BattleEventType.AttackExecuted, playerIndex)
                            {
                                Message = $"Player {playerIndex}'s Brace Breaker WHIFFED because the opponent did not Brace! Dealt 0 damage."
                            });
                        }
                    }
                }
            }
        }

        private static void ResolveTurnEnd(BattleState state, List<BattleEvent> log)
        {
            for (int p = 0; p < 2; p++)
            {
                ref var player = ref state.Players[p];
                if (!player.IsActiveCreatureValid) continue;
                
                ref var creature = ref player.GetActiveCreature();

                // Skip status ticks if turn was skipped
                if (!player.TurnSkippedThisRound && creature.IsAlive)
                {
                    // Burn Ticks (Barrier absorbs first; skipped if Nullify Lethal protected creature this turn)
                    if (!player.SkipBurnThisRound)
                    {
                        int burnStacks = creature.GetStatusStack(StatusType.Burn);
                        if (burnStacks > 0)
                        {
                            int burnDamage = burnStacks;
                            int absorbed = Math.Min(burnDamage, creature.BarrierPoints);
                            creature.BarrierPoints -= absorbed;
                            burnDamage -= absorbed;

                            creature.CurrentHp = Math.Max(0, creature.CurrentHp - burnDamage);
                            log.Add(new BattleEvent(BattleEventType.DamageDealt, 1 - p)
                            {
                                TargetPlayerIndex = p,
                                Amount = burnDamage,
                                Message = $"Player {p}'s creature took {burnDamage} Burn damage at turn end (Absorbed by Barrier: {absorbed})."
                            });
                        }
                    }
                    else
                    {
                        log.Add(new BattleEvent(BattleEventType.StatusApplied, p)
                        {
                            Message = $"Nullify Lethal active: Burn tick skipped this turn for Player {p}."
                        });
                    }
                }

                // Death Check & Magic Refund (+10) & Auto-Swap
                if (!creature.IsAlive)
                {
                    log.Add(new BattleEvent(BattleEventType.CreatureDied, p)
                    {
                        Message = $"Player {p}'s creature died!"
                    });

                    // Clear statuses on death
                    creature.ClearAllStatuses();

                    // Magic Refund (+10)
                    int refund = Math.Min(state.Config.DeathRefund, state.Config.MaxMagic - player.Magic);
                    player.Magic += refund;
                    log.Add(new BattleEvent(BattleEventType.MagicGained, p)
                    {
                        Amount = refund,
                        Message = $"Player {p} gained +{refund} magic refund on creature death (Total: {player.Magic})."
                    });

                    // Auto-swap to next living creature
                    if (player.SelectNextAliveCreature())
                    {
                        log.Add(new BattleEvent(BattleEventType.CreatureSwapped, p)
                        {
                            Amount = player.ActiveIndex,
                            Message = $"Player {p} auto-swapped to Creature #{player.ActiveIndex}!"
                        });
                    }
                }
            }
        }

        private static void CheckMatchEndConditions(BattleState state, List<BattleEvent> log)
        {
            bool p1HasAlive = state.Players[0].HasAliveCreature;
            bool p2HasAlive = state.Players[1].HasAliveCreature;

            if (!p1HasAlive || !p2HasAlive || state.MatchTimerSeconds <= 0f)
            {
                int winner = -1;
                string reason = "";

                if (p1HasAlive && !p2HasAlive)
                {
                    winner = 0;
                    reason = "Player 2's creatures were all defeated!";
                }
                else if (p2HasAlive && !p1HasAlive)
                {
                    winner = 1;
                    reason = "Player 1's creatures were all defeated!";
                }
                else
                {
                    // Tiebreak: Most creatures alive, then higher total health
                    int p1AliveCount = CountAliveCreatures(ref state.Players[0]);
                    int p2AliveCount = CountAliveCreatures(ref state.Players[1]);

                    if (p1AliveCount > p2AliveCount)
                    {
                        winner = 0;
                        reason = $"Time out! Player 1 had more creatures alive ({p1AliveCount} vs {p2AliveCount}).";
                    }
                    else if (p2AliveCount > p1AliveCount)
                    {
                        winner = 1;
                        reason = $"Time out! Player 2 had more creatures alive ({p2AliveCount} vs {p1AliveCount}).";
                    }
                    else
                    {
                        int p1TotalHp = CalculateTotalHp(ref state.Players[0]);
                        int p2TotalHp = CalculateTotalHp(ref state.Players[1]);

                        if (p1TotalHp >= p2TotalHp)
                        {
                            winner = 0;
                            reason = $"Time out tiebreak! Player 1 had higher total team HP ({p1TotalHp} vs {p2TotalHp}).";
                        }
                        else
                        {
                            winner = 1;
                            reason = $"Time out tiebreak! Player 2 had higher total team HP ({p2TotalHp} vs {p1TotalHp}).";
                        }
                    }
                }

                log.Add(new BattleEvent(BattleEventType.MatchEnded, winner)
                {
                    Message = $"MATCH ENDED! Winner: Player {winner}. Reason: {reason}"
                });
            }
        }

        private static int CountAliveCreatures(ref PlayerState player)
        {
            int count = 0;
            if (player.Creature0.IsAlive) count++;
            if (player.Creature1.IsAlive) count++;
            if (player.Creature2.IsAlive) count++;
            if (player.Creature3.IsAlive) count++;
            return count;
        }

        private static int CalculateTotalHp(ref PlayerState player)
        {
            int total = 0;
            if (player.Creature0.IsAlive) total += player.Creature0.CurrentHp;
            if (player.Creature1.IsAlive) total += player.Creature1.CurrentHp;
            if (player.Creature2.IsAlive) total += player.Creature2.CurrentHp;
            if (player.Creature3.IsAlive) total += player.Creature3.CurrentHp;
            return total;
        }
    }
}
