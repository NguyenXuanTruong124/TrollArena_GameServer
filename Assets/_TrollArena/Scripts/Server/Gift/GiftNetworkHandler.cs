using NUnit.Framework;
using System;
using System.Collections;
using System.Collections.Generic;
using TrollArena.Server.Room;
using TrollArena.Shared.Gift;
using TrollArena.Shared.Player;
using TrollArena.Shared.Room;
using Unity.Netcode;
using UnityEngine;

namespace TrollArena.Server.Gift
{
    public class GiftNetworkHandler : MonoBehaviour
    {
        [SerializeField] private GiftPickupSystem giftPickupSystem;
        [SerializeField] private PlayerCarrySystem playerCarrySystem;
        [SerializeField] private GiftDepositSystem giftDepositSystem;
        [SerializeField] private GiftScoreSystem giftScoreSystem;
        [SerializeField] private RoomManager roomManager;
        [SerializeField] private GiftNetworkBridge giftNetworkBridge;
        private readonly Dictionary<ulong, Coroutine> depositRoutines = new();
        private void OnEnable()
        {
            GiftNetworkBridge.PickupGiftRequested += HandlePickupGift;
            GiftNetworkBridge.DepositRequested += HandleDepositGift;
            GiftNetworkBridge.DepositCancelRequested += HandleDepositCancelRequest;
            GiftNetworkBridge.ScoreSyncRequested += HandleScoreSyncRequested;
            NetworkPlayerPickupController.ServerGiftPickupCompleted += HandleAnimatedGiftPickup;
            if (roomManager != null) roomManager.RoomStateChanged += HandleRoomStateChanged;
        }

        private void OnDisable()
        {
            GiftNetworkBridge.PickupGiftRequested -= HandlePickupGift;
            GiftNetworkBridge.DepositRequested -= HandleDepositGift;
            GiftNetworkBridge.DepositCancelRequested -= HandleDepositCancelRequest;
            GiftNetworkBridge.ScoreSyncRequested -= HandleScoreSyncRequested;
            NetworkPlayerPickupController.ServerGiftPickupCompleted -= HandleAnimatedGiftPickup;
            if (roomManager != null)
                roomManager.RoomStateChanged -= HandleRoomStateChanged;

            foreach (var entry in depositRoutines)
            {
                if (entry.Value != null)
                    StopCoroutine(entry.Value);

                if (giftDepositSystem != null)
                    giftDepositSystem.CancelDeposit(entry.Key);
            }

            depositRoutines.Clear();
        }
        private bool IsServerReady()
        {
            return NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer;
        }
        private void HandlePickupGift(
            int giftInstanceId,
            ulong clientId,
            GiftNetworkBridge giftNetworkBridge)
        {
            if (!IsServerReady()) return;
            if (giftInstanceId <= 0) return;
            if (giftPickupSystem == null || giftNetworkBridge == null) return;
            // The legacy RPC is a begin request, never an immediate grant.
            giftPickupSystem.TryBeginPickup(giftInstanceId, clientId);
        }


        private void HandleDepositGift(
            ulong clientId,
            GiftNetworkBridge bridge)
        {
            Debug.Log(
        $"[DEPOSIT HANDLER] Client={clientId} | " +
        $"ServerReady={IsServerReady()} | " +
        $"DepositSystem={giftDepositSystem != null} | " +
        $"ScoreSystem={giftScoreSystem != null} | " +
        $"CarrySystem={playerCarrySystem != null} | " +
        $"RoomManager={roomManager != null} | " +
        $"BridgeSpawned={bridge != null && bridge.IsSpawned}"
    );
            if (!IsServerReady()) return;

            if (giftDepositSystem == null ||
                giftScoreSystem == null ||
                playerCarrySystem == null ||
                roomManager == null ||
                bridge == null ||
                !bridge.IsSpawned)
                return;

            if (!roomManager.TryGetRoomByClientId(
                    clientId, out GameRoom room))
            {
                Debug.LogWarning(
                    $"[DEPOSIT FAILED] Room not found | Client={clientId}"
                );
                return;
            }

            if (room == null ||
                room.RoomState != RoomState.IN_MATCH)
                return;

            if (depositRoutines.ContainsKey(clientId))
                return;

            if (!giftDepositSystem.TryStartDeposit(clientId))
            {
                Debug.LogWarning(
                    $"[DEPOSIT FAILED] TryStartDeposit returned FALSE | Client={clientId}"
                );
                bridge.SyncDepositCancelledRpc(bridge.RpcTarget.Single(clientId, RpcTargetUse.Temp));
                return;
            }

            Debug.Log($"[DEPOSIT START SUCCESS] Client={clientId}");

            double startTime = NetworkManager.Singleton.ServerTime.Time;

            float duration = giftDepositSystem.DepositDuration;

            bridge.SyncDepositStartedRpc(
                startTime,
                duration,
                bridge.RpcTarget.Single(
                    clientId,
                    RpcTargetUse.Temp
                )
            );
            depositRoutines[clientId] = null;

            Coroutine routine = StartCoroutine(
                ProcessDeposit(clientId, bridge)
            );

            if (depositRoutines.ContainsKey(clientId))
                depositRoutines[clientId] = routine;

            Debug.Log(
                $"[DEPOSIT] Started | Client={clientId} | " +
                $"Duration={duration}s"
            );
        }

        private IEnumerator ProcessDeposit(
            ulong clientId,
            GiftNetworkBridge bridge)
        {
            DepositResult depositResult = null;
            while (true)
            {
                if (!IsServerReady() || bridge == null || !bridge.IsSpawned)
                {
                    CancelDeposit(clientId);
                    yield break;
                }

                if (!roomManager.TryGetRoomByClientId(clientId, out GameRoom room) || room == null || room.RoomState != RoomState.IN_MATCH)
                {
                    CancelDeposit(clientId);
                    yield break;
                }

                if (giftDepositSystem.TryCompleteDeposit(clientId, out depositResult))
                {
                    break;
                }
                if (!giftDepositSystem.IsDepositing(clientId))
                {
                    depositRoutines.Remove(clientId);
                    bridge.SyncDepositCancelledRpc(bridge.RpcTarget.Single(clientId, RpcTargetUse.Temp));
                    yield break;
                }
                if (!giftDepositSystem.CanContinueDeposit(clientId))
                {
                    CancelDeposit(clientId);
                    yield break;
                }
                yield return null;
            }

            try
            {
                CompleteDeposit(clientId, bridge, depositResult);
            }
            finally
            {
                depositRoutines.Remove(clientId);
            }
        }

        private void CompleteDeposit(
            ulong clientId,
            GiftNetworkBridge bridge,
            DepositResult depositResult)
        {
            if (!IsServerReady() || bridge == null || !bridge.IsSpawned
                || depositResult == null || depositResult.ClientId != clientId)
            {
                CancelDeposit(clientId);
                return;
            }

            if (!roomManager.TryGetRoomByClientId(clientId, out GameRoom room) || room == null || room.RoomState != RoomState.IN_MATCH)
            {
                CancelDeposit(clientId);
                return;
            }

            if (depositResult.DepositedGifts == null || depositResult.DepositedGifts.Length != 1)
            {
                CancelDeposit(clientId);
                return;
            }

            int giftId = depositResult.DepositedGifts[0].GiftId;

            if (!giftScoreSystem.TryCalculateDepositScore(depositResult, out int score))
            {
                CancelDeposit(clientId);
                return;
            }

            if (!giftScoreSystem.CanAddPlayerScore(clientId, score))
            {
                CancelDeposit(clientId);
                return;
            }

            if (!giftScoreSystem.TryGetDepositPopupData(depositResult, out DepositScorePopupData[] popupGiftScores, out DepositComboPopupData popupCombo))
            {
                CancelDeposit(clientId);
                return;
            }

            int totalScore = 0;
            var scoreCommit = new GiftScoreSystem.DepositScoreCommit();
            if (!giftDepositSystem.TryCommitDeposit(clientId, depositResult,
                    () => giftScoreSystem.TryAddPlayerScore(clientId, score, out totalScore, scoreCommit), scoreCommit))
            {
                bool wasDepositing = giftDepositSystem.IsDepositing(clientId);
                CancelDeposit(clientId);
                if (!wasDepositing)
                    bridge.SyncDepositCancelledRpc(bridge.RpcTarget.Single(clientId, RpcTargetUse.Temp));
                return;
            }

            // Carry and score are committed. Publication failures must not restore/re-score Gifts.
            playerCarrySystem.RefreshCarryWeight(clientId);

            Debug.Log(
                $"[DEPOSIT] SUCCESS | Client={clientId} | " +
                $"Gift={giftId} | Earned={score} | Total={totalScore}"
            );

            bridge.SyncDepositCompletedRpc(bridge.RpcTarget.Single(clientId, RpcTargetUse.Temp));

            if (playerCarrySystem.TryCreateSnapshot(clientId, out PlayerCarrySnapshot carrySnapshot))
            {
                bridge.SyncCarrySnapshotRpc(carrySnapshot, GiftNetworkBridge.NextStateRevision(), bridge.RpcTarget.Single(clientId, RpcTargetUse.Temp));
            }

            List<ulong> clientList = new();

            foreach (RoomPlayer player in room.Players.Values)
            {
                if (player == null) continue;
                clientList.Add(player.ClientId);
            }

            if (clientList.Count == 0) return;

            PlayerScoreSnapshot playerScoreSnapshot = new PlayerScoreSnapshot(clientId, totalScore);

            if (room.GameMode == GameMode.TEAM_2V2)
            {
                if (room.Players.TryGetValue(clientId, out RoomPlayer player) && player != null && giftScoreSystem.TryGetTeamScore(room, player.PlayerTeam, out int teamScore))
                {
                    TeamScoreSnapshot teamSnapshot = new TeamScoreSnapshot(player.PlayerTeam, teamScore);

                    bridge.SyncTeamScoreRpc(teamSnapshot, GiftNetworkBridge.NextStateRevision(), bridge.RpcTarget.Group(clientList, RpcTargetUse.Temp));
                }
            }

            bridge.SyncPlayerScoreRpc(playerScoreSnapshot, GiftNetworkBridge.NextStateRevision(), bridge.RpcTarget.Group(clientList, RpcTargetUse.Temp));

            bridge.SyncDepositScorePopupRpc(popupGiftScores, popupCombo, bridge.RpcTarget.Single(clientId, RpcTargetUse.Temp));
        }


        public void CancelDeposit(ulong clientId)
        {
            bool wasDepositing =
                giftDepositSystem != null &&
                giftDepositSystem.IsDepositing(clientId);

            if (depositRoutines.TryGetValue(
                    clientId, out Coroutine routine))
            {
                depositRoutines.Remove(clientId);

                if (routine != null)
                    StopCoroutine(routine);
            }

            if (giftDepositSystem != null)
                giftDepositSystem.CancelDeposit(clientId);

            if (!wasDepositing || !IsServerReady())
                return;
            if (!NetworkManager.Singleton.ConnectedClients.ContainsKey(clientId)) return;
            GiftNetworkBridge bridge = GetActiveGiftBridge();

            if (bridge != null)
            {
                bridge.SyncDepositCancelledRpc(
                    bridge.RpcTarget.Single(
                        clientId,
                        RpcTargetUse.Temp
                    )
                );
            }

            Debug.Log(
                $"[DEPOSIT] Cancelled | Client={clientId}"
            );
        }


        private void HandleRoomStateChanged(GameRoom room)
        {
            if (room == null || room.RoomState == RoomState.IN_MATCH) return;

            List<ulong> toCancel = new();

            foreach (ulong clientId in depositRoutines.Keys)
            {
                if (room.Players.ContainsKey(clientId))
                    toCancel.Add(clientId);
            }

            foreach (ulong clientId in toCancel) CancelDeposit(clientId);
        }

        public void SyncPlayerCarryAfterDeath(
            ulong clientId)
        {
            if (!IsServerReady()) return;

            CancelDeposit(clientId);

            if (playerCarrySystem == null) return;
            GiftNetworkBridge bridge = GetActiveGiftBridge();
            if (bridge == null) return;

            if (!NetworkManager.Singleton.ConnectedClients.ContainsKey(clientId)) return;
            if (!playerCarrySystem.TryCreateSnapshot(clientId, out PlayerCarrySnapshot snapshot)) return;

            bridge.SyncCarrySnapshotRpc(snapshot, GiftNetworkBridge.NextStateRevision(), bridge.RpcTarget.Single(clientId, RpcTargetUse.Temp));

        }
        private void HandleAnimatedGiftPickup(
            ulong clientId,
            int giftInstanceId)
        {
            if (giftPickupSystem == null)
            {
                Debug.LogError("[GIFT] GiftPickupSystem is NULL");
                return;
            }

            GiftNetworkBridge bridge = GetActiveGiftBridge();

            if (bridge == null)
            {
                Debug.LogError("[GIFT] No active GiftNetworkBridge on Server");
                return;
            }

            if (!giftPickupSystem.TryPickUp(
                    giftInstanceId,
                    clientId,
                    out _))
            {
                Debug.LogWarning(
                    $"[GIFT] TryPickUp FAILED | Client={clientId}, Gift={giftInstanceId}"
                );
                return;
            }

        }
        private GiftNetworkBridge GetActiveGiftBridge()
        {
            if (giftNetworkBridge != null && giftNetworkBridge.IsSpawned)
                return giftNetworkBridge;

            GiftNetworkBridge[] bridges =
                FindObjectsByType<GiftNetworkBridge>(
                    FindObjectsSortMode.None
                );

            foreach (GiftNetworkBridge bridge in bridges)
            {
                if (bridge != null && bridge.IsServer && bridge.IsSpawned)
                {
                    giftNetworkBridge = bridge;
                    return bridge;
                }
            }

            return null;
        }

        public void ServerInterruptDeposit(
            ulong victimClientId,
            string reason)
        {
            if (!IsServerReady()) return;

            if (giftDepositSystem == null ||
                !giftDepositSystem.IsDepositing(victimClientId))
                return;

            CancelDeposit(victimClientId);

            Debug.Log(
                $"[DEPOSIT INTERRUPTED] " +
                $"Client={victimClientId} | Reason={reason}"
            );
        }

        private void HandleDepositCancelRequest(
            ulong clientId,
            GiftNetworkBridge bridge)
        {
            if (!IsServerReady())
                return;

            if (giftDepositSystem == null ||
                !giftDepositSystem.IsDepositing(clientId))
                return;

            CancelDeposit(clientId);

            Debug.Log(
                $"[DEPOSIT] Player released F | Client={clientId}"
            );
        }

        private void HandleScoreSyncRequested(ulong clientId, GiftNetworkBridge bridge)
        {
            if (bridge == null || giftScoreSystem == null || roomManager == null) return;
            if (!roomManager.TryGetPlayerRoom(clientId, out GameRoom room)) return;

            Debug.Log($"[SCORE] Handling ScoreSyncRequested for ClientId={clientId} in Room={room.RoomId}");

            foreach (var p in room.Players.Values)
            {
                if (giftScoreSystem.TryGetPlayerScore(p.ClientId, out int pScore))
                {
                    var scoreSnap = new PlayerScoreSnapshot(p.ClientId, pScore);
                    bridge.SyncPlayerScoreRpc(scoreSnap, GiftNetworkBridge.NextStateRevision(), bridge.RpcTarget.Single(clientId, RpcTargetUse.Temp));
                }
            }

            if (room.GameMode == GameMode.TEAM_2V2)
            {
                if (giftScoreSystem.TryGetTeamScore(room, PlayerTeam.TEAM_A, out int teamAScore))
                {
                    bridge.SyncTeamScoreRpc(new TeamScoreSnapshot(PlayerTeam.TEAM_A, teamAScore), GiftNetworkBridge.NextStateRevision(), bridge.RpcTarget.Single(clientId, RpcTargetUse.Temp));
                }
                if (giftScoreSystem.TryGetTeamScore(room, PlayerTeam.TEAM_B, out int teamBScore))
                {
                    bridge.SyncTeamScoreRpc(new TeamScoreSnapshot(PlayerTeam.TEAM_B, teamBScore), GiftNetworkBridge.NextStateRevision(), bridge.RpcTarget.Single(clientId, RpcTargetUse.Temp));
                }
            }
        }
    }
}
