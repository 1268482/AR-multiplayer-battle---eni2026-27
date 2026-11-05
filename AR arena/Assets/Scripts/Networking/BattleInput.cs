using Fusion;
using ARArena.BattleCore.Data;

namespace ARArena.Networking
{
    public enum BattleCommandType
    {
        None = 0,
        UseSkill1 = 1,
        UseSkill2 = 2,
        UseSkill3 = 3,
        Brace = 4,
        UsePlayerSkill = 5,
        SwapCreature = 6
    }

    
    public struct BattleInput : INetworkInput
    {
        public BattleCommandType CommandType;
        public int TargetIndex; // Used for SwapCreature
        public PlayerSkillType PlayerSkill; // Used for UsePlayerSkill
        public NetworkBool IsSubmitted;
    }
}
