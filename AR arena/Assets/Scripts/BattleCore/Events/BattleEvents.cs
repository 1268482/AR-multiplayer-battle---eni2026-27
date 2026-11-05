using ARArena.BattleCore.Data;

namespace ARArena.BattleCore.Events
{
    public enum BattleEventType
    {
        AttackExecuted,
        DamageDealt,
        StatusApplied,
        StatusRemoved,
        CreatureEvolved,
        MagicSpent,
        MagicGained,
        TurnSkipped,
        CoinFlipped,
        CreatureDied,
        CreatureSwapped,
        PlayerSkillUsed,
        MatchEnded
    }

    public class BattleEvent
    {
        public BattleEventType Type { get; set; }
        public int PlayerIndex { get; set; }
        public int TargetPlayerIndex { get; set; }
        public float Amount { get; set; }
        public bool Flag { get; set; }
        public StatusType Status { get; set; }
        public PlayerSkillType PlayerSkill { get; set; }
        public string Message { get; set; }

        public BattleEvent(BattleEventType type, int playerIndex, string message = "")
        {
            Type = type;
            PlayerIndex = playerIndex;
            TargetPlayerIndex = -1;
            Message = message;
        }

        public static BattleEvent CreateDamage(int attacker, int defender, float damage, bool isCrit, bool absorbedByBarrier)
        {
            return new BattleEvent(BattleEventType.DamageDealt, attacker)
            {
                TargetPlayerIndex = defender,
                Amount = damage,
                Flag = isCrit,
                Message = $"Player {attacker} dealt {damage} damage to Player {defender} (Crit: {isCrit}, Barrier: {absorbedByBarrier})"
            };
        }

        public static BattleEvent CreateStatus(int sourcePlayer, int targetPlayer, StatusType status, int stacks)
        {
            return new BattleEvent(BattleEventType.StatusApplied, sourcePlayer)
            {
                TargetPlayerIndex = targetPlayer,
                Status = status,
                Amount = stacks,
                Message = $"Applied {stacks} stack(s) of {status} to Player {targetPlayer}"
            };
        }
    }
}
