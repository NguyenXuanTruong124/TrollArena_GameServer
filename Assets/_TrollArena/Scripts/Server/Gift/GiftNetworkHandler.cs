using System;
using TrollArena.Shared.Gift;
using Unity.Netcode;
using UnityEngine;

namespace TrollArena.Server.Gift
{
    public class GiftNetworkHandler : MonoBehaviour
    {
        [SerializeField] private GiftPickupSystem giftPickupSystem;
        private void OnEnable()
        {
            GiftNetworkBridge.PickupGiftRequested += HandlePickupGift;
        }

        private void OnDisable()
        {
            GiftNetworkBridge.PickupGiftRequested -= HandlePickupGift;
        }

        private void HandlePickupGift(
            int giftInstanceId,
            ulong clientId,
            GiftNetworkBridge bridge)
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
            bridge.PickupGiftResultRpc(playerCarrySnapshot, bridge.RpcTarget.Single(clientId, RpcTargetUse.Temp));
        }
    }
}
