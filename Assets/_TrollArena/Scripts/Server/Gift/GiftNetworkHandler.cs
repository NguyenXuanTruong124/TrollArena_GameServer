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
        private void OnEnable()
        {
            GiftNetworkBridge.PickupGiftRequested += HandlePickupGift;
            GiftNetworkBridge.DepositRequested += HandleDepositGift;
        }

        private void OnDisable()
        {
            GiftNetworkBridge.PickupGiftRequested -= HandlePickupGift;
            GiftNetworkBridge.DepositRequested -= HandleDepositGift;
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
            if (!giftScoreSystem.TryCalculateDepositScore(depositResult, out int score))
            {
                Debug.Log("Can not calculate score");
                return;
            }
            if(!giftScoreSystem.TryAddPlayerScore(clientId, score, out int totalScore))
            {
                return;
            }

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
    }
}
