using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using TMPro;
using ARArena.Combat;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace ARArena.UI
{
    /// <summary>
    /// Interactive Attack Button for 3D Creature Battle Arena.
    /// Supports both Mouse Left Click, Touch, and Keyboard/Gamepad hotkeys.
    /// Handles hold-to-charge, radial cooldown overlay, countdown timer,
    /// stamina availability tinting, and juice/punch scale feedback.
    /// </summary>
    public class AttackButtonUI : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        [Header("Creature & Slot Reference")]
        [SerializeField] private CreatureCombatController m_CombatController;
        [Tooltip("0 = Primary Attack (e.g. Melee), 1 = Secondary Attack (e.g. Ranged Skill)")]
        [SerializeField] private int m_AttackSlot = 0;

        [Header("UI Visual Components")]
        [SerializeField] private Image m_IconImage;
        [SerializeField] private TMP_Text m_ButtonLabelText;
        [SerializeField] private Image m_CooldownRadialImage;
        [SerializeField] private TMP_Text m_CooldownText;
        [SerializeField] private Image m_ChargeProgressImage;
        [SerializeField] private CanvasGroup m_CanvasGroup;
        [SerializeField] private RectTransform m_PunchTransform;

        [Header("Appearance & Colors")]
        [SerializeField] private Color m_ReadyColor = Color.white;
        [SerializeField] private Color m_LowStaminaColor = new Color(0.5f, 0.5f, 0.5f, 0.6f);
        [SerializeField] private Color m_ChargingColor = new Color(1f, 0.85f, 0.2f);
        [SerializeField] private Color m_PressedColor = new Color(0.8f, 0.8f, 0.8f);

        [Header("Interaction & Controls")]
        [Tooltip("Minimum hold duration (seconds) before considered a charged attack rather than a quick tap.")]
        [SerializeField] private float m_ChargeHoldThreshold = 0.2f;
        [Tooltip("Optional keyboard hotkey (e.g., Space or F) to trigger attack alongside touch/mouse.")]
#if ENABLE_INPUT_SYSTEM
        [SerializeField] private Key m_ShortcutKey = Key.Space;
#else
        [SerializeField] private KeyCode m_ShortcutKey = KeyCode.Space;
#endif
        [SerializeField] private bool m_EnableKeyboardShortcut = true;

        [Header("Audio Feedback")]
        [SerializeField] private AudioSource m_AudioSource;
        [SerializeField] private AudioClip m_ButtonPressSound;
        [SerializeField] private AudioClip m_AttackReleaseSound;
        [SerializeField] private AudioClip m_CooldownRejectSound;

        // Runtime state
        private bool m_IsPointerDown = false;
        private float m_PointerDownDuration = 0f;
        private bool m_IsChargingActive = false;
        private Coroutine m_PunchRoutine;
        private Vector3 m_OriginalScale = Vector3.one;

        public int AttackSlot => m_AttackSlot;

        private void Awake()
        {
            if (m_CanvasGroup == null)
            {
                m_CanvasGroup = GetComponent<CanvasGroup>();
                if (m_CanvasGroup == null)
                {
                    m_CanvasGroup = gameObject.AddComponent<CanvasGroup>();
                }
            }

            if (m_PunchTransform == null)
            {
                m_PunchTransform = transform as RectTransform;
            }

            if (m_PunchTransform != null)
            {
                m_OriginalScale = m_PunchTransform.localScale;
            }

            if (m_AudioSource == null)
            {
                m_AudioSource = GetComponent<AudioSource>();
            }

            // Setup Cooldown Radial Image properties if assigned
            if (m_CooldownRadialImage != null)
            {
                m_CooldownRadialImage.type = Image.Type.Filled;
                m_CooldownRadialImage.fillMethod = Image.FillMethod.Radial360;
                m_CooldownRadialImage.fillOrigin = (int)Image.Origin360.Top;
                m_CooldownRadialImage.fillClockwise = false;
            }

            if (m_ChargeProgressImage != null)
            {
                m_ChargeProgressImage.type = Image.Type.Filled;
                m_ChargeProgressImage.fillAmount = 0f;
            }
        }

        private void Start()
        {
            RefreshAttackVisuals();
        }

        private void Update()
        {
            if (m_CombatController == null) return;

            UpdateCooldownVisuals();
            UpdateStaminaVisuals();
            HandleDirectMouseInput();
            HandleKeyboardInput();
            HandlePointerHold();
        }

        public void BindCreature(CreatureCombatController controller, int slot = 0)
        {
            m_CombatController = controller;
            m_AttackSlot = slot;
            RefreshAttackVisuals();
        }

        private void RefreshAttackVisuals()
        {
            if (m_CombatController == null) return;

            AttackData attack = m_CombatController.GetAttack(m_AttackSlot);
            if (attack == null) return;

            if (m_IconImage != null && attack.Icon != null)
            {
                m_IconImage.sprite = attack.Icon;
            }

            if (m_ButtonLabelText != null && !string.IsNullOrEmpty(attack.AttackName))
            {
                m_ButtonLabelText.text = attack.AttackName.ToUpper();
            }
        }

        private void UpdateCooldownVisuals()
        {
            if (m_CombatController == null) return;

            bool onCooldown = m_CombatController.IsSlotOnCooldown(m_AttackSlot);
            float cooldownRatio = m_CombatController.GetNormalizedCooldown(m_AttackSlot);
            float remainingSeconds = m_CombatController.GetRemainingCooldown(m_AttackSlot);

            // Radial cooldown overlay
            if (m_CooldownRadialImage != null)
            {
                m_CooldownRadialImage.enabled = onCooldown;
                m_CooldownRadialImage.fillAmount = cooldownRatio;
            }

            // Cooldown countdown text
            if (m_CooldownText != null)
            {
                if (onCooldown)
                {
                    m_CooldownText.enabled = true;
                    m_CooldownText.text = remainingSeconds >= 1.0f 
                        ? remainingSeconds.ToString("F1") + "s" 
                        : remainingSeconds.ToString("F1");
                }
                else
                {
                    m_CooldownText.enabled = false;
                }
            }
        }

        private void UpdateStaminaVisuals()
        {
            if (m_CombatController == null || m_CombatController.Stats == null) return;

            AttackData attack = m_CombatController.GetAttack(m_AttackSlot);
            bool hasStamina = attack == null || m_CombatController.Stats.HasStamina(attack.StaminaCost);
            bool isAlive = m_CombatController.Stats.IsAlive;

            if (m_IconImage != null)
            {
                if (!isAlive || !hasStamina)
                {
                    m_IconImage.color = m_LowStaminaColor;
                }
                else if (m_IsChargingActive)
                {
                    m_IconImage.color = m_ChargingColor;
                }
                else if (m_IsPointerDown)
                {
                    m_IconImage.color = m_PressedColor;
                }
                else
                {
                    m_IconImage.color = m_ReadyColor;
                }
            }

            if (m_CanvasGroup != null)
            {
                m_CanvasGroup.alpha = (!isAlive || !hasStamina) ? 0.65f : 1.0f;
            }
        }

        private void HandlePointerHold()
        {
            if (!m_IsPointerDown || m_CombatController == null) return;

            m_PointerDownDuration += Time.deltaTime;

            // Check if user has held beyond threshold to initiate charge
            if (!m_IsChargingActive && m_PointerDownDuration >= m_ChargeHoldThreshold)
            {
                AttackData attack = m_CombatController.GetAttack(m_AttackSlot);
                if (attack != null && attack.AllowCharging && m_CombatController.CanAttack(m_AttackSlot))
                {
                    m_IsChargingActive = true;
                    m_CombatController.StartChargingAttack(m_AttackSlot);
                }
            }

            // Update Charge Ring / Progress bar
            if (m_ChargeProgressImage != null)
            {
                if (m_IsChargingActive)
                {
                    m_ChargeProgressImage.enabled = true;
                    m_ChargeProgressImage.fillAmount = m_CombatController.NormalizedCharge;
                }
                else
                {
                    m_ChargeProgressImage.fillAmount = 0f;
                    m_ChargeProgressImage.enabled = false;
                }
            }
        }

        /// <summary>
        /// Direct mouse detection ensures Left Click ALWAYS works even if Unity's EventSystem is misconfigured.
        /// </summary>
        private void HandleDirectMouseInput()
        {
            if (m_PunchTransform == null) return;

#if ENABLE_INPUT_SYSTEM
            var mouse = Mouse.current;
            if (mouse == null) return;

            Vector2 mousePos = mouse.position.ReadValue();
            bool isOverButton = RectTransformUtility.RectangleContainsScreenPoint(m_PunchTransform, mousePos, null);

            if (mouse.leftButton.wasPressedThisFrame && isOverButton)
            {
                if (!m_IsPointerDown)
                {
                    TriggerPointerDown();
                }
            }
            else if (mouse.leftButton.wasReleasedThisFrame && m_IsPointerDown)
            {
                TriggerPointerUp();
            }
#elif ENABLE_LEGACY_INPUT_MANAGER
            Vector2 mousePos = Input.mousePosition;
            bool isOverButton = RectTransformUtility.RectangleContainsScreenPoint(m_PunchTransform, mousePos, null);

            if (Input.GetMouseButtonDown(0) && isOverButton)
            {
                if (!m_IsPointerDown)
                {
                    TriggerPointerDown();
                }
            }
            else if (Input.GetMouseButtonUp(0) && m_IsPointerDown)
            {
                TriggerPointerUp();
            }
#endif
        }

        private void HandleKeyboardInput()
        {
            if (!m_EnableKeyboardShortcut) return;

#if ENABLE_INPUT_SYSTEM
            var keyboard = Keyboard.current;
            if (keyboard != null)
            {
                var keyControl = keyboard[m_ShortcutKey];
                if (keyControl != null && keyControl.wasPressedThisFrame)
                {
                    TriggerPointerDown();
                }
                else if (keyControl != null && keyControl.wasReleasedThisFrame)
                {
                    TriggerPointerUp();
                }
            }

            var gamepad = Gamepad.current;
            if (gamepad != null)
            {
                // South button for slot 0 (A/Cross), West button for slot 1 (X/Square)
                var btn = (m_AttackSlot == 0) ? gamepad.buttonSouth : gamepad.buttonWest;
                if (btn.wasPressedThisFrame)
                {
                    TriggerPointerDown();
                }
                else if (btn.wasReleasedThisFrame)
                {
                    TriggerPointerUp();
                }
            }
#elif ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetKeyDown(m_ShortcutKey))
            {
                TriggerPointerDown();
            }
            else if (Input.GetKeyUp(m_ShortcutKey))
            {
                TriggerPointerUp();
            }
#endif
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (eventData != null && eventData.button != PointerEventData.InputButton.Left) return;
            if (m_IsPointerDown) return; // Prevent double-triggering with direct mouse check
            TriggerPointerDown();
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (eventData != null && eventData.button != PointerEventData.InputButton.Left) return;
            if (!m_IsPointerDown) return;
            TriggerPointerUp();
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            if (m_IsPointerDown)
            {
                CancelButtonInteraction();
            }
        }

        private void TriggerPointerDown()
        {
            if (m_CombatController == null) return;

            AttackData attack = m_CombatController.GetAttack(m_AttackSlot);
            if (m_CombatController.IsSlotOnCooldown(m_AttackSlot) || (attack != null && !m_CombatController.Stats.HasStamina(attack.StaminaCost)))
            {
                PlaySound(m_CooldownRejectSound);
                TriggerRejectWobble();
                return;
            }

            m_IsPointerDown = true;
            m_PointerDownDuration = 0f;
            m_IsChargingActive = false;

            TriggerPunchScale(0.9f);
            PlaySound(m_ButtonPressSound);
        }

        private void TriggerPointerUp()
        {
            if (!m_IsPointerDown || m_CombatController == null) return;

            m_IsPointerDown = false;

            if (m_IsChargingActive)
            {
                // Execute charged attack
                m_CombatController.ReleaseChargeAttack(m_AttackSlot);
                m_IsChargingActive = false;
                PlaySound(m_AttackReleaseSound);
            }
            else
            {
                // Quick tap attack
                m_CombatController.TryExecuteAttack(m_AttackSlot);
                PlaySound(m_AttackReleaseSound);
            }

            if (m_ChargeProgressImage != null)
            {
                m_ChargeProgressImage.fillAmount = 0f;
                m_ChargeProgressImage.enabled = false;
            }

            TriggerPunchScale(1.08f);
        }

        private void CancelButtonInteraction()
        {
            m_IsPointerDown = false;
            if (m_IsChargingActive)
            {
                m_CombatController.CancelCharge();
                m_IsChargingActive = false;
            }

            if (m_ChargeProgressImage != null)
            {
                m_ChargeProgressImage.fillAmount = 0f;
                m_ChargeProgressImage.enabled = false;
            }

            ResetScale();
        }

        private void TriggerPunchScale(float targetScaleFactor)
        {
            if (m_PunchTransform == null) return;

            if (m_PunchRoutine != null)
            {
                StopCoroutine(m_PunchRoutine);
            }
            m_PunchRoutine = StartCoroutine(PunchScaleRoutine(targetScaleFactor));
        }

        private IEnumerator PunchScaleRoutine(float targetScaleFactor)
        {
            Vector3 startScale = m_PunchTransform.localScale;
            Vector3 targetScale = m_OriginalScale * targetScaleFactor;

            float elapsed = 0f;
            float duration = 0.08f;

            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                m_PunchTransform.localScale = Vector3.Lerp(startScale, targetScale, elapsed / duration);
                yield return null;
            }

            // Spring back to original scale
            elapsed = 0f;
            duration = 0.12f;
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                m_PunchTransform.localScale = Vector3.Lerp(targetScale, m_OriginalScale, elapsed / duration);
                yield return null;
            }

            m_PunchTransform.localScale = m_OriginalScale;
            m_PunchRoutine = null;
        }

        private void TriggerRejectWobble()
        {
            if (m_PunchTransform == null) return;
            StartCoroutine(RejectWobbleRoutine());
        }

        private IEnumerator RejectWobbleRoutine()
        {
            Vector3 originalPos = m_PunchTransform.localPosition;
            float elapsed = 0f;
            float duration = 0.15f;
            float magnitude = 8f;

            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float xOffset = Mathf.Sin(elapsed * 50f) * magnitude * (1f - (elapsed / duration));
                m_PunchTransform.localPosition = originalPos + new Vector3(xOffset, 0f, 0f);
                yield return null;
            }

            m_PunchTransform.localPosition = originalPos;
        }

        private void ResetScale()
        {
            if (m_PunchTransform != null)
            {
                m_PunchTransform.localScale = m_OriginalScale;
            }
        }

        private void PlaySound(AudioClip clip)
        {
            if (clip != null && m_AudioSource != null)
            {
                m_AudioSource.PlayOneShot(clip);
            }
        }
    }
}
