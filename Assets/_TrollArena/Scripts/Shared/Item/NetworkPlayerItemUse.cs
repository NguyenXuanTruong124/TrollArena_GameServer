
using System;
using System.Collections;
using TrollArena.Shared.Combat;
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
        [SerializeField] private float bombHoldHeight = 1f;
        [SerializeField] private float bombThrowForce = 10f;
        [SerializeField] private float bombUpwardForce = 3f;

        [Header("Ice Gun")]
        [SerializeField] private NetworkObject iceProjectilePrefab;
        [SerializeField] private float iceGunOriginHeight = 1.2f;
        [SerializeField] private float iceProjectileSpawnDistance = 1f;
        [SerializeField] private float iceProjectileSpeed = 12f;

        [Header("Trap")]
        [SerializeField] private NetworkObject trapPrefab;
        [SerializeField] private float trapPlacementDistance = 3f;
        [SerializeField] private float trapRaycastHeight = 2f;
        [SerializeField] private float trapRaycastDistance = 5f;

        private NetworkPlayerInventory inventory;
        private NetworkObject activeBombObject;
        private NetworkBomb activeBomb;
        private Coroutine findBombCoroutine;

        public event Action<NetworkBomb> LocalBombCookStarted;
        public event Action LocalBombCookEnded;


        private void Awake()
        {
            inventory = GetComponent<NetworkPlayerInventory>();
        }


        private void Update()
        {
            if (!IsServer)
                return;

            UpdateHeldBombPosition();
        }

        [Rpc(
            SendTo.Server,
            RequireOwnership = true
        )]
        public void UseEquippedItemRpc(Vector3 aimPoint)
        {
            if (!IsServer)
                return;

            ItemType equippedItem =
                inventory.GetEquippedItem();

            switch (equippedItem)
            {
                case ItemType.IceGun:
                    ServerUseIceGun(aimPoint);
                    break;

                case ItemType.Trap:
                    ServerUseTrap(aimPoint);
                    break;
            }
        }

        [Rpc(
            SendTo.Server,
            RequireOwnership = true
        )]
        public void StartBombCookRpc(Vector3 aimPoint)
        {
            if (!IsServer)
                return;

            ServerStartBombCook(aimPoint);
        }


        private void ServerStartBombCook(Vector3 aimPoint)
        {
            if (bombPrefab == null)
            {
                Debug.LogError(
                    "[BOMB] Bomb prefab not assigned."
                );
                return;
            }

            if (!inventory.ServerHasEquippedItem(
                    ItemType.Bomb))
            {
                return;
            }

            if (activeBombObject != null)
            {
                return;
            }

            Vector3 origin = transform.position + Vector3.up * bombHoldHeight;

            Vector3 direction = aimPoint - origin;

            if (direction.sqrMagnitude < 0.001f)
            {
                direction = transform.forward;
            }

            direction.Normalize();

            Vector3 spawnPosition = origin + direction * bombSpawnDistance;

            Quaternion spawnRotation = Quaternion.LookRotation(direction, Vector3.up);

            NetworkObject bombObject = Instantiate(bombPrefab, spawnPosition, spawnRotation);
            NetworkBomb bomb = bombObject.GetComponent<NetworkBomb>();

            if (bomb == null)
            {
                Destroy(bombObject.gameObject);
                return;
            }

            Rigidbody rb = bombObject.GetComponent<Rigidbody>();

            if (rb != null)
            {
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
                rb.isKinematic = true;
            }

            bombObject.Spawn();
            activeBombObject = bombObject;
            activeBomb = bomb;
            activeBomb.ServerExploded += HandleActiveBombExploded;
            bomb.ServerArm();
            BombCookStartedRpc(bombObject.NetworkObjectId);
            Debug.Log(
                $"[BOMB] Started cooking. " +
                $"Owner={OwnerClientId}"
            );
        }

        private void UpdateHeldBombPosition()
        {
            if (activeBombObject == null ||
                activeBomb == null)
            {
                return;
            }

            if (!activeBombObject.IsSpawned)
            {
                ClearActiveBomb();
                return;
            }

            if (activeBomb.IsExploded)
            {
                ClearActiveBomb();
                return;
            }

            if (activeBomb.IsThrown)
                return;

            Vector3 holdPosition =
                transform.position +
                Vector3.up * bombHoldHeight +
                transform.forward * bombSpawnDistance;

            activeBombObject.transform.position =
                holdPosition;
        }

        [Rpc(
            SendTo.Server,
            RequireOwnership = true
        )]
        public void ThrowBombRpc(Vector3 aimPoint)
        {
            if (!IsServer)
                return;

            ServerThrowBomb(aimPoint);
        }


        private void ServerThrowBomb(Vector3 aimPoint)
        {
            if (activeBombObject == null ||
                activeBomb == null)
            {
                return;
            }

            if (!activeBombObject.IsSpawned)
            {
                ClearActiveBomb();
                return;
            }

            if (activeBomb.IsExploded)
            {
                ClearActiveBomb();
                return;
            }

            if (!activeBomb.ServerMarkThrown())
            {
                return;
            }
            BombCookEndedRpc();
            Vector3 origin = activeBombObject.transform.position;

            Vector3 direction = aimPoint - origin;

            if (direction.sqrMagnitude < 0.001f)
            {
                direction = transform.forward;
            }

            direction.Normalize();

            Rigidbody rb = activeBombObject.GetComponent<Rigidbody>();

            if (rb != null)
            {
                rb.isKinematic = false;

                rb.linearVelocity = direction * bombThrowForce + Vector3.up * bombUpwardForce;
            }

            inventory.ServerTryConsumeEquippedItem(ItemType.Bomb);

            Debug.Log(
                $"[BOMB] Thrown. " +
                $"Owner={OwnerClientId}, " +
                $"Direction={direction}"
            );

            ClearActiveBomb();
        }

        [Rpc(
            SendTo.Server,
            RequireOwnership = true
        )]
        public void CancelBombCookRpc()
        {
            if (!IsServer)
                return;

            ServerCancelBombCook();
        }


        private void ServerCancelBombCook()
        {
            if (activeBombObject == null || activeBomb == null) return;

            if (!activeBombObject.IsSpawned)
            {
                ClearActiveBomb();
                return;
            }

            bool cancelled = activeBomb.ServerCancel();

            if (!cancelled) return;
            BombCookEndedRpc();
            Debug.Log(
                $"[BOMB] Cooking cancelled. " +
                $"Owner={OwnerClientId}"
            );
            ClearActiveBomb();
        }

        [Rpc(
    SendTo.Server,
    RequireOwnership = true
)]
        public void ToggleEquipSlotWithBombCancelRpc(int slot)
        {
            if (!IsServer) return;
            if (activeBomb != null &&
                activeBombObject != null &&
                activeBombObject.IsSpawned &&
                !activeBomb.IsThrown &&
                !activeBomb.IsExploded)
            {
                bool cancelled = activeBomb.ServerCancel();

                if (cancelled)
                {
                    BombCookEndedRpc();
                    ClearActiveBomb();
                }
            }
            inventory.ServerTryEquipSlot(slot);
        }
        private void ClearActiveBomb()
        {
            if (activeBomb != null)
            {
                activeBomb.ServerExploded -= HandleActiveBombExploded;
            }

            activeBombObject = null;
            activeBomb = null;
        }

        [Rpc(SendTo.Owner)]
        private void BombCookStartedRpc(ulong bombNetworkObjectId)
        {
            if (findBombCoroutine != null)
                StopCoroutine(findBombCoroutine);

            findBombCoroutine = StartCoroutine(
                WaitForBombSpawn(bombNetworkObjectId)
            );
        }

        private IEnumerator WaitForBombSpawn(ulong bombNetworkObjectId)
        {
            float timeout = 2f;
            float elapsed = 0f;

            while (elapsed < timeout)
            {
                if (NetworkManager != null &&
                    NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(
                        bombNetworkObjectId,
                        out NetworkObject bombObject))
                {
                    NetworkBomb bomb =
                        bombObject.GetComponent<NetworkBomb>();

                    if (bomb != null)
                    {
                        LocalBombCookStarted?.Invoke(bomb);

                        findBombCoroutine = null;
                        yield break;
                    }
                }

                elapsed += Time.deltaTime;
                yield return null;
            }

            Debug.LogWarning(
                $"[BOMB UI] Timeout waiting for Bomb {bombNetworkObjectId}"
            );

            findBombCoroutine = null;
        }

        [Rpc(SendTo.Owner)]
        private void BombCookEndedRpc()
        {
            if (findBombCoroutine != null)
            {
                StopCoroutine(findBombCoroutine);
                findBombCoroutine = null;
            }

            LocalBombCookEnded?.Invoke();
        }
        private void ServerUseIceGun(Vector3 aimPoint)
        {
            if (!IsServer) return;

            if (iceProjectilePrefab == null) return;

            if (!inventory.ServerHasEquippedItem(ItemType.IceGun)) return;

            Vector3 origin = transform.position + Vector3.up * iceGunOriginHeight;

            Vector3 direction = aimPoint - origin;

            if (direction.sqrMagnitude < 0.001f)
            {
                direction = transform.forward;
            }

            direction.Normalize();

            Vector3 spawnPosition =
                origin +
                direction * iceProjectileSpawnDistance;

            Quaternion spawnRotation =
                Quaternion.LookRotation(
                    direction,
                    Vector3.up
                );

            NetworkObject projectile =
                Instantiate(
                    iceProjectilePrefab,
                    spawnPosition,
                    spawnRotation
                );

            NetworkIceProjectile networkProjectile =
                projectile.GetComponent<NetworkIceProjectile>();

            if (networkProjectile == null)
            {
                Debug.LogError(
                    "[ICE GUN] NetworkIceProjectile component not found."
                );

                Destroy(projectile.gameObject);
                return;
            }

            projectile.Spawn();

            networkProjectile.ServerInitialize(
                OwnerClientId,
                direction * iceProjectileSpeed
            );
            CombatVfxNetwork.Instance?.ServerPlayGunFire(
    spawnPosition
);
            inventory.ServerTryConsumeEquippedItem(
                ItemType.IceGun
            );

            Debug.Log(
                $"[ICE GUN] Fired. " +
                $"Shooter={OwnerClientId}, " +
                $"Direction={direction}"
            );
        }

        private void HandleActiveBombExploded(NetworkBomb bomb)
        {
            if (!IsServer)
                return;

            if (activeBomb != bomb)
                return;

            if (!bomb.IsThrown)
            {
                bool consumed = inventory.ServerTryConsumeEquippedItem(ItemType.Bomb);
                BombCookEndedRpc();
            }

            ClearActiveBomb();
        }

        private void ServerUseTrap(Vector3 aimPoint)
        {
            if (!IsServer)
                return;

            if (trapPrefab == null)
            {
                Debug.LogError(
                    "[TRAP] Trap prefab not assigned."
                );
                return;
            }

            if (!inventory.ServerHasEquippedItem(
                    ItemType.Trap))
            {
                Debug.LogWarning(
                    "[TRAP] Trap is not equipped."
                );
                return;
            }

            Vector3 direction =
                aimPoint - transform.position;

            direction.y = 0f;

            if (direction.sqrMagnitude < 0.001f)
            {
                direction = transform.forward;
            }

            direction.Normalize();

            Vector3 desiredPosition =
                transform.position +
                direction * trapPlacementDistance;

            Vector3 rayOrigin =
                desiredPosition +
                Vector3.up * trapRaycastHeight;

            if (!Physics.Raycast(
                    rayOrigin,
                    Vector3.down,
                    out RaycastHit hit,
                    trapRaycastDistance,
                    ~0,
                    QueryTriggerInteraction.Ignore))
            {
                Debug.LogWarning(
                    $"[TRAP] No ground found at {desiredPosition}."
                );

                return;
            }

            if (!inventory.ServerTryConsumeEquippedItem(
                    ItemType.Trap))
            {
                return;
            }

            NetworkObject trap =
                Instantiate(
                    trapPrefab,
                    hit.point,
                    Quaternion.identity
                );

            NetworkTrap networkTrap =
                trap.GetComponent<NetworkTrap>();

            if (networkTrap == null)
            {
                Debug.LogError(
                    "[TRAP] NetworkTrap component not found."
                );

                Destroy(trap.gameObject);
                return;
            }

            networkTrap.ServerInitialize(
                OwnerClientId
            );

            trap.Spawn();

            Debug.Log(
                $"[TRAP] Placed. " +
                $"Owner={OwnerClientId}, " +
                $"Position={hit.point}"
            );
        }
    }
}