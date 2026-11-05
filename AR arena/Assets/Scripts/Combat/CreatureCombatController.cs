using System;
using System.Collections;
using UnityEngine;

namespace ARArena.Combat
{
    /// <summary>
    /// Controls attack execution, cooldowns, charging, auto-targeting, and combat animations for a creature.
    /// Supports multiple attack slots (e.g. Primary Melee & Secondary Ranged Skill).
    /// </summary>
    [RequireComponent(typeof(CreatureStats))]
    public class CreatureCombatController : MonoBehaviour
    {
        [Header("Attacks")]
        [SerializeField] private AttackData m_PrimaryAttack;
        [SerializeField] private AttackData m_SecondaryAttack;
        [SerializeField] private Transform m_FirePoint;
        [SerializeField] private LayerMask m_TargetLayers = ~0;

        [Header("Targeting")]
        [SerializeField] private float m_TargetDetectionRadius = 25f;
        [SerializeField] private bool m_AutoFaceTargetOnAttack = true;
        [SerializeField] private float m_FaceTargetTurnSpeed = 15f;

        [Header("Visual & Procedural Animation Fallback")]
        [SerializeField] private Animator m_Animator;
        [SerializeField] private Transform m_ModelRoot;
        [SerializeField] private float m_ProceduralLungeDistance = 0.8f;
        [SerializeField] private AudioSource m_AudioSource;

        // Runtime state
        private CreatureStats m_Stats;
        private float m_PrimaryCooldownTimer = 0f;
        private float m_SecondaryCooldownTimer = 0f;
        private bool m_IsCharging = false;
        private int m_ChargingSlot = 0;
        private float m_CurrentChargeTime = 0f;
        private Transform m_CurrentTarget;
        private bool m_IsAttacking = false;

        // Events
        public event Action<AttackData, float> OnAttackExecuted; // attack, chargeFactor
        public event Action<float> OnChargeProgress; // charge 0-1
        public event Action<AttackData> OnAttackCooldownStarted;
        public event Action OnAttackReady;

        // Properties
        public CreatureStats Stats => m_Stats;
        public AttackData PrimaryAttack => m_PrimaryAttack;
        public AttackData SecondaryAttack => m_SecondaryAttack;
        public bool IsCharging => m_IsCharging;
        public int ChargingSlot => m_ChargingSlot;
        public float CurrentChargeTime => m_CurrentChargeTime;
        public Transform CurrentTarget => m_CurrentTarget;

        public float NormalizedCharge
        {
            get
            {
                AttackData atk = GetAttack(m_ChargingSlot);
                return (atk != null && atk.MaxChargeTime > 0f) 
                    ? Mathf.Clamp01(m_CurrentChargeTime / atk.MaxChargeTime) : 0f;
            }
        }

        public bool IsOnCooldown => m_PrimaryCooldownTimer > 0f;
        public float RemainingCooldown => Mathf.Max(0f, m_PrimaryCooldownTimer);
        public float NormalizedCooldownRemaining => (m_PrimaryAttack != null && m_PrimaryAttack.CooldownTime > 0f)
            ? Mathf.Clamp01(m_PrimaryCooldownTimer / m_PrimaryAttack.CooldownTime) : 0f;

        private void Awake()
        {
            m_Stats = GetComponent<CreatureStats>();
            if (m_Animator == null)
            {
                m_Animator = GetComponentInChildren<Animator>();
            }
            if (m_AudioSource == null)
            {
                m_AudioSource = GetComponent<AudioSource>();
                if (m_AudioSource == null)
                {
                    m_AudioSource = gameObject.AddComponent<AudioSource>();
                    m_AudioSource.playOnAwake = false;
                    m_AudioSource.spatialBlend = 0.5f;
                }
            }
            if (m_ModelRoot == null && transform.childCount > 0)
            {
                m_ModelRoot = transform.GetChild(0);
            }
        }

        private void Update()
        {
            if (!m_Stats.IsAlive)
            {
                if (m_IsCharging) CancelCharge();
                return;
            }

            // Primary Cooldown ticker
            if (m_PrimaryCooldownTimer > 0f)
            {
                m_PrimaryCooldownTimer -= Time.deltaTime;
                if (m_PrimaryCooldownTimer <= 0f)
                {
                    m_PrimaryCooldownTimer = 0f;
                    OnAttackReady?.Invoke();
                }
            }

            // Secondary Cooldown ticker
            if (m_SecondaryCooldownTimer > 0f)
            {
                m_SecondaryCooldownTimer -= Time.deltaTime;
                if (m_SecondaryCooldownTimer <= 0f)
                {
                    m_SecondaryCooldownTimer = 0f;
                    OnAttackReady?.Invoke();
                }
            }

            // Charge progression ticker
            if (m_IsCharging)
            {
                AttackData chargingAtk = GetAttack(m_ChargingSlot);
                if (chargingAtk != null && chargingAtk.AllowCharging)
                {
                    m_CurrentChargeTime += Time.deltaTime;
                    OnChargeProgress?.Invoke(NormalizedCharge);
                }
            }

            // Auto-detect target nearby
            UpdateTarget();
        }

        public AttackData GetAttack(int slot = 0)
        {
            return slot == 1 ? m_SecondaryAttack : m_PrimaryAttack;
        }

        public bool IsSlotOnCooldown(int slot = 0)
        {
            return slot == 1 ? (m_SecondaryCooldownTimer > 0f) : (m_PrimaryCooldownTimer > 0f);
        }

        public float GetRemainingCooldown(int slot = 0)
        {
            return slot == 1 ? Mathf.Max(0f, m_SecondaryCooldownTimer) : Mathf.Max(0f, m_PrimaryCooldownTimer);
        }

        public float GetNormalizedCooldown(int slot = 0)
        {
            AttackData atk = GetAttack(slot);
            if (atk == null || atk.CooldownTime <= 0f) return 0f;
            float timer = slot == 1 ? m_SecondaryCooldownTimer : m_PrimaryCooldownTimer;
            return Mathf.Clamp01(timer / atk.CooldownTime);
        }

        public bool CanAttack(int slot = 0)
        {
            return CanAttack(GetAttack(slot), slot);
        }

        public bool CanAttack(AttackData attack)
        {
            int slot = (attack == m_SecondaryAttack) ? 1 : 0;
            return CanAttack(attack, slot);
        }

        public bool CanAttack(AttackData attack, int slot)
        {
            if (attack == null || !m_Stats.IsAlive || m_IsAttacking) return false;
            if (IsSlotOnCooldown(slot)) return false;
            if (!m_Stats.HasStamina(attack.StaminaCost)) return false;

            return true;
        }

        /// <summary>
        /// Attempts to execute an attack immediately (standard tap).
        /// </summary>
        public bool TryExecuteAttack()
        {
            return TryExecuteAttack(0);
        }

        public bool TryExecuteAttack(int slot)
        {
            AttackData attack = GetAttack(slot);
            if (!CanAttack(attack, slot)) return false;

            ExecuteAttack(attack, slot, 0f);
            return true;
        }

        /// <summary>
        /// Starts charging the attack when button is held down.
        /// </summary>
        public bool StartChargingAttack()
        {
            return StartChargingAttack(0);
        }

        public bool StartChargingAttack(int slot)
        {
            AttackData attack = GetAttack(slot);
            if (!CanAttack(attack, slot)) return false;

            if (!attack.AllowCharging)
            {
                return TryExecuteAttack(slot);
            }

            m_IsCharging = true;
            m_ChargingSlot = slot;
            m_CurrentChargeTime = 0f;
            OnChargeProgress?.Invoke(0f);
            return true;
        }

        /// <summary>
        /// Releases a charged attack when the button is released.
        /// </summary>
        public bool ReleaseChargeAttack()
        {
            return ReleaseChargeAttack(m_ChargingSlot);
        }

        public bool ReleaseChargeAttack(int slot)
        {
            if (!m_IsCharging) return false;

            float chargeRatio = NormalizedCharge;
            m_IsCharging = false;

            AttackData attack = GetAttack(slot);
            if (!CanAttack(attack, slot))
            {
                m_CurrentChargeTime = 0f;
                return false;
            }

            ExecuteAttack(attack, slot, chargeRatio);
            m_CurrentChargeTime = 0f;
            return true;
        }

        /// <summary>
        /// Cancels an ongoing charge without attacking.
        /// </summary>
        public void CancelCharge()
        {
            m_IsCharging = false;
            m_CurrentChargeTime = 0f;
            OnChargeProgress?.Invoke(0f);
        }

        private void ExecuteAttack(AttackData attack, int slot, float chargeFactor)
        {
            m_IsAttacking = true;

            // Consume stamina
            m_Stats.ConsumeStamina(attack.StaminaCost);

            // Set cooldown for slot
            if (slot == 1)
            {
                m_SecondaryCooldownTimer = attack.CooldownTime;
            }
            else
            {
                m_PrimaryCooldownTimer = attack.CooldownTime;
            }
            OnAttackCooldownStarted?.Invoke(attack);

            // Play cast audio
            if (attack.CastAudio != null && m_AudioSource != null)
            {
                m_AudioSource.PlayOneShot(attack.CastAudio);
            }

            // Spawn Cast VFX
            if (attack.CastVfxPrefab != null)
            {
                Vector3 origin = m_FirePoint != null ? m_FirePoint.position : transform.position + Vector3.up * 0.5f;
                Instantiate(attack.CastVfxPrefab, origin, transform.rotation);
            }

            // Face target
            if (m_AutoFaceTargetOnAttack && m_CurrentTarget != null)
            {
                StartCoroutine(FaceTargetRoutine(m_CurrentTarget.position));
            }

            // Trigger animation or procedural lunge
            if (m_Animator != null && !string.IsNullOrEmpty(attack.AnimationTrigger))
            {
                m_Animator.SetTrigger(attack.AnimationTrigger);
            }
            else
            {
                StartCoroutine(ProceduralLungeRoutine());
            }

            // Launch damage or projectile after wind-up delay
            StartCoroutine(PerformAttackWindupRoutine(attack, chargeFactor));

            OnAttackExecuted?.Invoke(attack, chargeFactor);
        }

        private IEnumerator PerformAttackWindupRoutine(AttackData attack, float chargeFactor)
        {
            if (attack.WindupDelay > 0f)
            {
                yield return new WaitForSeconds(attack.WindupDelay);
            }

            float finalDamage = attack.CalculateDamage(chargeFactor, out bool isCritical);
            Vector3 origin = m_FirePoint != null ? m_FirePoint.position : transform.position + transform.forward * 0.5f + Vector3.up * 0.5f;

            switch (attack.AttackType)
            {
                case AttackType.Melee:
                    ExecuteMeleeHit(attack, origin, finalDamage, isCritical);
                    break;

                case AttackType.RangedProjectile:
                    ExecuteRangedHit(attack, origin, finalDamage, isCritical);
                    break;

                case AttackType.AreaOfEffect:
                    ExecuteAoeHit(attack, origin, finalDamage, isCritical);
                    break;
            }

            m_IsAttacking = false;
        }

        private void ExecuteMeleeHit(AttackData attack, Vector3 origin, float damage, bool isCritical)
        {
            float hitRadius = Mathf.Max(attack.Range, 6.0f);
            Collider[] hits = Physics.OverlapSphere(origin, hitRadius, m_TargetLayers, QueryTriggerInteraction.Ignore);
            IDamageable closestTarget = null;
            float closestDist = float.MaxValue;
            Vector3 hitPoint = origin;

            foreach (var col in hits)
            {
                // Don't hit self
                if (col.gameObject == gameObject || col.transform.IsChildOf(transform)) continue;

                IDamageable target = col.GetComponentInParent<IDamageable>();
                if (target != null && target.IsAlive)
                {
                    CreatureStats otherStats = target.TransformRef.GetComponent<CreatureStats>();
                    if (otherStats != null && otherStats.IsPlayer == m_Stats.IsPlayer) continue;

                    float dist = Vector3.Distance(transform.position, target.TransformRef.position);
                    if (dist < closestDist)
                    {
                        closestDist = dist;
                        closestTarget = target;
                        hitPoint = col.ClosestPoint(origin);
                    }
                }
            }

            // Fallback: If Physics.OverlapSphere didn't catch the enemy due to layer mask or small offset, hit current target directly!
            if (closestTarget == null && m_CurrentTarget != null)
            {
                float targetDist = Vector3.Distance(transform.position, m_CurrentTarget.position);
                if (targetDist <= hitRadius + 2.5f)
                {
                    IDamageable target = m_CurrentTarget.GetComponentInParent<IDamageable>();
                    if (target != null && target.IsAlive)
                    {
                        closestTarget = target;
                        hitPoint = m_CurrentTarget.position + Vector3.up * 0.5f;
                    }
                }
            }

            if (closestTarget != null)
            {
                Vector3 knockbackDir = (closestTarget.TransformRef.position - transform.position).normalized;
                knockbackDir.y = 0.2f;
                DamageInfo dmgInfo = new DamageInfo(damage, gameObject, hitPoint, isCritical, knockbackDir, 4f);
                closestTarget.TakeDamage(dmgInfo);

                // Play Hit VFX & Sound
                if (attack.ImpactVfxPrefab != null)
                {
                    Instantiate(attack.ImpactVfxPrefab, hitPoint, Quaternion.identity);
                }
                if (attack.HitAudio != null && m_AudioSource != null)
                {
                    m_AudioSource.PlayOneShot(attack.HitAudio);
                }
            }
        }

        private void ExecuteRangedHit(AttackData attack, Vector3 origin, float damage, bool isCritical)
        {
            Vector3 targetPoint = m_CurrentTarget != null 
                ? m_CurrentTarget.position + Vector3.up * 0.5f 
                : transform.position + transform.forward * attack.Range + Vector3.up * 0.5f;

            Vector3 launchDir = (targetPoint - origin).normalized;

            GameObject projGo;
            if (attack.ProjectilePrefab != null)
            {
                projGo = Instantiate(attack.ProjectilePrefab, origin, Quaternion.LookRotation(launchDir));
            }
            else
            {
                // Fallback procedural projectile sphere
                projGo = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                projGo.name = "Procedural_Projectile";
                projGo.transform.position = origin;
                projGo.transform.localScale = Vector3.one * 0.45f;

                Renderer r = projGo.GetComponent<Renderer>();
                if (r != null)
                {
                    r.material.color = new Color(1f, 0.45f, 0.05f);
                }
            }

            SphereCollider col = projGo.GetComponent<SphereCollider>();
            if (col != null) col.isTrigger = true;

            Rigidbody projRb = projGo.GetComponent<Rigidbody>();
            if (projRb == null)
            {
                projRb = projGo.AddComponent<Rigidbody>();
            }
            projRb.isKinematic = true;
            projRb.useGravity = false;

            ArenaProjectile projectile = projGo.GetComponent<ArenaProjectile>();
            if (projectile == null)
            {
                projectile = projGo.AddComponent<ArenaProjectile>();
            }

            DamageInfo dmgInfo = new DamageInfo(damage, gameObject, origin, isCritical, launchDir, 3f);
            projectile.Initialize(dmgInfo, gameObject, launchDir, m_CurrentTarget, attack.ProjectileSpeed);
        }

        private void ExecuteAoeHit(AttackData attack, Vector3 origin, float damage, bool isCritical)
        {
            Collider[] hits = Physics.OverlapSphere(transform.position, attack.Range, m_TargetLayers, QueryTriggerInteraction.Ignore);
            foreach (var col in hits)
            {
                if (col.gameObject == gameObject || col.transform.IsChildOf(transform)) continue;

                IDamageable target = col.GetComponentInParent<IDamageable>();
                if (target != null && target.IsAlive)
                {
                    Vector3 knockbackDir = (target.TransformRef.position - transform.position).normalized;
                    DamageInfo dmgInfo = new DamageInfo(damage, gameObject, col.ClosestPoint(origin), isCritical, knockbackDir, 5f);
                    target.TakeDamage(dmgInfo);
                }
            }

            if (attack.ImpactVfxPrefab != null)
            {
                Instantiate(attack.ImpactVfxPrefab, transform.position, Quaternion.identity);
            }
        }

        private void UpdateTarget()
        {
            // Find nearest opponent IDamageable in arena
            Collider[] hits = Physics.OverlapSphere(transform.position, m_TargetDetectionRadius, m_TargetLayers);
            float minDistance = float.MaxValue;
            Transform bestTarget = null;

            foreach (var col in hits)
            {
                if (col.gameObject == gameObject || col.transform.IsChildOf(transform)) continue;

                IDamageable damageable = col.GetComponentInParent<IDamageable>();
                if (damageable != null && damageable.IsAlive)
                {
                    CreatureStats otherStats = damageable.TransformRef.GetComponent<CreatureStats>();
                    if (otherStats != null && otherStats.IsPlayer == m_Stats.IsPlayer) continue;

                    float dist = Vector3.Distance(transform.position, damageable.TransformRef.position);
                    if (dist < minDistance)
                    {
                        minDistance = dist;
                        bestTarget = damageable.TransformRef;
                    }
                }
            }

            m_CurrentTarget = bestTarget;
        }

        private IEnumerator FaceTargetRoutine(Vector3 targetPos)
        {
            Vector3 flatDir = targetPos - transform.position;
            flatDir.y = 0f;
            if (flatDir.sqrMagnitude < 0.01f) yield break;

            Quaternion targetRot = Quaternion.LookRotation(flatDir);
            float elapsed = 0f;
            while (elapsed < 0.15f)
            {
                elapsed += Time.deltaTime;
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, m_FaceTargetTurnSpeed * Time.deltaTime);
                yield return null;
            }
        }

        private IEnumerator ProceduralLungeRoutine()
        {
            Transform targetRoot = m_ModelRoot != null ? m_ModelRoot : transform;
            Vector3 originalLocalPos = targetRoot.localPosition;
            Vector3 forwardLunge = originalLocalPos + Vector3.forward * m_ProceduralLungeDistance;

            float t = 0f;
            float duration = 0.22f;

            // Forward spring
            while (t < duration * 0.4f)
            {
                t += Time.deltaTime;
                targetRoot.localPosition = Vector3.Lerp(originalLocalPos, forwardLunge, t / (duration * 0.4f));
                yield return null;
            }

            // Return to idle
            t = 0f;
            while (t < duration * 0.6f)
            {
                t += Time.deltaTime;
                targetRoot.localPosition = Vector3.Lerp(forwardLunge, originalLocalPos, t / (duration * 0.6f));
                yield return null;
            }

            targetRoot.localPosition = originalLocalPos;
        }

        public void SetPrimaryAttack(AttackData attack)
        {
            m_PrimaryAttack = attack;
            m_PrimaryCooldownTimer = 0f;
            OnAttackReady?.Invoke();
        }

        public void SetSecondaryAttack(AttackData attack)
        {
            m_SecondaryAttack = attack;
            m_SecondaryCooldownTimer = 0f;
            OnAttackReady?.Invoke();
        }
    }
}
