using UnityEngine;

namespace ARArena.Combat
{
    /// <summary>
    /// Information about a damage event in the arena.
    /// </summary>
    public struct DamageInfo
    {
        public float Amount;
        public GameObject Attacker;
        public Vector3 HitPoint;
        public bool IsCritical;
        public Vector3 KnockbackDirection;
        public float KnockbackForce;

        public DamageInfo(float amount, GameObject attacker = null, Vector3 hitPoint = default, 
                          bool isCritical = false, Vector3 knockbackDirection = default, float knockbackForce = 0f)
        {
            Amount = amount;
            Attacker = attacker;
            HitPoint = hitPoint;
            IsCritical = isCritical;
            KnockbackDirection = knockbackDirection;
            KnockbackForce = knockbackForce;
        }
    }

    /// <summary>
    /// Interface for any entity (creatures, dummies, destructible props) that can receive damage.
    /// </summary>
    public interface IDamageable
    {
        bool IsAlive { get; }
        Transform TransformRef { get; }
        void TakeDamage(DamageInfo damageInfo);
    }
}
