using System;
using System.Collections;
using UnityEngine;

namespace ARArena.Combat
{
    /// <summary>
    /// Manages creature health, stamina/energy, damage reception, and death in the arena.
    /// Implements IDamageable so it can take hits from melee attacks and projectiles.
    /// </summary>
    public class CreatureStats : MonoBehaviour, IDamageable
    {
        [Header("Creature Identity")]
        [SerializeField] private string m_CreatureName = "Battle Beast";
        [SerializeField] private bool m_IsPlayer = false;

        [Header("Health")]
        [SerializeField] private float m_MaxHealth = 150f;
        [SerializeField] private float m_CurrentHealth = 150f;

        [Header("Stamina / Energy")]
        [SerializeField] private float m_MaxStamina = 100f;
        [SerializeField] private float m_CurrentStamina = 100f;
        [SerializeField] private float m_StaminaRegenRate = 12f; // per second
        [SerializeField] private float m_StaminaRegenDelay = 0.5f;

        [Header("Defense & Attributes")]
        [SerializeField] private float m_Defense = 5f; // Flat damage mitigation
        [SerializeField] private Transform m_HeadTargetPoint;

        [Header("Visual Damage Feedback")]
        [SerializeField] private Renderer[] m_FlashRenderers;
        [SerializeField] private Color m_DamageFlashColor = new Color(1f, 0.2f, 0.2f, 1f);
        [SerializeField] private float m_FlashDuration = 0.12f;

        // Events
        public event Action<float, float> OnHealthChanged;
        public event Action<float, float> OnStaminaChanged;
        public event Action<DamageInfo> OnDamaged;
        public event Action OnDefeated;

        private float m_LastStaminaUseTime;
        private bool m_IsAlive = true;
        private Coroutine m_FlashRoutine;
        private MaterialPropertyBlock m_PropBlock;

        public bool IsAlive => m_IsAlive;
        public bool IsPlayer => m_IsPlayer;
        public string CreatureName => m_CreatureName;
        public float MaxHealth => m_MaxHealth;
        public float CurrentHealth => m_CurrentHealth;
        public float MaxStamina => m_MaxStamina;
        public float CurrentStamina => m_CurrentStamina;
        public float HealthPercent => m_MaxHealth > 0 ? Mathf.Clamp01(m_CurrentHealth / m_MaxHealth) : 0f;
        public float StaminaPercent => m_MaxStamina > 0 ? Mathf.Clamp01(m_CurrentStamina / m_MaxStamina) : 0f;
        public Transform TransformRef => transform;
        public Transform HeadTargetPoint => m_HeadTargetPoint != null ? m_HeadTargetPoint : transform;

        private void Awake()
        {
            m_CurrentHealth = m_MaxHealth;
            m_CurrentStamina = m_MaxStamina;
            m_PropBlock = new MaterialPropertyBlock();

            if (m_FlashRenderers == null || m_FlashRenderers.Length == 0)
            {
                m_FlashRenderers = GetComponentsInChildren<Renderer>();
            }
        }

        private void Start()
        {
            OnHealthChanged?.Invoke(m_CurrentHealth, m_MaxHealth);
            OnStaminaChanged?.Invoke(m_CurrentStamina, m_MaxStamina);
        }

        private void Update()
        {
            if (!m_IsAlive) return;

            // Stamina regeneration
            if (m_CurrentStamina < m_MaxStamina && Time.time >= m_LastStaminaUseTime + m_StaminaRegenDelay)
            {
                m_CurrentStamina = Mathf.Min(m_MaxStamina, m_CurrentStamina + m_StaminaRegenRate * Time.deltaTime);
                OnStaminaChanged?.Invoke(m_CurrentStamina, m_MaxStamina);
            }
        }

        public bool HasStamina(float amount)
        {
            return m_CurrentStamina >= amount;
        }

        public bool ConsumeStamina(float amount)
        {
            if (amount <= 0f) return true;
            if (m_CurrentStamina < amount) return false;

            m_CurrentStamina = Mathf.Max(0f, m_CurrentStamina - amount);
            m_LastStaminaUseTime = Time.time;
            OnStaminaChanged?.Invoke(m_CurrentStamina, m_MaxStamina);
            return true;
        }

        public void RestoreStamina(float amount)
        {
            if (amount <= 0f || !m_IsAlive) return;
            m_CurrentStamina = Mathf.Min(m_MaxStamina, m_CurrentStamina + amount);
            OnStaminaChanged?.Invoke(m_CurrentStamina, m_MaxStamina);
        }

        public void TakeDamage(DamageInfo damageInfo)
        {
            if (!m_IsAlive) return;

            // Calculate damage with defense
            float effectiveDamage = Mathf.Max(1f, damageInfo.Amount - m_Defense);
            m_CurrentHealth = Mathf.Max(0f, m_CurrentHealth - effectiveDamage);

            // Floating combat text popup
            Vector3 textSpawnPos = HeadTargetPoint.position;
            FloatingCombatText.Spawn(textSpawnPos, effectiveDamage.ToString("0"), damageInfo.IsCritical);

            // Trigger flash
            TriggerHitFlash();

            // Knockback if rigidbody exists
            Rigidbody rb = GetComponent<Rigidbody>();
            if (rb != null && !rb.isKinematic && damageInfo.KnockbackForce > 0f)
            {
                rb.AddForce(damageInfo.KnockbackDirection * damageInfo.KnockbackForce, ForceMode.Impulse);
            }

            OnHealthChanged?.Invoke(m_CurrentHealth, m_MaxHealth);
            OnDamaged?.Invoke(damageInfo);

            if (m_CurrentHealth <= 0f)
            {
                Die();
            }
        }

        public void Heal(float amount)
        {
            if (!m_IsAlive || amount <= 0f) return;

            float actualHeal = Mathf.Min(amount, m_MaxHealth - m_CurrentHealth);
            m_CurrentHealth += actualHeal;

            Vector3 textSpawnPos = HeadTargetPoint.position;
            FloatingCombatText.Spawn(textSpawnPos, "+" + actualHeal.ToString("0"), false, true);

            OnHealthChanged?.Invoke(m_CurrentHealth, m_MaxHealth);
        }

        private void Die()
        {
            m_IsAlive = false;
            OnDefeated?.Invoke();

            // Notify animator if present
            Animator anim = GetComponentInChildren<Animator>();
            if (anim != null)
            {
                anim.SetTrigger("Die");
            }
        }

        private void TriggerHitFlash()
        {
            if (m_FlashRenderers == null || m_FlashRenderers.Length == 0) return;

            if (m_FlashRoutine != null)
            {
                StopCoroutine(m_FlashRoutine);
            }
            m_FlashRoutine = StartCoroutine(FlashRoutine());
        }

        private IEnumerator FlashRoutine()
        {
            // Set tint to flash color
            foreach (Renderer r in m_FlashRenderers)
            {
                if (r != null)
                {
                    r.GetPropertyBlock(m_PropBlock);
                    m_PropBlock.SetColor("_BaseColor", m_DamageFlashColor);
                    m_PropBlock.SetColor("_Color", m_DamageFlashColor);
                    r.SetPropertyBlock(m_PropBlock);
                }
            }

            yield return new WaitForSeconds(m_FlashDuration);

            // Clear property block to restore original color
            foreach (Renderer r in m_FlashRenderers)
            {
                if (r != null)
                {
                    r.SetPropertyBlock(null);
                }
            }
            m_FlashRoutine = null;
        }

        /// <summary>
        /// Revives or resets the creature to full health and stamina.
        /// </summary>
        public void ResetStats()
        {
            m_IsAlive = true;
            m_CurrentHealth = m_MaxHealth;
            m_CurrentStamina = m_MaxStamina;
            OnHealthChanged?.Invoke(m_CurrentHealth, m_MaxHealth);
            OnStaminaChanged?.Invoke(m_CurrentStamina, m_MaxStamina);
        }
    }
}
