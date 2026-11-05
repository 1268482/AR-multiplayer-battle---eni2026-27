using UnityEngine;
using UnityEngine.UI;
using TMPro;
using ARArena.Combat;

namespace ARArena.UI
{
    /// <summary>
    /// Health & Stamina bar UI. Can be used as a screen-space HUD element or world-space overhead billboard.
    /// </summary>
    public class CreatureHealthBarUI : MonoBehaviour
    {
        [Header("Creature Binding")]
        [SerializeField] private CreatureStats m_TargetCreature;
        [SerializeField] private TMP_Text m_NameText;

        [Header("Health UI")]
        [SerializeField] private Image m_HealthFillImage;
        [SerializeField] private Image m_HealthGhostFillImage; // trailing smooth damage bar
        [SerializeField] private TMP_Text m_HealthText;
        [SerializeField] private float m_FillSmoothSpeed = 8f;

        [Header("Stamina / Energy UI")]
        [SerializeField] private Image m_StaminaFillImage;
        [SerializeField] private TMP_Text m_StaminaText;

        [Header("World Space Billboard")]
        [SerializeField] private bool m_IsWorldSpaceBillboard = false;
        [SerializeField] private Vector3 m_WorldOffset = new Vector3(0, 2.2f, 0);

        private Camera m_MainCamera;
        private float m_TargetHealthPct = 1f;
        private float m_TargetStaminaPct = 1f;

        private void Awake()
        {
            m_MainCamera = Camera.main;
        }

        private void Start()
        {
            if (m_TargetCreature != null)
            {
                Bind(m_TargetCreature);
            }
        }

        public void Bind(CreatureStats creature)
        {
            if (m_TargetCreature != null)
            {
                m_TargetCreature.OnHealthChanged -= HandleHealthChanged;
                m_TargetCreature.OnStaminaChanged -= HandleStaminaChanged;
            }

            m_TargetCreature = creature;

            if (m_TargetCreature != null)
            {
                m_TargetCreature.OnHealthChanged += HandleHealthChanged;
                m_TargetCreature.OnStaminaChanged += HandleStaminaChanged;

                if (m_NameText != null)
                {
                    m_NameText.text = m_TargetCreature.CreatureName;
                }

                HandleHealthChanged(m_TargetCreature.CurrentHealth, m_TargetCreature.MaxHealth);
                HandleStaminaChanged(m_TargetCreature.CurrentStamina, m_TargetCreature.MaxStamina);
            }
        }

        private void OnDestroy()
        {
            if (m_TargetCreature != null)
            {
                m_TargetCreature.OnHealthChanged -= HandleHealthChanged;
                m_TargetCreature.OnStaminaChanged -= HandleStaminaChanged;
            }
        }

        private void Update()
        {
            // Smoothly animate health bar fill
            if (m_HealthFillImage != null)
            {
                m_HealthFillImage.fillAmount = Mathf.Lerp(m_HealthFillImage.fillAmount, m_TargetHealthPct, Time.deltaTime * m_FillSmoothSpeed);
            }

            if (m_HealthGhostFillImage != null)
            {
                m_HealthGhostFillImage.fillAmount = Mathf.Lerp(m_HealthGhostFillImage.fillAmount, m_TargetHealthPct, Time.deltaTime * (m_FillSmoothSpeed * 0.4f));
            }

            if (m_StaminaFillImage != null)
            {
                m_StaminaFillImage.fillAmount = Mathf.Lerp(m_StaminaFillImage.fillAmount, m_TargetStaminaPct, Time.deltaTime * m_FillSmoothSpeed);
            }

            // World-space billboard positioning
            if (m_IsWorldSpaceBillboard && m_TargetCreature != null)
            {
                if (transform.parent != m_TargetCreature.transform)
                {
                    transform.position = m_TargetCreature.transform.position + m_WorldOffset;
                }
                if (m_MainCamera == null) m_MainCamera = Camera.main;
                if (m_MainCamera != null)
                {
                    transform.rotation = m_MainCamera.transform.rotation;
                }
            }
        }

        private void HandleHealthChanged(float current, float max)
        {
            m_TargetHealthPct = max > 0f ? Mathf.Clamp01(current / max) : 0f;

            if (m_HealthText != null)
            {
                m_HealthText.text = $"{Mathf.CeilToInt(current)} / {Mathf.CeilToInt(max)}";
            }
        }

        private void HandleStaminaChanged(float current, float max)
        {
            m_TargetStaminaPct = max > 0f ? Mathf.Clamp01(current / max) : 0f;

            if (m_StaminaText != null)
            {
                m_StaminaText.text = $"{Mathf.CeilToInt(current)} / {Mathf.CeilToInt(max)}";
            }
        }
    }
}
