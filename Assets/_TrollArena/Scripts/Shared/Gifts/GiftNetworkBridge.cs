using System;
using Unity.Netcode;
using UnityEngine;

namespace TrollArena.Shared.Gift
{
    public class GiftNetworkBridge : NetworkBehaviour
    {
        public static event Action<int, ulong> PickupGiftRequested;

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
            PickupGiftRequested?.Invoke(giftInstanceId, senderClientId);
        }
    }
}
