using UnityEngine;

namespace ARArena.Combat
{
    /// <summary>
    /// Ranged projectile fired by creatures in the arena. Supports linear flight and homing.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class ArenaProjectile : MonoBehaviour
    {
        [Header("Projectile Settings")]
        [SerializeField] private float m_Speed = 14f;
        [SerializeField] private float m_Lifetime = 5.0f;
        [SerializeField] private bool m_IsHoming = true;
        [SerializeField] private float m_HomingTurnSpeed = 8f;

        [Header("Effects")]
        [SerializeField] private GameObject m_ImpactVfxPrefab;
        [SerializeField] private AudioClip m_ImpactAudio;

        private DamageInfo m_DamageInfo;
        private Transform m_Target;
        private Vector3 m_Direction;
        private GameObject m_Owner;
        private bool m_HasHit = false;

        public void Initialize(DamageInfo damageInfo, GameObject owner, Vector3 forwardDir, Transform target = null, float customSpeed = 0f)
        {
            m_DamageInfo = damageInfo;
            m_Owner = owner;
            m_Direction = forwardDir.normalized;
            m_Target = target;

            if (customSpeed > 0f)
            {
                m_Speed = customSpeed;
            }

            Destroy(gameObject, m_Lifetime);
        }

        private void Update()
        {
            if (m_HasHit) return;

            if (m_IsHoming && m_Target != null)
            {
                Vector3 targetPos = m_Target.position + Vector3.up * 0.7f;
                Vector3 toTarget = targetPos - transform.position;
                
                // Proximity trigger guarantees hit even if physics collision missed
                if (toTarget.sqrMagnitude <= 0.64f) // within 0.8 meters
                {
                    IDamageable dmg = m_Target.GetComponentInParent<IDamageable>();
                    if (dmg != null && dmg.IsAlive)
                    {
                        m_DamageInfo.HitPoint = transform.position;
                        m_DamageInfo.KnockbackDirection = m_Direction;
                        dmg.TakeDamage(m_DamageInfo);
                        Hit();
                        return;
                    }
                }

                if (toTarget.sqrMagnitude > 0.01f)
                {
                    Vector3 desiredDir = toTarget.normalized;
                    m_Direction = Vector3.RotateTowards(m_Direction, desiredDir, m_HomingTurnSpeed * Time.deltaTime, 0f);
                }
            }

            transform.forward = m_Direction;
            transform.position += m_Direction * (m_Speed * Time.deltaTime);
        }

        private void OnTriggerEnter(Collider other)
        {
            if (m_HasHit) return;

            // Ignore owner
            if (m_Owner != null && (other.gameObject == m_Owner || other.transform.IsChildOf(m_Owner.transform)))
            {
                return;
            }

            // Ignore other projectiles
            if (other.GetComponent<ArenaProjectile>() != null)
            {
                return;
            }

            IDamageable damageable = other.GetComponentInParent<IDamageable>();
            if (damageable != null && damageable.IsAlive)
            {
                m_DamageInfo.HitPoint = other.ClosestPoint(transform.position);
                m_DamageInfo.KnockbackDirection = m_Direction;
                damageable.TakeDamage(m_DamageInfo);
                Hit();
            }
            else if (!other.isTrigger)
            {
                // Hit arena geometry / obstacle
                Hit();
            }
        }

        private void Hit()
        {
            m_HasHit = true;

            if (m_ImpactVfxPrefab != null)
            {
                Instantiate(m_ImpactVfxPrefab, transform.position, Quaternion.identity);
            }

            if (m_ImpactAudio != null)
            {
                AudioSource.PlayClipAtPoint(m_ImpactAudio, transform.position);
            }

            Destroy(gameObject);
        }
    }
}
