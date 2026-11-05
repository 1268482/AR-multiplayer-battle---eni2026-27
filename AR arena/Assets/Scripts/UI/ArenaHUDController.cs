using UnityEngine;
using TMPro;
using ARArena.Combat;

namespace ARArena.UI
{
    /// <summary>
    /// Master HUD controller that coordinates the player health/stamina bars,
    /// attack button UI, and target lock-on info.
    /// </summary>
    public class ArenaHUDController : MonoBehaviour
    {
        [Header("Player References")]
        [SerializeField] private CreatureCombatController m_PlayerCombat;
        [SerializeField] private CreatureHealthBarUI m_PlayerHealthBar;
        [SerializeField] private AttackButtonUI m_AttackButton;
        [SerializeField] private AttackButtonUI m_SecondaryAttackButton;

        [Header("Target Enemy HUD")]
        [SerializeField] private GameObject m_TargetPanel;
        [SerializeField] private CreatureHealthBarUI m_TargetHealthBar;
        [SerializeField] private TMP_Text m_TargetNameText;

        [Header("Combat Announcement")]
        [SerializeField] private TMP_Text m_AnnouncementText;

        private Transform m_LastTarget;

        private void Start()
        {
            if (m_PlayerCombat != null)
            {
                InitializeHUD(m_PlayerCombat);
            }
        }

        public void InitializeHUD(CreatureCombatController playerCombat)
        {
            m_PlayerCombat = playerCombat;

            if (m_PlayerHealthBar != null && m_PlayerCombat.Stats != null)
            {
                m_PlayerHealthBar.Bind(m_PlayerCombat.Stats);
            }

            if (m_AttackButton != null)
            {
                m_AttackButton.BindCreature(m_PlayerCombat, 0);
            }

            if (m_SecondaryAttackButton != null)
            {
                m_SecondaryAttackButton.BindCreature(m_PlayerCombat, 1);
            }

            if (m_PlayerCombat.Stats != null)
            {
                m_PlayerCombat.Stats.OnDefeated += HandlePlayerDefeated;
            }

            if (m_TargetPanel != null)
            {
                m_TargetPanel.SetActive(false);
            }
        }

        private void Update()
        {
            if (m_PlayerCombat == null) return;

            // Track target changes
            Transform currentTarget = m_PlayerCombat.CurrentTarget;
            if (currentTarget != m_LastTarget)
            {
                m_LastTarget = currentTarget;
                UpdateTargetHUD(currentTarget);
            }
        }

        private void UpdateTargetHUD(Transform target)
        {
            if (m_TargetPanel == null) return;

            if (target == null)
            {
                m_TargetPanel.SetActive(false);
                return;
            }

            CreatureStats targetStats = target.GetComponentInParent<CreatureStats>();
            if (targetStats != null && targetStats.IsAlive)
            {
                m_TargetPanel.SetActive(true);
                if (m_TargetHealthBar != null)
                {
                    m_TargetHealthBar.Bind(targetStats);
                }
                if (m_TargetNameText != null)
                {
                    m_TargetNameText.text = targetStats.CreatureName;
                }
            }
            else
            {
                m_TargetPanel.SetActive(false);
            }
        }

        private void HandlePlayerDefeated()
        {
            if (m_AnnouncementText != null)
            {
                m_AnnouncementText.gameObject.SetActive(true);
                m_AnnouncementText.text = "CREATURE DEFEATED!";
            }
        }

        public void ShowAnnouncement(string text, float duration = 2f)
        {
            if (m_AnnouncementText != null)
            {
                m_AnnouncementText.gameObject.SetActive(true);
                m_AnnouncementText.text = text;
                CancelInvoke(nameof(HideAnnouncement));
                Invoke(nameof(HideAnnouncement), duration);
            }
        }

        private void HideAnnouncement()
        {
            if (m_AnnouncementText != null)
            {
                m_AnnouncementText.gameObject.SetActive(false);
            }
        }
    }
}
