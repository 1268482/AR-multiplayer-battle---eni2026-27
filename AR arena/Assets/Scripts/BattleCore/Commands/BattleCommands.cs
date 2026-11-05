using System;
using System.Collections.Generic;
using ARArena.BattleCore.Data;
using ARArena.BattleCore.Events;
using ARArena.BattleCore.State;

namespace ARArena.BattleCore.Commands
{
    public interface IBattleCommand
    {
        bool IsLegal(BattleState state, int playerIndex);
        void Execute(BattleState state, int playerIndex, List<BattleEvent> log);
    }

    public class UseSkill1Command : IBattleCommand
    {
        public bool IsLegal(BattleState state, int playerIndex)
        {
            ref var p = ref state.Players[playerIndex];
            if (!p.IsActiveCreatureValid) return false;
            ref var creature = ref p.GetActiveCreature();
            return creature.IsAlive;
        }

        public void Execute(BattleState state, int playerIndex, List<BattleEvent> log)
        {
            ref var p = ref state.Players[playerIndex];
            ref var creature = ref p.GetActiveCreature();

            creature.Skill1Count++;
            int magicGained = Math.Min(state.Config.Skill1Gain, state.Config.MaxMagic - p.Magic);
            p.Magic += magicGained;

            log.Add(new BattleEvent(BattleEventType.AttackExecuted, playerIndex, $"Player {playerIndex} used Skill 1 (Basic Attack)"));
            log.Add(new BattleEvent(BattleEventType.MagicGained, playerIndex) { Amount = magicGained, Message = $"Player {playerIndex} gained {magicGained} magic (Total: {p.Magic})" });
        }
    }

    public class UseSkill2Command : IBattleCommand
    {
        public bool IsLegal(BattleState state, int playerIndex)
        {
            ref var p = ref state.Players[playerIndex];
            if (!p.IsActiveCreatureValid) return false;
            ref var creature = ref p.GetActiveCreature();
            return creature.IsAlive;
        }

        public void Execute(BattleState state, int playerIndex, List<BattleEvent> log)
        {
            ref var p = ref state.Players[playerIndex];
            ref var creature = ref p.GetActiveCreature();

            creature.Skill2Stacks++;
            log.Add(new BattleEvent(BattleEventType.AttackExecuted, playerIndex, $"Player {playerIndex} used Skill 2 (Buff). +2 ATK (Total stacks: {creature.Skill2Stacks})"));
        }
    }

    public class UseSkill3Command : IBattleCommand
    {
        public int CalculateCost(BattleState state, int playerIndex)
        {
            ref var p = ref state.Players[playerIndex];
            if (!p.IsActiveCreatureValid) return state.Config.Skill3Cost;
            ref var creature = ref p.GetActiveCreature();

            int plantDiscount = (creature.Element == ElementType.Plant) ? -5 : 0;
            int petrifyPenalty = 5 * creature.GetStatusStack(StatusType.Petrify);

            int cost = state.Config.Skill3Cost + plantDiscount + petrifyPenalty;
            return Math.Max(0, cost);
        }

        public bool IsLegal(BattleState state, int playerIndex)
        {
            ref var p = ref state.Players[playerIndex];
            if (!p.IsActiveCreatureValid) return false;
            ref var creature = ref p.GetActiveCreature();
            
            if (!creature.IsAlive) return false;
            if (creature.Skill3UsesLeft <= 0) return false;

            int cost = CalculateCost(state, playerIndex);
            return p.Magic >= cost;
        }

        public void Execute(BattleState state, int playerIndex, List<BattleEvent> log)
        {
            ref var p = ref state.Players[playerIndex];
            ref var creature = ref p.GetActiveCreature();

            int cost = CalculateCost(state, playerIndex);
            p.Magic -= cost;
            creature.Skill3UsesLeft--;

            log.Add(new BattleEvent(BattleEventType.MagicSpent, playerIndex) { Amount = cost, Message = $"Player {playerIndex} spent {cost} magic for Skill 3 (Remaining: {p.Magic})" });
            log.Add(new BattleEvent(BattleEventType.AttackExecuted, playerIndex, $"Player {playerIndex} used Skill 3 (Special Attack)"));

            // Evolve if under cap (max 2 evolutions)
            if (creature.FormIndex < 2)
            {
                creature.Evolve(state.Config);
                log.Add(new BattleEvent(BattleEventType.CreatureEvolved, playerIndex) { Amount = creature.FormIndex, Message = $"Player {playerIndex}'s {creature.Element} creature evolved to Form {creature.FormIndex}!" });
            }
        }
    }

    public class BraceCommand : IBattleCommand
    {
        public bool IsLegal(BattleState state, int playerIndex)
        {
            ref var p = ref state.Players[playerIndex];
            if (!p.IsActiveCreatureValid) return false;
            ref var creature = ref p.GetActiveCreature();
            return creature.IsAlive;
        }

        public void Execute(BattleState state, int playerIndex, List<BattleEvent> log)
        {
            ref var p = ref state.Players[playerIndex];
            ref var creature = ref p.GetActiveCreature();
            creature.IsBracing = true;
            log.Add(new BattleEvent(BattleEventType.AttackExecuted, playerIndex, $"Player {playerIndex} used Brace (-50% incoming damage)"));
        }
    }

    public class UsePlayerSkillCommand : IBattleCommand
    {
        public PlayerSkillType SkillType { get; set; }

        public UsePlayerSkillCommand(PlayerSkillType skillType)
        {
            SkillType = skillType;
        }

        public bool IsLegal(BattleState state, int playerIndex)
        {
            ref var p = ref state.Players[playerIndex];
            if (!p.IsActiveCreatureValid) return false;
            ref var creature = ref p.GetActiveCreature();
            if (!creature.IsAlive) return false;
            
            if (p.GetSkillUsed(SkillType)) return false; // Once per match

            return true;
        }

        public void Execute(BattleState state, int playerIndex, List<BattleEvent> log)
        {
            ref var p = ref state.Players[playerIndex];
            int opponentIndex = 1 - playerIndex;
            ref var opponent = ref state.Players[opponentIndex];
            ref var creature = ref p.GetActiveCreature();

            p.SetSkillUsed(SkillType, true);
            log.Add(new BattleEvent(BattleEventType.PlayerSkillUsed, playerIndex) { PlayerSkill = SkillType, Message = $"Player {playerIndex} activated Player Skill: {SkillType}" });

            switch (SkillType)
            {
                case PlayerSkillType.FreeSkill3:
                    // Free Skill-3 does NOT trigger evolution (evolution is only triggered by base Skill 3)
                    break;

                case PlayerSkillType.SkipEnemyTurn:
                    opponent.PendingSkipNextTurn = true;
                    log.Add(new BattleEvent(BattleEventType.TurnSkipped, opponentIndex) { Message = $"Player {opponentIndex}'s next turn will be skipped by Player Skill!" });
                    break;

                case PlayerSkillType.NullifyLethal:
                    p.NullifyLethalActiveThisRound = true;
                    log.Add(new BattleEvent(BattleEventType.PlayerSkillUsed, playerIndex) { Message = $"Player {playerIndex} activated Nullify Lethal!" });
                    break;

                case PlayerSkillType.BraceBreaker:
                    log.Add(new BattleEvent(BattleEventType.PlayerSkillUsed, playerIndex) { Message = $"Player {playerIndex} cast Brace Breaker!" });
                    break;
            }
        }
    }

    public class SwapCreatureCommand : IBattleCommand
    {
        public int TargetIndex { get; set; }

        public SwapCreatureCommand(int targetIndex)
        {
            TargetIndex = targetIndex;
        }

        public bool IsLegal(BattleState state, int playerIndex)
        {
            ref var p = ref state.Players[playerIndex];
            if (TargetIndex < 0 || TargetIndex >= 4) return false;
            if (TargetIndex == p.ActiveIndex) return false;
            
            ref var targetCreature = ref p.GetCreature(TargetIndex);
            if (!targetCreature.IsAlive) return false;

            if (!p.IsActiveCreatureValid) return true;
            ref var activeCreature = ref p.GetActiveCreature();
            // Swapping is locked until current active creature dies
            return !activeCreature.IsAlive;
        }

        public void Execute(BattleState state, int playerIndex, List<BattleEvent> log)
        {
            ref var p = ref state.Players[playerIndex];
            p.ActiveIndex = TargetIndex;
            log.Add(new BattleEvent(BattleEventType.CreatureSwapped, playerIndex) { Amount = TargetIndex, Message = $"Player {playerIndex} swapped to Creature #{TargetIndex}" });
        }
    }
}
