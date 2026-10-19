using TrollArena.Shared.Player;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Playables;

namespace TrollArena.Shared.Item
{
    [RequireComponent(typeof(NetworkPlayerInventory))]
    public class NetworkPlayerItemInteraction : NetworkBehaviour
    {
        [SerializeField]
        private float pickupDistance = 2.5f;

        private NetworkPlayerInventory inventory;
        private NetworkPlayerState playerState;
        private void Awake()
        {
            inventory = GetComponent<NetworkPlayerInventory>();

            playerState = GetComponent<NetworkPlayerState>();

            if (playerState == null)
            {
                playerState = GetComponentInParent<NetworkPlayerState>();
            }

            if (playerState == null)
            {
                playerState = GetComponentInChildren<NetworkPlayerState>(true);
            }

            if (playerState == null)
            {
                Debug.LogError(
                    $"[ITEM PICKUP] NetworkPlayerState not found " +
                    $"on {gameObject.name} or its hierarchy"
                );
            }
        }
        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();

            if (IsServer)
            {
                NetworkPlayerPickupController.ServerItemPickupCompleted
                    += HandlePickupCompleted;
            }
        }

        public override void OnNetworkDespawn()
        {
            if (IsServer)
            {
                NetworkPlayerPickupController.ServerItemPickupCompleted
                    -= HandlePickupCompleted;
            }

            base.OnNetworkDespawn();
        }

        //[Rpc(
        //    SendTo.Server,
        //    RequireOwnership = true
        //)]
        //public void TryPickupItemRpc(
        //    NetworkObjectReference itemReference)
        //{
        //    if (!IsServer)
        //        return;

        //    if (!itemReference.TryGet(
        //            out NetworkObject itemNetworkObject))
        //    {
        //        return;
        //    }

        //    if (!itemNetworkObject.IsSpawned)
        //        return;

        //    NetworkWorldItem worldItem =
        //        itemNetworkObject.GetComponent<NetworkWorldItem>();

        //    if (worldItem == null)
        //        return;

        //    float distance =
        //        Vector3.Distance(
        //            transform.position,
        //            itemNetworkObject.transform.position
        //        );

        //    if (distance > pickupDistance)
        //    {
        //        Debug.LogWarning(
        //            $"[ITEM PICKUP] Rejected. " +
        //            $"Player={OwnerClientId}, " +
        //            $"Distance={distance:F2}"
        //        );

        //        return;
        //    }

        //    if (!inventory.ServerTryAddItem(
        //            worldItem.ItemType))
        //    {
        //        return;
        //    }

        //    Debug.Log(
        //        $"[ITEM PICKUP] " +
        //        $"Player={OwnerClientId} picked up " +
        //        $"{worldItem.ItemType}"
        //    );

        //    itemNetworkObject.Despawn(true);
        //}

        private void HandlePickupCompleted(
            ulong clientId,
            NetworkObjectReference itemReference)
        {
            Debug.Log(
        $"[ITEM HANDLER] Event received | Client={clientId}, Owner={OwnerClientId}"
    );

            if (!IsServer || OwnerClientId != clientId)
                return;

            if (!itemReference.TryGet(out NetworkObject itemObject))
            {
                Debug.LogWarning("[ITEM HANDLER] Cannot resolve Item");
                return;
            }

            ServerCompletePickup(itemObject);
        }

        public void ServerCompletePickup(NetworkObject itemObject)
        {
            Debug.Log($"[ITEM PICKUP] ServerCompletePickup called | Player={OwnerClientId}");

            if (!IsServer || itemObject == null || !itemObject.IsSpawned)
            {
                Debug.LogWarning("[ITEM PICKUP] Failed: Invalid item");
                return;
            }

            if (playerState == null)
            {
                Debug.LogWarning("[ITEM PICKUP] Failed: PlayerState null");
                return;
            }

            if (!playerState.IsAlive.Value)
            {
                Debug.LogWarning("[ITEM PICKUP] Failed: Player dead");
                return;
            }

            if (playerState.IsStunned.Value || playerState.IsInForcedMovement)
            {
                Debug.LogWarning("[ITEM PICKUP] Failed: Player stunned/forced movement");
                return;
            }

            NetworkWorldItem worldItem =
                itemObject.GetComponent<NetworkWorldItem>();

            if (worldItem == null)
            {
                Debug.LogWarning("[ITEM PICKUP] Failed: NetworkWorldItem null");
                return;
            }

            float distance = Vector3.Distance(
                transform.position,
                itemObject.transform.position
            );

            Debug.Log($"[ITEM PICKUP] Distance={distance:F2}, Max={pickupDistance}");

            if (distance > pickupDistance)
            {
                Debug.LogWarning("[ITEM PICKUP] Failed: Too far");
                return;
            }

            if (inventory == null)
            {
                Debug.LogWarning("[ITEM PICKUP] Failed: Inventory null");
                return;
            }

            if (!inventory.ServerTryAddItem(worldItem.ItemType))
            {
                Debug.LogWarning("[ITEM PICKUP] Failed: Inventory rejected item");
                return;
            }

            Debug.Log($"[ITEM PICKUP] SUCCESS | Player={OwnerClientId} | Item={worldItem.ItemType}");

            itemObject.Despawn(true);
        }
    }
}