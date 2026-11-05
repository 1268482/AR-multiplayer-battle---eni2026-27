using System;
using System.Collections.Generic;
using UnityEngine;
using Fusion;
using ARArena.BattleCore.Data;
using ARArena.BattleCore.State;
using ARArena.BattleCore.Commands;
using ARArena.BattleCore.Simulation;
using ARArena.BattleCore.Events;

namespace ARArena.Networking
{
    public enum BattleGameState
    {
        LobbyWaitingForPlayers = 0,
        BattleInProgress = 1,
        Finished = 2
    }

    public class NetworkBattleManager : NetworkBehaviour
    {
        public static NetworkBattleManager Instance { get; private set; }

        [Header("Player Assignment")]
        [Networked] public PlayerRef Player1 { get; set; }
        [Networked] public PlayerRef Player2 { get; set; }

        [Header("State Machine")]
        [Networked] public BattleGameState CurrentState { get; set; }
        [Networked] public PlayerRef WinnerPlayer { get; set; }
        [Networked] public int RoundNumber { get; set; }
        [Networked] public float RoundTimer { get; set; }
        [Networked] public float MatchTimer { get; set; }

        [Header("Battle Core State")]
        [Networked] public PlayerState P1State { get; set; }
        [Networked] public PlayerState P2State { get; set; }
        [Networked] public NetworkRNG Rng { get; set; }

        // Local input cache
        private BattleInput m_LocalInput;
        
        // Battle config & chart
        private BattleConfig m_Config;
        private ElementChart m_Chart;
        public BattleConfig Config => m_Config;

        public event Action<BattleGameState> OnGameStateChanged;
        public event Action<PlayerRef> OnPlayerAssigned;
        public event Action<PlayerRef> OnWinnerDeclared;
        public event Action<BattleEvent> OnBattleEvent; // For the presentation layer

        private ChangeDetector m_Changes;

        private void Awake()
        {
            if (Instance == null)
            {
                Instance = this;
            }
            m_Config = new BattleConfig();
            m_Chart = new ElementChart();
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        public override void Spawned()
        {
            m_Changes = GetChangeDetector(ChangeDetector.Source.SimulationState);

            if (Object.HasStateAuthority)
            {
                CurrentState = BattleGameState.LobbyWaitingForPlayers;
            }
        }

        public override void Render()
        {
            foreach (var change in m_Changes.DetectChanges(this))
            {
                switch (change)
                {
                    case nameof(CurrentState):
                        OnGameStateChanged?.Invoke(CurrentState);
                        break;
                    case nameof(WinnerPlayer):
                        if (WinnerPlayer != PlayerRef.None)
                        {
                            OnWinnerDeclared?.Invoke(WinnerPlayer);
                        }
                        break;
                }
            }
        }

        public bool IsPlayerTurn(PlayerRef player)
        {
            if (CurrentState != BattleGameState.BattleInProgress) return false;
            if (player == Player1) return !P1State.TurnSkippedThisRound;
            if (player == Player2) return !P2State.TurnSkippedThisRound;
            return false;
        }


        public void SubmitLocalCommand(BattleCommandType type, int targetIndex = 0, PlayerSkillType skillType = PlayerSkillType.FreeSkill3)
        {
            m_LocalInput.CommandType = type;
            m_LocalInput.TargetIndex = targetIndex;
            m_LocalInput.PlayerSkill = skillType;
            m_LocalInput.IsSubmitted = true;
        }

        public BattleInput GetLocalInput()
        {
            // Latched input: return copy without clearing IsSubmitted.
            // Will be sent continuously on OnInput ticks until round resolution clears it.
            return m_LocalInput;
        }

        public void ClearLocalInput()
        {
            m_LocalInput.IsSubmitted = false;
            m_LocalInput.CommandType = BattleCommandType.None;
        }

        public override void FixedUpdateNetwork()
        {
            if (CurrentState != BattleGameState.BattleInProgress) return;
            if (!Object.HasStateAuthority) return;

            RoundTimer += Runner.DeltaTime;

            bool p1HasInput = Runner.TryGetInputForPlayer(Player1, out BattleInput p1Input);
            bool p2HasInput = Runner.TryGetInputForPlayer(Player2, out BattleInput p2Input);

            bool p1Submitted = p1HasInput && p1Input.IsSubmitted;
            bool p2Submitted = p2HasInput && p2Input.IsSubmitted;

            bool timerExpired = RoundTimer >= m_Config.TurnTimerSeconds;

            if ((p1Submitted && p2Submitted) || timerExpired)
            {
                ResolveRound(p1Submitted ? p1Input : default, p2Submitted ? p2Input : default, timerExpired);
            }
        }

        private void ResolveRound(BattleInput p1Input, BattleInput p2Input, bool timerExpired)
        {
            // Capture the replicated RNG state; mutations to the local copy are written back below.
            var rng = Rng;

            // Reconstruct BattleState for the resolver — no lead bonuses here (applied once at StartBattle)
            BattleState state = new BattleState(P1State, P2State, m_Config, m_Chart, max => (int)rng.Next((uint)max))
            {
                RoundNumber = this.RoundNumber,
                MatchTimerSeconds = this.MatchTimer
            };

            IBattleCommand cmd1 = timerExpired && !p1Input.IsSubmitted ? new BraceCommand() : MapInputToCommand(p1Input);
            IBattleCommand cmd2 = timerExpired && !p2Input.IsSubmitted ? new BraceCommand() : MapInputToCommand(p2Input);

            List<BattleEvent> log = new List<BattleEvent>();

            BattleResolver.ResolveRound(state, cmd1, cmd2, log);

            // Write back all mutated networked state explicitly
            P1State = state.Players[0];
            P2State = state.Players[1];
            Rng = rng; // write RNG state back so next round uses the advanced sequence
            this.RoundNumber = state.RoundNumber;
            this.MatchTimer = state.MatchTimerSeconds;
            this.RoundTimer = 0f; // Reset for next round

            // Replicate events via RPC for presentation layer
            foreach (var evt in log)
            {
                if (evt.Type == BattleEventType.MatchEnded)
                {
                    WinnerPlayer = evt.PlayerIndex == 0 ? Player1 : Player2;
                    CurrentState = BattleGameState.Finished;
                }
                
                RPC_BroadcastEvent((int)evt.Type, evt.PlayerIndex, evt.TargetPlayerIndex, evt.Amount, evt.Flag, (int)evt.Status, (int)evt.PlayerSkill, evt.Message);
            }

            // Clear latched local input across all clients now that state authority has resolved the round
            RPC_ClearLocalInput();
        }

        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        private void RPC_ClearLocalInput()
        {
            ClearLocalInput();
        }

        private IBattleCommand MapInputToCommand(BattleInput input)
        {
            if (!input.IsSubmitted) return new BraceCommand();

            switch (input.CommandType)
            {
                case BattleCommandType.UseSkill1: return new UseSkill1Command();
                case BattleCommandType.UseSkill2: return new UseSkill2Command();
                case BattleCommandType.UseSkill3: return new UseSkill3Command();
                case BattleCommandType.Brace: return new BraceCommand();
                case BattleCommandType.UsePlayerSkill: return new UsePlayerSkillCommand(input.PlayerSkill);
                case BattleCommandType.SwapCreature: return new SwapCreatureCommand(input.TargetIndex);
                default: return new BraceCommand();
            }
        }

        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        private void RPC_BroadcastEvent(int type, int pIdx, int tIdx, float amount, bool flag, int status, int pSkill, string msg)
        {
            var evt = new BattleEvent((BattleEventType)type, pIdx, msg)
            {
                TargetPlayerIndex = tIdx,
                Amount = amount,
                Flag = flag,
                Status = (StatusType)status,
                PlayerSkill = (PlayerSkillType)pSkill
            };
            OnBattleEvent?.Invoke(evt);
        }

        #region Player Connection Management
        public void HandlePlayerJoined(PlayerRef player)
        {
            if (!Object.HasStateAuthority) return;

            if (Player1 == PlayerRef.None)
            {
                Player1 = player;
                Debug.Log($"[NetworkBattleManager] Assigned Player 1: {player.PlayerId}");
                OnPlayerAssigned?.Invoke(player);
            }
            else if (Player2 == PlayerRef.None && player != Player1)
            {
                Player2 = player;
                Debug.Log($"[NetworkBattleManager] Assigned Player 2: {player.PlayerId}");
                OnPlayerAssigned?.Invoke(player);

                StartBattle();
            }
        }

        public void HandlePlayerLeft(PlayerRef player)
        {
            if (!Object.HasStateAuthority) return;

            if (player == Player1)
            {
                Player1 = PlayerRef.None;
                if (Player2 != PlayerRef.None) DeclareWinner(Player2, "Player 1 disconnected!");
            }
            else if (player == Player2)
            {
                Player2 = PlayerRef.None;
                if (Player1 != PlayerRef.None) DeclareWinner(Player1, "Player 2 disconnected!");
            }

            CurrentState = BattleGameState.LobbyWaitingForPlayers;
        }

        public void DeclareWinner(PlayerRef winner, string reason)
        {
            if (!Object.HasStateAuthority) return;
            WinnerPlayer = winner;
            CurrentState = BattleGameState.Finished;
            Debug.Log($"[NetworkBattleManager] BATTLE FINISHED! Winner: Player {winner.PlayerId}. Reason: {reason}");
        }
        #endregion

        #region Initialization
        public void StartBattle()
        {
            if (!Object.HasStateAuthority) return;
            
            var p1Defs = new CreatureDefinition[] { CreatureDefinition.CreateFire(), CreatureDefinition.CreatePlant(), CreatureDefinition.CreateWind(), CreatureDefinition.CreateStone() };
            var p2Defs = new CreatureDefinition[] { CreatureDefinition.CreatePlant(), CreatureDefinition.CreateFire(), CreatureDefinition.CreateStone(), CreatureDefinition.CreateWind() };

            var p1 = new PlayerState(p1Defs, m_Config);
            var p2 = new PlayerState(p2Defs, m_Config);

            // Apply Plant lead bonus exactly once (Bug 3 fix: must not run in BattleState constructor every round)
            PlayerState.ApplyMatchStartLeadBonuses(ref p1, ref p2);

            P1State = p1;
            P2State = p2;

            // Seed the deterministic RNG once per match using the current simulation tick as entropy.
            // [Networked] ensures the same seed is replicated to all clients. (Bug 2 fix)
            Rng = new NetworkRNG(Runner.Tick);

            RoundNumber = 1;
            RoundTimer = 0f;
            MatchTimer = m_Config.MatchTimerSeconds;
            
            CurrentState = BattleGameState.BattleInProgress;
            Debug.Log($"[NetworkBattleManager] BATTLE STARTED! RNG seeded at tick {Runner.Tick}.");
        }
        #endregion
    }
}
