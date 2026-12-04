using TrollArena.Shared.Item;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TrollArena.Client.Test
{
    public class NetworkBananaTest : NetworkBehaviour
    {
        [Header("Spawn Settings")]
        [SerializeField] private float spawnDistance = 2f;

        [Header("Ground Detection")]
        [SerializeField] private float raycastHeight = 2f;
        [SerializeField] private float raycastDistance = 5f;

        [Header("Prefabs")]
        [SerializeField] private NetworkObject bananaGiftPrefab;
        [SerializeField] private NetworkObject trapPrefab;

        [Header("Glove Test")]
        [SerializeField] private NetworkObject gloveGiftPrefab;

        [Header("Thunder Test")]
        [SerializeField] private NetworkObject thunderGiftPrefab;

        [Header("Magnet Test")]
        [SerializeField] private NetworkObject magnetGiftPrefab;
        [Header("Ice Gun Test")]
        [SerializeField] private NetworkObject iceGunGiftPrefab;
        [Header("Bomb Test")]
        [SerializeField] private NetworkObject bombGiftPrefab;
        [Header("Speed Up Test")]
        [SerializeField] private NetworkObject speedUpPrefab;
        [Header("Health Buff Test")]
        [SerializeField] private NetworkObject healthBuffPrefab;

        [Header("Shield Buff Test")]
        [SerializeField] private NetworkObject shieldBuffPrefab;
//        private bool CanDebugSpawn()
//        {
//#if UNITY_EDITOR || DEVELOPMENT_BUILD
//            return IsServer && IsSpawned;
//#else
//            return false;
//#endif
//        }

        private void Update()
        {
            if (!IsOwner || !IsSpawned || Keyboard.current == null) return;

            if (Keyboard.current.bKey.wasPressedThisFrame)
            {
                SpawnBananaGiftRpc();
            }
            if (Keyboard.current.tKey.wasPressedThisFrame)
            {
                SpawnTrapRpc();
            }
            if (Keyboard.current.gKey.wasPressedThisFrame)
            {
                SpawnGloveGiftRpc();
            }
            if (Keyboard.current.hKey.wasPressedThisFrame)
            {
                SpawnThunderTestRpc();
            }
            if (Keyboard.current.mKey.wasPressedThisFrame)
            {
                SpawnMagnetTestRpc();
            }
            // I: Spawn Ice Gun Pickup
            if (Keyboard.current.iKey.wasPressedThisFrame)
            {
                SpawnIceGunTestRpc();
            }
            // O: Spawn Bomb Pickup
            if (Keyboard.current.oKey.wasPressedThisFrame)
            {
                SpawnBombTestRpc();
            }
            // P: Spawn Speed Up
            if (Keyboard.current.pKey.wasPressedThisFrame)
            {
                SpawnSpeedUpTestRpc();
            }
            if (Keyboard.current.jKey.wasPressedThisFrame)
            {
                SpawnHealthBuffTestRpc();
            }
            if (Keyboard.current.kKey.wasPressedThisFrame)
            {
                SpawnShieldBuffTestRpc();
            }
        }
        [Rpc(SendTo.Server, RequireOwnership = true)]
        private void SpawnSpeedUpTestRpc(RpcParams rpcParams = default)
        {
            if (!(GetComponent<TrollArena.Shared.Player.NetworkPlayerMovement>()?.ServerCanAcceptGameplayInput(rpcParams.Receive.SenderClientId) ?? false)) return;
            //if (!CanDebugSpawn()) return;

            if (!IsServer)
                return;

            if (speedUpPrefab == null)
            {
                Debug.LogError("[SPEED UP TEST] Prefab is null");
                return;
            }

            Vector3 forward = transform.forward;
            forward.y = 0f;

            if (forward.sqrMagnitude < 0.001f)
                forward = Vector3.forward;

            forward.Normalize();

            Vector3 spawnPosition =
                transform.position +
                forward * spawnDistance +
                Vector3.up * 0.5f;

            NetworkObject powerUp = Instantiate(
                speedUpPrefab,
                spawnPosition,
                Quaternion.identity
            );

            powerUp.Spawn();

            Debug.Log(
                $"[SPEED UP TEST] Spawned | " +
                $"Player={OwnerClientId} | " +
                $"Position={spawnPosition}"
            );
        }
        [Rpc(SendTo.Server, RequireOwnership = true)]
        private void SpawnBananaGiftRpc(RpcParams rpcParams = default)
        {
            if (!(GetComponent<TrollArena.Shared.Player.NetworkPlayerMovement>()?.ServerCanAcceptGameplayInput(rpcParams.Receive.SenderClientId) ?? false)) return;
            //if (!CanDebugSpawn()) return;

            if (bananaGiftPrefab == null)
            {
                Debug.LogError("[BANANA TEST] Prefab is null");
                return;
            }

            Vector3 forward = transform.forward;
            forward.y = 0f;
            forward.Normalize();

            Vector3 spawnPosition =
                transform.position +
                forward * spawnDistance;

            NetworkObject gift = Instantiate(
                bananaGiftPrefab,
                spawnPosition,
                Quaternion.identity
            );

            gift.Spawn();

            Debug.Log("[BANANA TEST] Banana gift spawned");
        }

        [Rpc(SendTo.Server, RequireOwnership = true)]
        private void SpawnTrapRpc(RpcParams rpcParams = default)
        {
            if (!(GetComponent<TrollArena.Shared.Player.NetworkPlayerMovement>()?.ServerCanAcceptGameplayInput(rpcParams.Receive.SenderClientId) ?? false)) return;
            //if (!CanDebugSpawn()) return;

            if (trapPrefab == null)
            {
                Debug.LogError("[TRAP TEST] Trap prefab is null");
                return;
            }

            Vector3 forward = transform.forward;
            forward.y = 0f;

            if (forward.sqrMagnitude < 0.001f)
                forward = Vector3.forward;

            forward.Normalize();

            Vector3 desiredPosition =
                transform.position +
                forward * spawnDistance;

            Vector3 rayOrigin =
                desiredPosition + Vector3.up * raycastHeight;

            if (!Physics.Raycast(
                rayOrigin,
                Vector3.down,
                out RaycastHit hit,
                raycastDistance,
                ~0,
                QueryTriggerInteraction.Ignore))
            {
                Debug.LogWarning("[TRAP TEST] Ground not found");
                return;
            }

            NetworkObject trap = Instantiate(
                trapPrefab,
                hit.point,
                Quaternion.identity
            );

            NetworkTrap networkTrap =
                trap.GetComponent<NetworkTrap>();

            if (networkTrap == null)
            {
                Debug.LogError(
                    "[TRAP TEST] NetworkTrap component not found"
                );

                Destroy(trap.gameObject);
                return;
            }

            networkTrap.ServerInitialize(OwnerClientId);

            trap.Spawn();

            Debug.Log(
                $"[TRAP TEST] Trap spawned | " +
                $"Owner={OwnerClientId} | " +
                $"Position={hit.point}"
            );
        }
        [Rpc(SendTo.Server, RequireOwnership = true)]
        private void SpawnGloveGiftRpc(RpcParams rpcParams = default)
        {
            if (!(GetComponent<TrollArena.Shared.Player.NetworkPlayerMovement>()?.ServerCanAcceptGameplayInput(rpcParams.Receive.SenderClientId) ?? false)) return;
            //if (!CanDebugSpawn()) return;

            if (!IsServer)
                return;

            if (gloveGiftPrefab == null)
            {
                Debug.LogError("[GLOVE TEST] Glove gift prefab is null");
                return;
            }

            Vector3 forward = transform.forward;
            forward.y = 0f;

            if (forward.sqrMagnitude < 0.001f)
                forward = Vector3.forward;

            forward.Normalize();

            Vector3 spawnPosition =
                transform.position + forward * spawnDistance;

            NetworkObject gift = Instantiate(
                gloveGiftPrefab,
                spawnPosition,
                Quaternion.identity
            );

            gift.Spawn();

            Debug.Log(
                $"[GLOVE TEST] Glove gift spawned | " +
                $"Owner={OwnerClientId} | Position={spawnPosition}"
            );
        }
        [Rpc(SendTo.Server, RequireOwnership = true)]
        private void SpawnThunderTestRpc(RpcParams rpcParams = default)
        {
            if (!(GetComponent<TrollArena.Shared.Player.NetworkPlayerMovement>()?.ServerCanAcceptGameplayInput(rpcParams.Receive.SenderClientId) ?? false)) return;
            //if (!CanDebugSpawn()) return;

            if (!IsServer || thunderGiftPrefab == null)
                return;

            Vector3 spawnPosition =
                transform.position + transform.forward * 2f + Vector3.up * 0.5f;

            NetworkObject gift = Instantiate(
                thunderGiftPrefab,
                spawnPosition,
                Quaternion.identity
            );

            gift.Spawn();

            Debug.Log(
                $"[THUNDER TEST] Spawned Thunder Gift | Player={OwnerClientId}"
            );
        }
        [Rpc(SendTo.Server, RequireOwnership = true)]
        private void SpawnMagnetTestRpc(RpcParams rpcParams = default)
        {
            if (!(GetComponent<TrollArena.Shared.Player.NetworkPlayerMovement>()?.ServerCanAcceptGameplayInput(rpcParams.Receive.SenderClientId) ?? false)) return;
            //if (!CanDebugSpawn()) return;

            if (!IsServer)
                return;

            if (magnetGiftPrefab == null)
            {
                Debug.LogError("[MAGNET TEST] Magnet gift prefab is null");
                return;
            }

            Vector3 forward = transform.forward;
            forward.y = 0f;

            if (forward.sqrMagnitude < 0.001f)
                forward = Vector3.forward;

            forward.Normalize();

            Vector3 spawnPosition =
                transform.position +
                forward * spawnDistance +
                Vector3.up * 0.5f;

            NetworkObject gift = Instantiate(
                magnetGiftPrefab,
                spawnPosition,
                Quaternion.identity
            );

            gift.Spawn();

            Debug.Log(
                $"[MAGNET TEST] Magnet Pickup spawned | " +
                $"Player={OwnerClientId} | Position={spawnPosition}"
            );
        }
        [Rpc(SendTo.Server, RequireOwnership = true)]
        private void SpawnIceGunTestRpc(RpcParams rpcParams = default)
        {
            if (!(GetComponent<TrollArena.Shared.Player.NetworkPlayerMovement>()?.ServerCanAcceptGameplayInput(rpcParams.Receive.SenderClientId) ?? false)) return;
            //if (!CanDebugSpawn()) return;

            if (!IsServer)
                return;

            if (iceGunGiftPrefab == null)
            {
                Debug.LogError("[ICE GUN TEST] Ice Gun prefab is null");
                return;
            }

            Vector3 forward = transform.forward;
            forward.y = 0f;

            if (forward.sqrMagnitude < 0.001f)
                forward = Vector3.forward;

            forward.Normalize();

            Vector3 spawnPosition =
                transform.position +
                forward * spawnDistance +
                Vector3.up * 0.5f;

            NetworkObject gift = Instantiate(
                iceGunGiftPrefab,
                spawnPosition,
                Quaternion.identity
            );

            gift.Spawn();

            Debug.Log(
                $"[ICE GUN TEST] Ice Gun Pickup spawned | " +
                $"Player={OwnerClientId} | Position={spawnPosition}"
            );
        }
        [Rpc(SendTo.Server, RequireOwnership = true)]
        private void SpawnBombTestRpc(RpcParams rpcParams = default)
        {
            if (!(GetComponent<TrollArena.Shared.Player.NetworkPlayerMovement>()?.ServerCanAcceptGameplayInput(rpcParams.Receive.SenderClientId) ?? false)) return;
            //if (!CanDebugSpawn()) return;

            if (!IsServer)
                return;
            Debug.Log(
        $"[BOMB TEST] RPC received | " +
        $"IsServer={IsServer} | " +
        $"Player={OwnerClientId}"
    );
            if (bombGiftPrefab == null)
            {
                Debug.LogError("[BOMB TEST] Bomb gift prefab is null");
                return;
            }

            Vector3 forward = transform.forward;
            forward.y = 0f;

            if (forward.sqrMagnitude < 0.001f)
                forward = Vector3.forward;

            forward.Normalize();

            Vector3 spawnPosition =
                transform.position +
                forward * spawnDistance +
                Vector3.up * 0.5f;

            NetworkObject gift = Instantiate(
                bombGiftPrefab,
                spawnPosition,
                Quaternion.identity
            );

            gift.Spawn();

            Debug.Log(
                $"[BOMB TEST] Bomb Pickup spawned | " +
                $"Player={OwnerClientId} | Position={spawnPosition}"
            );
        }
        [Rpc(SendTo.Server, RequireOwnership = true)]
        private void SpawnHealthBuffTestRpc(RpcParams rpcParams = default)
        {
            if (!(GetComponent<TrollArena.Shared.Player.NetworkPlayerMovement>()?.ServerCanAcceptGameplayInput(rpcParams.Receive.SenderClientId) ?? false)) return;
            //if (!CanDebugSpawn()) return;

            ServerSpawnBuffForTest(healthBuffPrefab, "HEALTH");
        }

        [Rpc(SendTo.Server, RequireOwnership = true)]
        private void SpawnShieldBuffTestRpc(RpcParams rpcParams = default)
        {
            if (!(GetComponent<TrollArena.Shared.Player.NetworkPlayerMovement>()?.ServerCanAcceptGameplayInput(rpcParams.Receive.SenderClientId) ?? false)) return;
            //if (!CanDebugSpawn()) return;

            ServerSpawnBuffForTest(shieldBuffPrefab, "SHIELD");
        }

        private void ServerSpawnBuffForTest(NetworkObject prefab, string buffName)
        {
            if (!IsServer || !IsSpawned)
                return;

            if (prefab == null)
            {
                Debug.LogError($"[{buffName} TEST] Prefab is null");
                return;
            }

            Vector3 forward = transform.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.001f)
                forward = Vector3.forward;
            forward.Normalize();

            Vector3 spawnPosition = transform.position
                + forward * spawnDistance
                + Vector3.up * 0.5f;

            NetworkObject buff = Instantiate(prefab, spawnPosition, Quaternion.identity);
            buff.Spawn();

            Debug.Log($"[{buffName} TEST] Spawned | Player={OwnerClientId} | Position={spawnPosition}");
        }
    }
}