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
        public static event Action<double, float> DepositStarted;
        public static event Action DepositCompleted;
        public static event Action DepositCancelled;
        public static event Action<ulong, GiftNetworkBridge> DepositCancelRequested;
        public static event Action<ulong, GiftNetworkBridge> ScoreSyncRequested;

        [Rpc(SendTo.Server)]
        public void RequestScoreSyncRpc(RpcParams rpcParams = default)
        {
            ulong senderClientId = rpcParams.Receive.SenderClientId;
            ScoreSyncRequested?.Invoke(senderClientId, this);
        }

        [Rpc(SendTo.Server)]
        public void PickupGiftRequestRpc(
            int giftInstanceId,
            RpcParams rpcParams = default)
        {
            ulong senderClientId = rpcParams.Receive.SenderClientId;
            PickupGiftRequested?.Invoke(giftInstanceId, senderClientId, this);
        }

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        public void SyncCarrySnapshotRpc(
            PlayerCarrySnapshot playerCarrySnapshot,
            RpcParams rpcParams)
        {
            for (int i = 0; i < playerCarrySnapshot.Count; i++)
            {
                CarriedGiftSnapshot gift = playerCarrySnapshot.CarriedGiftSnapshots[i];
            }
            CarrySnapshotReceived?.Invoke(playerCarrySnapshot);
        }

        [Rpc(SendTo.Server)]
        public void DepositGiftRequestRpc(
            RpcParams rpcParams = default)
        {
            Debug.Log("Send deposit request to server");
            ulong senderClientId = rpcParams.Receive.SenderClientId;
            Debug.Log(
        $"[DEPOSIT RPC] Received | " +
        $"Client={senderClientId} | " +
        $"Subscribers={DepositRequested?.GetInvocationList().Length ?? 0}"
    );
            DepositRequested?.Invoke(senderClientId, this);
        }

        [Rpc(SendTo.Server)]
        public void CancelDepositRequestRpc(
            RpcParams rpcParams = default)
        {
            ulong clientId = rpcParams.Receive.SenderClientId;

            DepositCancelRequested?.Invoke(clientId, this);
        }

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        public void SyncDepositStartedRpc(
            double startServerTime,
            float duration,
            RpcParams rpcParams = default)
        {
            DepositStarted?.Invoke(
                startServerTime,
                duration
            );
        }

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        public void SyncDepositCompletedRpc(
            RpcParams rpcParams = default)
        {
            DepositCompleted?.Invoke();
        }

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        public void SyncDepositCancelledRpc(
            RpcParams rpcParams = default)
        {
            DepositCancelled?.Invoke();
        }
        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        public void SyncPlayerScoreRpc(
            PlayerScoreSnapshot playerScoreSnapshot,
            RpcParams rpcParams = default)
        {
            ScoreUpdated?.Invoke(playerScoreSnapshot);
        }

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        public void SyncTeamScoreRpc(
            TeamScoreSnapshot teamScoreSnapshot,
            RpcParams rpcParams = default)
        {
            TeamScoreUpdated?.Invoke(teamScoreSnapshot);
        }

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        public void SyncDepositScorePopupRpc(
            DepositScorePopupData[] giftScores,
            DepositComboPopupData combo,
            RpcParams rpcParams = default)
        {
            DepositScorePopupReceived?.Invoke(giftScores, combo);
        }
    }
}
