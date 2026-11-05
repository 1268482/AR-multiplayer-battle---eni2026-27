using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Fusion;
using ARArena.Networking;
using ARArena.UI;

namespace ARArena.Networking
{
    /// <summary>
    /// Network HUD and Lobby Adapter that coordinates Photon Fusion session connection,
    /// room code hosting/joining, waiting overlays, and in-game turn/match timer displays.
    /// </summary>
    public class NetworkHUDAdapter : MonoBehaviour
    {
        [Header("System References")]
        [SerializeField] private ArenaHUDController m_ArenaHUD;
        [SerializeField] private NetworkRunnerHandler m_RunnerHandler;

        [Header("Lobby Panel Elements")]
        [SerializeField] private GameObject m_LobbyPanel;
        [SerializeField] private TMP_InputField m_RoomCodeInput;
        [SerializeField] private Button m_HostButton;
        [SerializeField] private Button m_JoinButton;
        [SerializeField] private Button m_QuickPlayButton;
        [SerializeField] private TMP_Text m_StatusText;

        [Header("Waiting Room Elements")]
        [SerializeField] private GameObject m_WaitingPanel;
        [SerializeField] private TMP_Text m_WaitingRoomCodeText;
        [SerializeField] private TMP_Text m_WaitingStatusText;
        [SerializeField] private Button m_CancelWaitingButton;

        [Header("In-Battle Displays")]
        [SerializeField] private GameObject m_BattleHUDGroup;
        [SerializeField] private TMP_Text m_TurnIndicatorText;
        [SerializeField] private TMP_Text m_RoundTimerText;
        [SerializeField] private TMP_Text m_RoundNumberText;

        [Header("Game Over Elements")]
        [SerializeField] private GameObject m_GameOverPanel;
        [SerializeField] private TMP_Text m_GameOverTitleText;
        [SerializeField] private TMP_Text m_GameOverSubtitleText;
        [SerializeField] private Button m_ReturnToLobbyButton;

        private string m_CurrentRoomName = "";
        private bool m_EventsSubscribed = false;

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

            // Hook UI Buttons
            if (m_HostButton != null) m_HostButton.onClick.AddListener(OnHostClicked);
            if (m_JoinButton != null) m_JoinButton.onClick.AddListener(OnJoinClicked);
            if (m_QuickPlayButton != null) m_QuickPlayButton.onClick.AddListener(OnQuickPlayClicked);
            if (m_CancelWaitingButton != null) m_CancelWaitingButton.onClick.AddListener(OnCancelClicked);
            if (m_ReturnToLobbyButton != null) m_ReturnToLobbyButton.onClick.AddListener(OnReturnToLobbyClicked);

            if (m_RunnerHandler != null)
            {
                m_RunnerHandler.OnStatusMessageEvent += HandleStatusMessage;
            }

            ShowLobbyView();
        }

        private void OnDestroy()
        {
            UnsubscribeBattleEvents();
        }

        private void Update()
        {
            if (NetworkBattleManager.Instance == null || m_RunnerHandler == null || !m_RunnerHandler.IsRunning)
            {
                return;
            }

            EnsureBattleEventsSubscribed();

            var mgr = NetworkBattleManager.Instance;
            if (mgr.CurrentState == BattleGameState.BattleInProgress)
            {
                // Turn Indicator
                if (m_TurnIndicatorText != null)
                {
                    bool isMyTurn = mgr.IsPlayerTurn(m_RunnerHandler.Runner.LocalPlayer);
                    m_TurnIndicatorText.text = isMyTurn 
                        ? "<color=#00FF88>YOUR TURN</color>" 
                        : "<color=#FF8844>WAITING FOR OPPONENT</color>";
                }

                // Round Timer
                if (m_RoundTimerText != null && mgr.Config != null)
                {
                    float remaining = Mathf.Max(0f, mgr.Config.TurnTimerSeconds - mgr.RoundTimer);
                    m_RoundTimerText.text = $"{remaining:0.0}s";
                }

                // Round Number
                if (m_RoundNumberText != null)
                {
                    m_RoundNumberText.text = $"ROUND {mgr.RoundNumber}";
                }
            }
        }

        #region Lobby UI Actions
        private void OnHostClicked()
        {
            string code = (m_RoomCodeInput != null && !string.IsNullOrWhiteSpace(m_RoomCodeInput.text))
                ? m_RoomCodeInput.text.Trim().ToUpperInvariant()
                : "";

            SetStatus("Creating room on Photon Cloud...");
            ShowWaitingView(string.IsNullOrEmpty(code) ? "GENERATING..." : code, "Starting Host Session...");
            
            if (m_RunnerHandler != null)
            {
                m_RunnerHandler.HostGame(code);
            }
        }

        private void OnJoinClicked()
        {
            string code = (m_RoomCodeInput != null && !string.IsNullOrWhiteSpace(m_RoomCodeInput.text))
                ? m_RoomCodeInput.text.Trim().ToUpperInvariant()
                : "ARARENA_ROOM";

            SetStatus($"Joining room '{code}'...");
            ShowWaitingView(code, "Connecting to host...");

            if (m_RunnerHandler != null)
            {
                m_RunnerHandler.JoinGame(code);
            }
        }

        private void OnQuickPlayClicked()
        {
            SetStatus("Searching for Quick Play match...");
            ShowWaitingView("QUICK_PLAY", "Connecting to shared match...");

            if (m_RunnerHandler != null)
            {
                m_RunnerHandler.QuickPlay();
            }
        }

        private void OnCancelClicked()
        {
            SetStatus("Match cancelled.");
            if (m_RunnerHandler != null)
            {
                m_RunnerHandler.Disconnect();
            }
            ShowLobbyView();
        }

        private void OnReturnToLobbyClicked()
        {
            if (m_RunnerHandler != null)
            {
                m_RunnerHandler.Disconnect();
            }
            ShowLobbyView();
        }
        #endregion

        #region Battle Events & State Handling
        private void EnsureBattleEventsSubscribed()
        {
            if (!m_EventsSubscribed && NetworkBattleManager.Instance != null)
            {
                NetworkBattleManager.Instance.OnGameStateChanged += HandleGameStateChanged;
                NetworkBattleManager.Instance.OnWinnerDeclared += HandleWinnerDeclared;
                m_EventsSubscribed = true;
            }
        }

        private void UnsubscribeBattleEvents()
        {
            if (m_EventsSubscribed && NetworkBattleManager.Instance != null)
            {
                NetworkBattleManager.Instance.OnGameStateChanged -= HandleGameStateChanged;
                NetworkBattleManager.Instance.OnWinnerDeclared -= HandleWinnerDeclared;
                m_EventsSubscribed = false;
            }
        }

        private void HandleGameStateChanged(BattleGameState state)
        {
            switch (state)
            {
                case BattleGameState.LobbyWaitingForPlayers:
                    if (m_RunnerHandler != null && m_RunnerHandler.IsRunning)
                    {
                        ShowWaitingView(m_CurrentRoomName, "Player 1 connected. Waiting for Player 2...");
                    }
                    else
                    {
                        ShowLobbyView();
                    }
                    break;

                case BattleGameState.BattleInProgress:
                    ShowBattleView();
                    if (m_ArenaHUD != null)
                    {
                        m_ArenaHUD.ShowAnnouncement("BATTLE STARTED! Choose your action!", 3.5f);
                    }
                    break;

                case BattleGameState.Finished:
                    // Handled in HandleWinnerDeclared
                    break;
            }
        }

        private void HandleWinnerDeclared(PlayerRef winner)
        {
            if (m_GameOverPanel != null)
            {
                m_GameOverPanel.SetActive(true);
            }

            bool isLocalWinner = (m_RunnerHandler != null && m_RunnerHandler.Runner != null && winner == m_RunnerHandler.Runner.LocalPlayer);

            if (m_GameOverTitleText != null)
            {
                m_GameOverTitleText.text = isLocalWinner
                    ? "<color=#00FF88>VICTORY!</color>"
                    : "<color=#FF4444>DEFEAT</color>";
            }

            if (m_GameOverSubtitleText != null)
            {
                m_GameOverSubtitleText.text = isLocalWinner
                    ? "Congratulations! You defeated your opponent."
                    : "Your creatures were defeated in battle.";
            }

            if (m_ArenaHUD != null)
            {
                string msg = isLocalWinner ? "VICTORY! YOU WON!" : "DEFEAT! OPPONENT WON!";
                m_ArenaHUD.ShowAnnouncement(msg, 5f);
            }
        }

        private void HandleStatusMessage(NetworkRunner runner, string message)
        {
            SetStatus(message);

            if (m_WaitingStatusText != null && m_WaitingPanel != null && m_WaitingPanel.activeSelf)
            {
                m_WaitingStatusText.text = message;
            }
        }
        #endregion

        #region View Switching Helpers
        public void ShowLobbyView()
        {
            if (m_LobbyPanel != null) m_LobbyPanel.SetActive(true);
            if (m_WaitingPanel != null) m_WaitingPanel.SetActive(false);
            if (m_GameOverPanel != null) m_GameOverPanel.SetActive(false);
            if (m_BattleHUDGroup != null) m_BattleHUDGroup.SetActive(false);
        }

        public void ShowWaitingView(string roomCode, string message = "Waiting for players...")
        {
            m_CurrentRoomName = roomCode;

            if (m_LobbyPanel != null) m_LobbyPanel.SetActive(false);
            if (m_WaitingPanel != null) m_WaitingPanel.SetActive(true);
            if (m_GameOverPanel != null) m_GameOverPanel.SetActive(false);
            if (m_BattleHUDGroup != null) m_BattleHUDGroup.SetActive(false);

            if (m_WaitingRoomCodeText != null)
            {
                m_WaitingRoomCodeText.text = $"ROOM CODE: <color=#FFCC00><b>{roomCode}</b></color>";
            }

            if (m_WaitingStatusText != null)
            {
                m_WaitingStatusText.text = message;
            }
        }

        public void ShowBattleView()
        {
            if (m_LobbyPanel != null) m_LobbyPanel.SetActive(false);
            if (m_WaitingPanel != null) m_WaitingPanel.SetActive(false);
            if (m_GameOverPanel != null) m_GameOverPanel.SetActive(false);
            if (m_BattleHUDGroup != null) m_BattleHUDGroup.SetActive(true);
        }

        private void SetStatus(string text)
        {
            if (m_StatusText != null)
            {
                m_StatusText.text = text;
            }
        }
        #endregion
    }
}
