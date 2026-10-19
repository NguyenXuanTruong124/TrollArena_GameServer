using System;
using TrollArena.Shared.Player;
using Unity.Netcode;
using UnityEngine;

namespace TrollArena.Shared.Gift
{
    public class GiftNetworkBridge : NetworkBehaviour
    {
        public static event Action<int, ulong, GiftNetworkBridge> PickupGiftRequested;
        public static event Action<PlayerCarrySnapshot> CarrySnapshotReceived;
        public static event Action<ulong, GiftNetworkBridge> DepositRequested;
        public static event Action<PlayerScoreSnapshot> ScoreUpdated;
        public static event Action<TeamScoreSnapshot> TeamScoreUpdated;
        public static event Action<DepositScorePopupData[], DepositComboPopupData> DepositScorePopupReceived;

        [Rpc(SendTo.Server)]
        public void PickupGiftRequestRpc(
            int giftInstanceId,
            RpcParams rpcParams = default)
        {
            ulong senderClientId = rpcParams.Receive.SenderClientId;
            Debug.Log(
                $"Send pickup request to server " +
                $"Sender ={senderClientId} " +
                $"GiftId ={giftInstanceId}"
                );
            PickupGiftRequested?.Invoke(giftInstanceId, senderClientId, this);
        }

        [Rpc(SendTo.SpecifiedInParams)]
        public void SyncCarrySnapshotRpc(
            PlayerCarrySnapshot playerCarrySnapshot,
            RpcParams rpcParams)
        {
            Debug.Log(
        "[GIFT CLIENT] CarrySnapshotReceived invoked"
    );
            Debug.Log(
    $"[SERVER BEFORE RPC] " +
    $"Client={playerCarrySnapshot.ClientId} | " +
    $"Count={playerCarrySnapshot.Count}"
);
            for (int i = 0; i < playerCarrySnapshot.Count; i++)
            {
                CarriedGiftSnapshot gift =
                    playerCarrySnapshot.CarriedGiftSnapshots[i];

                Debug.Log(
                    $"[CARRY GIFT {i}] " +
                    $"GiftId={gift.GiftId} | " +
                    $"Type={gift.GiftType}"
                );
            }
            CarrySnapshotReceived?.Invoke(playerCarrySnapshot);
        }

        [Rpc(SendTo.Server)]
        public void DepositGiftRequestRpc(
            RpcParams rpcParams = default)
        {
            Debug.Log("Send deposit request to server");
            ulong senderClientId = rpcParams.Receive.SenderClientId;
            DepositRequested?.Invoke(senderClientId, this);
        }

        [Rpc(SendTo.SpecifiedInParams)]
        public void SyncPlayerScoreRpc(
            PlayerScoreSnapshot playerScoreSnapshot,
            RpcParams rpcParams = default)
        {
            ScoreUpdated?.Invoke(playerScoreSnapshot);
        }

        [Rpc(SendTo.SpecifiedInParams)]
        public void SyncTeamScoreRpc(
            TeamScoreSnapshot teamScoreSnapshot,
            RpcParams rpcParams = default)
        {
            TeamScoreUpdated?.Invoke(teamScoreSnapshot);
        }

        [Rpc(SendTo.SpecifiedInParams)]
        public void SyncDepositScorePopupRpc(
            DepositScorePopupData[] giftScores,
            DepositComboPopupData combo,
            RpcParams rpcParams = default)
        {
            DepositScorePopupReceived?.Invoke(giftScores, combo);
        }
    }
}
