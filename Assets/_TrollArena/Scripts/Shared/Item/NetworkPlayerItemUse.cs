using Unity.Netcode;
using UnityEngine;

namespace TrollArena.Shared.Item
{
    [RequireComponent(typeof(NetworkPlayerInventory))]
    public class NetworkPlayerItemUse : NetworkBehaviour
    {
        [SerializeField]
        private NetworkObject bombPrefab;

        [SerializeField]
        private float bombSpawnDistance = 1.5f;

        [SerializeField]
        private float bombThrowForce = 10f;

        [SerializeField]
        private float bombUpwardForce = 3f;

        private NetworkPlayerInventory inventory;

        private void Awake()
        {
            inventory = GetComponent<NetworkPlayerInventory>();
        }

        [Rpc(
            SendTo.Server,
            RequireOwnership = true
        )]
        public void UseEquippedItemRpc(Vector3 aimDirection)
        {
            if (!IsServer)
                return;

            switch (inventory.EquippedItem.Value)
            {
                case ItemType.Bomb:
                    ServerUseBomb(aimDirection);
                    break;

                case ItemType.IceGun:
                    Debug.Log(
                        $"[ITEM USE] IceGun not implemented yet. " +
                        $"Player={OwnerClientId}"
                    );
                    break;

                case ItemType.Trap:
                    Debug.Log(
                        $"[ITEM USE] Trap not implemented yet. " +
                        $"Player={OwnerClientId}"
                    );
                    break;
            }
        }

        private void ServerUseBomb(Vector3 aimDirection)
        {
            if (!IsServer)
                return;

            if (bombPrefab == null)
            {
                Debug.LogError(
                    "[BOMB] Bomb prefab is not assigned."
                );

                return;
            }

            if (!inventory.ServerHasItem(ItemType.Bomb))
                return;

            // Không tin direction client gửi lên hoàn toàn.
            aimDirection.y = 0f;

            if (aimDirection.sqrMagnitude < 0.001f)
                aimDirection = transform.forward;

            aimDirection.Normalize();

            Vector3 spawnPosition =
                transform.position +
                Vector3.up * 1f +
                aimDirection * bombSpawnDistance;

            Quaternion spawnRotation =
                Quaternion.LookRotation(
                    aimDirection,
                    Vector3.up
                );

            NetworkObject bomb =
                Instantiate(
                    bombPrefab,
                    spawnPosition,
                    spawnRotation
                );

            bomb.Spawn();
            Rigidbody bombRigidbody =
    bomb.GetComponent<Rigidbody>();

            if (bombRigidbody != null)
            {
                Vector3 throwVelocity =
                    aimDirection * bombThrowForce +
                    Vector3.up * bombUpwardForce;

                bombRigidbody.linearVelocity =
                    throwVelocity;
            }

            inventory.ServerTryConsumeItem(
                ItemType.Bomb
            );

            Debug.Log(
                $"[BOMB] Player={OwnerClientId} " +
                $"spawned bomb at {spawnPosition}"
            );
        }
    }
}