using TrollArena.Shared.Player;
using Unity.Netcode;
using UnityEngine;

namespace TrollArena.Shared.Item
{
    [RequireComponent(typeof(NetworkPlayerInventory))]
    public class NetworkPlayerItemUse : NetworkBehaviour
    {
        [Header("Bomb")]
        [SerializeField] private NetworkObject bombPrefab;
        [SerializeField] private float bombSpawnDistance = 1.5f;
        [SerializeField] private float bombThrowForce = 10f;
        [SerializeField] private float bombUpwardForce = 3f;

        [Header("Ice Gun")]
        [SerializeField] private float iceGunRange = 20f;
        [SerializeField] private int iceGunDamage = 15;
        [SerializeField] private float iceGunOriginHeight = 1.2f;
        [SerializeField] private float iceGunSpeedMultiplier = 0.35f;
        [SerializeField] private float iceGunSlowDuration = 5f;

        private NetworkPlayerInventory inventory;

        private void Awake()
        {
            inventory = GetComponent<NetworkPlayerInventory>();
        }

        [Rpc(
            SendTo.Server,
            RequireOwnership = true
        )]
        public void UseEquippedItemRpc(Vector3 aimPoint)
        {
            if (!IsServer)
                return;

            ItemType equippedItem = inventory.GetEquippedItem();

            switch (equippedItem)
            {
                case ItemType.Bomb:
                    ServerUseBomb(aimPoint);
                    break;

                case ItemType.IceGun:
                    ServerUseIceGun(aimPoint);
                    break;

                case ItemType.Trap:
                    // sau
                    break;
            }
        }

        private void ServerUseBomb(Vector3 aimPoint)
        {
            if (!IsServer)
                return;

            if (bombPrefab == null)
                return;

            if (!inventory.ServerHasEquippedItem(ItemType.Bomb))
                return;

            Vector3 throwOrigin =
                transform.position +
                Vector3.up * 1f;

            Vector3 aimDirection =
                aimPoint - throwOrigin;

            if (aimDirection.sqrMagnitude < 0.001f)
                aimDirection = transform.forward;

            aimDirection.Normalize();

            Vector3 spawnPosition =
                throwOrigin +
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

            inventory.ServerTryConsumeEquippedItem(
                ItemType.Bomb
            );
        }

        private void ServerUseIceGun(Vector3 aimPoint)
        {
            if (!IsServer)
                return;

            if (!inventory.ServerHasEquippedItem(ItemType.IceGun))
                return;

            Vector3 origin =
                transform.position +
                Vector3.up * iceGunOriginHeight;

            Vector3 direction =
                aimPoint - origin;

            if (direction.sqrMagnitude < 0.001f)
                return;

            direction.Normalize();

            if (Physics.Raycast(
                    origin,
                    direction,
                    out RaycastHit hit,
                    iceGunRange,
                    ~0,
                    QueryTriggerInteraction.Ignore))
            {
                NetworkPlayerHealth targetHealth =
                    hit.collider
                        .GetComponentInParent<NetworkPlayerHealth>();

                if (targetHealth != null &&
                    targetHealth.NetworkObjectId != NetworkObjectId)
                {
                    targetHealth.ServerTakeDamage(
                        iceGunDamage
                    );
                    NetworkPlayerState targetState =
                targetHealth.GetComponent<NetworkPlayerState>();

                    if (targetState != null)
                    {
                        targetState.ServerApplySlow(
                            iceGunSpeedMultiplier,
                            iceGunSlowDuration
                        );
                    }

                    Debug.Log(
                        $"[ICE GUN] " +
                        $"Shooter={OwnerClientId}, " +
                        $"Target={targetHealth.OwnerClientId}"
                    );
                }
            }

            inventory.ServerTryConsumeEquippedItem(
                ItemType.IceGun
            );
        }
    }
}