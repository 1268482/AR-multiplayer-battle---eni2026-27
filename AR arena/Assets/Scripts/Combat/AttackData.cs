using UnityEngine;

namespace ARArena.Combat
{
    public enum AttackType
    {
        Melee,
        RangedProjectile,
        AreaOfEffect
    }

    /// <summary>
    /// ScriptableObject defining creature attack attributes, visuals, and behavior.
    /// </summary>
    [CreateAssetMenu(fileName = "NewAttackData", menuName = "AR Arena/Attack Data", order = 1)]
    public class AttackData : ScriptableObject
    {
        [Header("General Info")]
        [SerializeField] private string m_AttackName = "Quick Strike";
        [TextArea(2, 4)]
        [SerializeField] private string m_Description = "A fast physical strike against an opponent.";
        [SerializeField] private Sprite m_Icon;

        [Header("Attack Mechanics")]
        [SerializeField] private AttackType m_AttackType = AttackType.Melee;
        [SerializeField] private float m_BaseDamage = 25f;
        [Range(0f, 1f)]
        [SerializeField] private float m_CriticalChance = 0.15f;
        [SerializeField] private float m_CriticalMultiplier = 1.75f;
        [SerializeField] private float m_CooldownTime = 2.0f;
        [SerializeField] private float m_StaminaCost = 15f;
        [SerializeField] private float m_Range = 3.5f;
        [Tooltip("Wind-up delay before damage occurs or projectile launches, to match animation impact frame.")]
        [SerializeField] private float m_WindupDelay = 0.25f;

        [Header("Charged Attack Settings")]
        [SerializeField] private bool m_AllowCharging = true;
        [SerializeField] private float m_MaxChargeTime = 1.5f;
        [SerializeField] private float m_MaxChargeDamageMultiplier = 2.2f;

        [Header("Animation & Visuals")]
        [SerializeField] private string m_AnimationTrigger = "Attack";
        [SerializeField] private GameObject m_ProjectilePrefab;
        [SerializeField] private float m_ProjectileSpeed = 12f;
        [SerializeField] private GameObject m_CastVfxPrefab;
        [SerializeField] private GameObject m_ImpactVfxPrefab;

        [Header("Audio")]
        [SerializeField] private AudioClip m_CastAudio;
        [SerializeField] private AudioClip m_HitAudio;

        // Public accessors
        public string AttackName => m_AttackName;
        public string Description => m_Description;
        public Sprite Icon => m_Icon;
        public AttackType AttackType => m_AttackType;
        public float BaseDamage => m_BaseDamage;
        public float CriticalChance => m_CriticalChance;
        public float CriticalMultiplier => m_CriticalMultiplier;
        public float CooldownTime => m_CooldownTime;
        public float StaminaCost => m_StaminaCost;
        public float Range => m_Range;
        public float WindupDelay => m_WindupDelay;
        public bool AllowCharging => m_AllowCharging;
        public float MaxChargeTime => m_MaxChargeTime;
        public float MaxChargeDamageMultiplier => m_MaxChargeDamageMultiplier;
        public string AnimationTrigger => m_AnimationTrigger;
        public GameObject ProjectilePrefab => m_ProjectilePrefab;
        public float ProjectileSpeed => m_ProjectileSpeed;
        public GameObject CastVfxPrefab => m_CastVfxPrefab;
        public GameObject ImpactVfxPrefab => m_ImpactVfxPrefab;
        public AudioClip CastAudio => m_CastAudio;
        public AudioClip HitAudio => m_HitAudio;

        /// <summary>
        /// Calculates final damage based on charge factor (0 to 1) and whether it's a critical hit.
        /// </summary>
        public float CalculateDamage(float chargeFactor, out bool isCritical)
        {
            float damage = m_BaseDamage;

            if (m_AllowCharging && chargeFactor > 0f)
            {
                float chargeMultiplier = Mathf.Lerp(1.0f, m_MaxChargeDamageMultiplier, Mathf.Clamp01(chargeFactor));
                damage *= chargeMultiplier;
            }

            isCritical = Random.value <= m_CriticalChance;
            if (isCritical)
            {
                damage *= m_CriticalMultiplier;
            }

            return Mathf.Round(damage);
        }
    }
}
