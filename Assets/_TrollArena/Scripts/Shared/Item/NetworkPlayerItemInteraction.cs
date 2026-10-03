using Unity.Netcode;
using UnityEngine;

namespace TrollArena.Shared.Item
{
    [RequireComponent(typeof(NetworkPlayerInventory))]
    public class NetworkPlayerItemInteraction : NetworkBehaviour
    {
        [SerializeField]
        private float pickupDistance = 2.5f;

        private NetworkPlayerInventory inventory;

        private void Awake()
        {
            inventory =
                GetComponent<NetworkPlayerInventory>();
        }

        [Rpc(
            SendTo.Server,
            RequireOwnership = true
        )]
        public void TryPickupItemRpc(
            NetworkObjectReference itemReference)
        {
            if (!IsServer)
                return;

            if (!itemReference.TryGet(
                    out NetworkObject itemNetworkObject))
            {
                return;
            }

            if (!itemNetworkObject.IsSpawned)
                return;

            NetworkWorldItem worldItem =
                itemNetworkObject.GetComponent<NetworkWorldItem>();

            if (worldItem == null)
                return;

            float distance =
                Vector3.Distance(
                    transform.position,
                    itemNetworkObject.transform.position
                );

            if (distance > pickupDistance)
            {
                Debug.LogWarning(
                    $"[ITEM PICKUP] Rejected. " +
                    $"Player={OwnerClientId}, " +
                    $"Distance={distance:F2}"
                );

                return;
            }

            if (!inventory.ServerTryAddItem(
                    worldItem.ItemType))
            {
                return;
            }

            Debug.Log(
                $"[ITEM PICKUP] " +
                $"Player={OwnerClientId} picked up " +
                $"{worldItem.ItemType}"
            );

            itemNetworkObject.Despawn(true);
        }
    }
}