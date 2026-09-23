using System;
using Unity.Netcode;
using UnityEngine;

namespace TrollArena.Shared.Gift
{
    public class GiftNetworkBridge : NetworkBehaviour
    {
        public static event Action<int, ulong, GiftNetworkBridge> PickupGiftRequested;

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
        public void PickupGiftResultRpc(
            PlayerCarrySnapshot playerCarrySnapshot,
            RpcParams rpcParams)
        {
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
        }
    }
}
