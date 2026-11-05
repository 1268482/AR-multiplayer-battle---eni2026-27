using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Fusion;
using ARArena.Networking;
using ARArena.UI;

namespace ARArena.Networking
{
    /// <summary>
    /// Separate Network HUD Adapter that binds NetworkBattleManager events to existing ArenaHUDController
    /// and displays multiplayer connection state, turn status, and win/lose announcements.
    /// Keeps UI separate from network code!
    /// </summary>
    public class NetworkHUDAdapter : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private ArenaHUDController m_ArenaHUD;
        [SerializeField] private NetworkRunnerHandler m_RunnerHandler;

        [Header("Multiplayer UI Elements")]
        [SerializeField] private GameObject m_LobbyPanel;
        [SerializeField] private Button m_HostButton;
        [SerializeField] private Button m_JoinButton;
        [SerializeField] private TMP_Text m_StatusText;
        [SerializeField] private TMP_Text m_TurnIndicatorText;

        private void Start()
        {
            if (m_ArenaHUD == null)
            {
                m_ArenaHUD = FindAnyObjectByType<ArenaHUDController>();
            }

            if (m_RunnerHandler == null)
            {
                m_RunnerHandler = FindAnyObjectByType<NetworkRunnerHandler>();
            }

            if (m_HostButton != null)
            {
                m_HostButton.onClick.AddListener(() => OnHostClicked());
            }

            if (m_JoinButton != null)
            {
                m_JoinButton.onClick.AddListener(() => OnJoinClicked());
            }

            if (m_RunnerHandler != null)
            {
                m_RunnerHandler.OnStatusMessageEvent += HandleStatusMessage;
            }
        }

        private void Update()
        {
            if (NetworkBattleManager.Instance != null && m_RunnerHandler != null && m_RunnerHandler.IsRunning)
            {
                // Update Turn Indicator
                if (m_TurnIndicatorText != null)
                {
                    bool isMyTurn = NetworkBattleManager.Instance.IsPlayerTurn(m_RunnerHandler.Runner.LocalPlayer);
                    m_TurnIndicatorText.text = isMyTurn ? "<color=#00FF88>YOUR TURN</color>" : "<color=#FF4444>OPPONENT'S TURN</color>";
                }
            }
        }

        private async void OnHostClicked()
        {
            SetStatus("Hosting session...");
            if (m_RunnerHandler != null)
            {
                await m_RunnerHandler.StartSession(GameMode.Host);
                if (m_LobbyPanel != null) m_LobbyPanel.SetActive(false);
            }
        }

        private async void OnJoinClicked()
        {
            SetStatus("Joining session...");
            if (m_RunnerHandler != null)
            {
                await m_RunnerHandler.StartSession(GameMode.Client);
                if (m_LobbyPanel != null) m_LobbyPanel.SetActive(false);
            }
        }

        private void HandleStatusMessage(NetworkRunner runner, string message)
        {
            SetStatus(message);
            if (m_ArenaHUD != null)
            {
                m_ArenaHUD.ShowAnnouncement(message, 3f);
            }
        }

        private void SetStatus(string text)
        {
            if (m_StatusText != null)
            {
                m_StatusText.text = text;
            }
        }
    }
}
