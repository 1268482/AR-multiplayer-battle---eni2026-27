using UnityEngine;
using Fusion;
using ARArena.Combat;

namespace ARArena.Networking
{
    /// <summary>
    /// Synchronizes a creature's network identity, ownership, and combat actions over Fusion 2.
    /// Bridges local CreatureCombatController and CreatureStats with authoritative NetworkBattleManager.
    /// </summary>
    [RequireComponent(typeof(CreatureStats))]
    [RequireComponent(typeof(CreatureCombatController))]
    public class NetworkCreatureBridge : NetworkBehaviour
    {
        [Header("Network Identity")]
        [Networked] public PlayerRef OwnerPlayer { get; set; }
        [Networked] public int CreatureIndex { get; set; }

        private CreatureStats m_Stats;
        private CreatureCombatController m_Combat;

        public CreatureStats Stats => m_Stats;
        public CreatureCombatController Combat => m_Combat;

        private void Awake()
        {
            m_Stats = GetComponent<CreatureStats>();
            m_Combat = GetComponent<CreatureCombatController>();
        }

        public override void Spawned()
        {
            if (m_Combat != null)
            {
                m_Combat.OnAttackExecuted += HandleLocalAttackExecuted;
            }
        }

        public override void Despawned(NetworkRunner runner, bool hasState)
        {
            if (m_Combat != null)
            {
                m_Combat.OnAttackExecuted -= HandleLocalAttackExecuted;
            }
        }

        private void HandleLocalAttackExecuted(AttackData attack, float chargeFactor)
        {
            // Submit attack input to local NetworkBattleManager buffer
            if (Object.HasInputAuthority && NetworkBattleManager.Instance != null)
            {
                var cmdType = (attack == m_Combat.SecondaryAttack) ? BattleCommandType.UseSkill2 : BattleCommandType.UseSkill1;
                NetworkBattleManager.Instance.SubmitLocalCommand(cmdType);
            }
        }

        /// <summary>
        /// Call on state authority (Host/Server) when creature takes damage to update networked HP.
        /// </summary>
        public void NotifyDamageTaken(float damage)
        {
            // Damage resolution is handled centrally by NetworkBattleManager and DamagePipeline
        }
    }
}
