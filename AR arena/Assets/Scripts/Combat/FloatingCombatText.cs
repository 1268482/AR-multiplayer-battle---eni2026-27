using System.Collections;
using UnityEngine;
using TMPro;

namespace ARArena.Combat
{
    /// <summary>
    /// Displays floating damage or status text above a creature in 3D world space.
    /// Billboards to camera and fades out smoothly.
    /// </summary>
    public class FloatingCombatText : MonoBehaviour
    {
        [SerializeField] private TextMeshPro m_Text;
        [SerializeField] private float m_FloatSpeed = 1.8f;
        [SerializeField] private float m_Lifetime = 1.0f;
        [SerializeField] private AnimationCurve m_ScaleCurve = AnimationCurve.EaseInOut(0, 0.7f, 1, 1.2f);
        [SerializeField] private Color m_NormalColor = new Color(1f, 0.92f, 0.23f); // Yellow
        [SerializeField] private Color m_CriticalColor = new Color(1f, 0.25f, 0.15f); // Red-Orange
        [SerializeField] private Color m_HealColor = new Color(0.2f, 1f, 0.35f); // Green

        private Camera m_MainCamera;

        private void Awake()
        {
            if (m_Text == null)
            {
                m_Text = GetComponentInChildren<TextMeshPro>();
            }
            m_MainCamera = Camera.main;
        }

        public void Setup(string text, bool isCritical = false, bool isHeal = false)
        {
            if (m_Text != null)
            {
                m_Text.text = text;
                if (isHeal)
                {
                    m_Text.color = m_HealColor;
                }
                else if (isCritical)
                {
                    m_Text.color = m_CriticalColor;
                    m_Text.fontSize *= 1.35f;
                }
                else
                {
                    m_Text.color = m_NormalColor;
                }
            }

            StartCoroutine(AnimateRoutine());
        }

        private void LateUpdate()
        {
            if (m_MainCamera == null)
            {
                m_MainCamera = Camera.main;
            }

            if (m_MainCamera != null)
            {
                transform.rotation = m_MainCamera.transform.rotation;
            }
        }

        private IEnumerator AnimateRoutine()
        {
            float elapsed = 0f;
            Vector3 startPos = transform.position;
            Color baseColor = m_Text != null ? m_Text.color : Color.white;
            Vector3 initialScale = transform.localScale;

            // Add slight random horizontal drift
            Vector3 driftDir = new Vector3(Random.Range(-0.35f, 0.35f), 1f, Random.Range(-0.35f, 0.35f)).normalized;

            while (elapsed < m_Lifetime)
            {
                elapsed += Time.deltaTime;
                float t = elapsed / m_Lifetime;

                // Move upward
                transform.position = startPos + driftDir * (m_FloatSpeed * elapsed);

                // Scale bounce
                float scaleMultiplier = m_ScaleCurve.Evaluate(t);
                transform.localScale = initialScale * scaleMultiplier;

                // Fade alpha out in second half
                if (m_Text != null)
                {
                    float alpha = Mathf.Clamp01(1f - Mathf.Pow(t, 2f));
                    m_Text.color = new Color(baseColor.r, baseColor.g, baseColor.b, alpha);
                }

                yield return null;
            }

            Destroy(gameObject);
        }

        /// <summary>
        /// Spawns a floating combat text instance at a specific world position.
        /// </summary>
        public static FloatingCombatText Spawn(Vector3 worldPos, string message, bool isCritical = false, bool isHeal = false)
        {
            GameObject go = new GameObject("CombatText_" + message);
            go.transform.position = worldPos + Vector3.up * 1.2f;

            TextMeshPro tm = go.AddComponent<TextMeshPro>();
            tm.alignment = TextAlignmentOptions.Center;
            tm.fontSize = 5f;
            tm.fontStyle = isCritical ? FontStyles.Bold : FontStyles.Normal;
            tm.sortingOrder = 50;

            FloatingCombatText fct = go.AddComponent<FloatingCombatText>();
            fct.m_Text = tm;
            fct.Setup(message, isCritical, isHeal);

            return fct;
        }
    }
}
