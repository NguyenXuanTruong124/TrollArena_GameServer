using NUnit.Framework;
using System;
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
        private void OnEnable()
        {
            GiftNetworkBridge.PickupGiftRequested += HandlePickupGift;
            GiftNetworkBridge.DepositRequested += HandleDepositGift;
            NetworkPlayerPickupController.ServerGiftPickupCompleted += HandleAnimatedGiftPickup;
        }

        private void OnDisable()
        {
            GiftNetworkBridge.PickupGiftRequested -= HandlePickupGift;
            GiftNetworkBridge.DepositRequested -= HandleDepositGift;
            NetworkPlayerPickupController.ServerGiftPickupCompleted -= HandleAnimatedGiftPickup;
        }

        private void HandlePickupGift(
            int giftInstanceId,
            ulong clientId,
            GiftNetworkBridge giftNetworkBridge)
        {
            if (giftInstanceId <= 0)
            {
                Debug.Log("Invalid instance id");
                return;
            }
            if (giftPickupSystem == null)
            {
                Debug.Log("gift is null");
                return;
            }
            if(!giftPickupSystem.TryPickUp(giftInstanceId, clientId, out PlayerCarrySnapshot playerCarrySnapshot))
            {
                return;
            }
            giftNetworkBridge.SyncCarrySnapshotRpc(playerCarrySnapshot, giftNetworkBridge.RpcTarget.Single(clientId, RpcTargetUse.Temp));
        }

        private void HandleDepositGift(
            ulong clientId,
            GiftNetworkBridge giftNetworkBridge)
        {
            Debug.Log($"[DEPOSIT] Request received | ClientId={clientId}");

            if (giftDepositSystem == null)
            {
                Debug.LogError("[DEPOSIT] FAILED | GiftDepositSystem is null");
                return;
            }
            if (giftScoreSystem == null)
            {
                Debug.LogError("[DEPOSIT] GiftScoreSystem is null");
                return;
            }

            if (playerCarrySystem == null)
            {
                Debug.LogError("[DEPOSIT] FAILED | PlayerCarrySystem is null");
                return;
            }

            if (giftNetworkBridge == null)
            {
                Debug.LogError("[DEPOSIT] FAILED | GiftNetworkBridge is null");
                return;
            }

            Debug.Log("[DEPOSIT] Dependencies OK");

            if (!giftDepositSystem.TryDeposit(
                clientId,
                out DepositResult depositResult))
            {
                Debug.LogWarning(
                    $"[DEPOSIT] FAILED | TryDeposit returned false | ClientId={clientId}"
                );
                return;
            }
            if (depositResult == null)
            {
                Debug.Log("DepositResult is null");
                return;
            }
            if (!giftScoreSystem.TryCalculateDepositScore(
                depositResult,
                out int score))
            {
                Debug.LogWarning("[DEPOSIT] Failed to calculate score");
                return;
            }
            if (!giftScoreSystem.CanAddPlayerScore(clientId, score))
            {
                Debug.LogWarning("[DEPOSIT] Cannot add score");
                return;
            }
            if (!giftScoreSystem.TryGetDepositPopupData(
                depositResult,
                out DepositScorePopupData[] popupGiftScores,
                out DepositComboPopupData popupCombo))
            {
                Debug.LogWarning("[DEPOSIT] Cannot create popup data");
                return;
            }
            if (!giftDepositSystem.CommitDeposit(clientId))
            {
                Debug.LogError("[DEPOSIT] Commit failed");
                return;
            }
            if (!giftScoreSystem.TryAddPlayerScore(
                clientId,
                score,
                out int totalScore))
            {
                Debug.LogError("[DEPOSIT] Score update failed after commit");
                return;
            }

            Debug.Log(
                $"[DEPOSIT] SUCCESS | Client={clientId} | " +
                $"Earned={score} | Total={totalScore}"
            );

            if (!playerCarrySystem.TryCreateSnapshot(
                clientId,
                out PlayerCarrySnapshot playerCarrySnapshot))
            {
                Debug.LogError(
                    $"[DEPOSIT] FAILED | Could not create carry snapshot | ClientId={clientId}"
                );
                return;
            }
            if (!roomManager.TryGetRoomByClientId(clientId, out GameRoom room)) return;
            if (room == null) return;
            List<ulong> clientList = new();
            foreach(RoomPlayer roomPlayer in room.Players.Values)
            {
                if(roomPlayer == null) continue;
                clientList.Add(roomPlayer.ClientId);
            }
            
            PlayerScoreSnapshot playerScoreSnapshot = new(clientId, totalScore);
            if (room.GameMode == GameMode.TEAM_2V2)
            {
                if (!room.Players.TryGetValue(clientId, out RoomPlayer player)) return;
                if (player == null) return;
                if (!giftScoreSystem.TryGetTeamScore(room, player.PlayerTeam, out int teamScore)) return;
                TeamScoreSnapshot teamScoreSnapshot = new(player.PlayerTeam, teamScore);
                giftNetworkBridge.SyncTeamScoreRpc(teamScoreSnapshot, giftNetworkBridge.RpcTarget.Group(clientList, RpcTargetUse.Temp));
            }
            giftNetworkBridge.SyncCarrySnapshotRpc(
                playerCarrySnapshot,
                giftNetworkBridge.RpcTarget.Single(
                    clientId,
                    RpcTargetUse.Temp
                )
            );
            giftNetworkBridge.SyncPlayerScoreRpc(playerScoreSnapshot, giftNetworkBridge.RpcTarget.Group(clientList, RpcTargetUse.Temp));
            Debug.Log(
    $"[POPUP SERVER] Sending | Client={clientId} | " +
    $"Gifts={popupGiftScores.Length} | " +
    $"Combo={popupCombo.BonusScore}"
);
            giftNetworkBridge.SyncDepositScorePopupRpc(popupGiftScores, popupCombo, giftNetworkBridge.RpcTarget.Single(clientId, RpcTargetUse.Temp));
        }

        public void SyncPlayerCarryAfterDeath(ulong clientId, GiftNetworkBridge giftNetworkBridge)
        {
            if (giftNetworkBridge == null || playerCarrySystem == null) return;

            if (!playerCarrySystem.TryCreateSnapshot(clientId, out PlayerCarrySnapshot snapshot)) return;

            giftNetworkBridge.SyncCarrySnapshotRpc(snapshot, giftNetworkBridge.RpcTarget.Single(clientId, RpcTargetUse.Temp));

            Debug.Log(
                $"[DEATH CARRY SYNC] Client={clientId}, Count={snapshot.Count}"
            );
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
                    out PlayerCarrySnapshot snapshot))
            {
                Debug.LogWarning(
                    $"[GIFT] TryPickUp FAILED | Client={clientId}, Gift={giftInstanceId}"
                );
                return;
            }

            bridge.SyncCarrySnapshotRpc(
                snapshot,
                bridge.RpcTarget.Single(
                    clientId,
                    RpcTargetUse.Temp
                )
            );

            Debug.Log(
                $"[GIFT] Pickup SUCCESS | Snapshot sent to Client={clientId}"
            );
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
    }
}
