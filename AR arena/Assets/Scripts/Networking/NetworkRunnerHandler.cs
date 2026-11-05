using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using Fusion;
using Fusion.Sockets;

namespace ARArena.Networking
{
    /// <summary>
    /// Manages Photon Fusion 2 NetworkRunner lifecycle, session hosting/joining,
    /// and player connection callbacks.
    /// </summary>
    public class NetworkRunnerHandler : MonoBehaviour, INetworkRunnerCallbacks
    {
        [Header("Runner Configuration")]
        [SerializeField] private NetworkRunner m_RunnerPrefab;
        [SerializeField] private GameMode m_DefaultGameMode = GameMode.AutoHostOrClient;
        [SerializeField] private string m_DefaultSessionName = "ARArena_Room";

        private NetworkRunner m_Runner;

        public NetworkRunner Runner => m_Runner;
        public bool IsRunning => m_Runner != null && m_Runner.IsRunning;

        public event Action<NetworkRunner, PlayerRef> OnPlayerJoinedEvent;
        public event Action<NetworkRunner, PlayerRef> OnPlayerLeftEvent;
        public event Action<NetworkRunner, string> OnStatusMessageEvent;

        public async Task<StartGameResult> StartSession(GameMode mode, string sessionName = null)
        {
            if (m_Runner == null)
            {
                m_Runner = gameObject.GetComponent<NetworkRunner>();
                if (m_Runner == null)
                {
                    m_Runner = gameObject.AddComponent<NetworkRunner>();
                }
            }

            m_Runner.ProvideInput = true;
            m_Runner.AddCallbacks(this);

            var sceneManager = m_Runner.GetComponent<INetworkSceneManager>();
            if (sceneManager == null)
            {
                sceneManager = gameObject.AddComponent<NetworkSceneManagerDefault>();
            }

            string room = string.IsNullOrEmpty(sessionName) ? m_DefaultSessionName : sessionName;

            var result = await m_Runner.StartGame(new StartGameArgs()
            {
                GameMode = mode,
                SessionName = room,
                SceneManager = sceneManager,
                PlayerCount = 2
            });

            if (result.Ok)
            {
                OnStatusMessageEvent?.Invoke(m_Runner, $"Session '{room}' started as {mode}");
            }
            else
            {
                OnStatusMessageEvent?.Invoke(m_Runner, $"Failed to start session: {result.ShutdownReason}");
            }

            return result;
        }

        public async void JoinOrCreateRoom()
        {
            await StartSession(m_DefaultGameMode, m_DefaultSessionName);
        }

        public void Disconnect()
        {
            if (m_Runner != null && m_Runner.IsRunning)
            {
                m_Runner.Shutdown();
            }
        }

        #region INetworkRunnerCallbacks
        public void OnPlayerJoined(NetworkRunner runner, PlayerRef player)
        {
            Debug.Log($"[NetworkRunnerHandler] Player Joined: {player.PlayerId}");
            OnPlayerJoinedEvent?.Invoke(runner, player);
        }

        public void OnPlayerLeft(NetworkRunner runner, PlayerRef player)
        {
            Debug.Log($"[NetworkRunnerHandler] Player Left: {player.PlayerId}");
            OnPlayerLeftEvent?.Invoke(runner, player);
        }

        public void OnInput(NetworkRunner runner, NetworkInput input)
        {
            if (NetworkBattleManager.Instance != null)
            {
                var localInput = NetworkBattleManager.Instance.GetLocalInput();
                if (localInput.IsSubmitted)
                {
                    input.Set(localInput);
                }
            }
        }
        public void OnInputMissing(NetworkRunner runner, PlayerRef player, NetworkInput input) { }
        public void OnShutdown(NetworkRunner runner, ShutdownReason shutdownReason) 
        {
            Debug.Log($"[NetworkRunnerHandler] Runner Shutdown: {shutdownReason}");
            OnStatusMessageEvent?.Invoke(runner, $"Disconnected: {shutdownReason}");
        }
        public void OnConnectedToServer(NetworkRunner runner) { }
        public void OnDisconnectedFromServer(NetworkRunner runner, NetDisconnectReason reason) { }
        public void OnConnectRequest(NetworkRunner runner, NetworkRunnerCallbackArgs.ConnectRequest request, byte[] token) { }
        public void OnConnectFailed(NetworkRunner runner, NetAddress remoteAddress, NetConnectFailedReason reason) { }
        public void OnUserSimulationMessage(NetworkRunner runner, SimulationMessagePtr message) { }
        public void OnSessionListUpdated(NetworkRunner runner, List<SessionInfo> sessionList) { }
        public void OnCustomAuthenticationResponse(NetworkRunner runner, Dictionary<string, object> data) { }
        public void OnHostMigration(NetworkRunner runner, HostMigrationToken hostMigrationToken) { }
        public void OnReliableDataReceived(NetworkRunner runner, PlayerRef player, ReliableKey key, ArraySegment<byte> data) { }
        public void OnReliableDataReceived(NetworkRunner runner, PlayerRef player, ReliableKey key, ReadOnlySpan<byte> data) { }
        public void OnReliableDataProgress(NetworkRunner runner, PlayerRef player, ReliableKey key, float progress) { }
        public void OnSceneLoadDone(NetworkRunner runner) { }
        public void OnSceneLoadStart(NetworkRunner runner) { }
        public void OnObjectExitAOI(NetworkRunner runner, NetworkObject obj, PlayerRef player) { }
        public void OnObjectEnterAOI(NetworkRunner runner, NetworkObject obj, PlayerRef player) { }
        #endregion
    }
}
