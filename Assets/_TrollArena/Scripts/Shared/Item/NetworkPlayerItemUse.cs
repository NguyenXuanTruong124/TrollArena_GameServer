
using System;
using System.Collections;
using TrollArena.Server.Gift;
using TrollArena.Server.Item;
using TrollArena.Shared.Combat;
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
        [SerializeField] private float bombHoldHeight = 1f;
        [SerializeField] private float bombThrowForce = 10f;
        [SerializeField] private float bombUpwardForce = 3f;

        [Header("Ice Gun")]
        [SerializeField] private NetworkObject iceProjectilePrefab;
        [SerializeField] private float iceGunOriginHeight = 1.2f;
        [SerializeField] private float iceProjectileSpawnDistance = 1f;
        [SerializeField] private float iceProjectileSpeed = 35f;

        [Header("Trap")]
        [SerializeField] private NetworkObject trapPrefab;
        [SerializeField] private float trapPlacementDistance = 3f;
        [SerializeField] private float trapRaycastHeight = 2f;
        [SerializeField] private float trapRaycastDistance = 5f;

        [Header("Banana")]
        [SerializeField] private NetworkObject bananaTrapPrefab;
        [SerializeField] private float bananaPlacementDistance = 2f;

        [Header("Boxing Glove")]
        [SerializeField] private float gloveRange = 2f;
        [SerializeField] private float gloveRadius = 0.8f;
        [SerializeField] private float gloveOriginHeight = 1f;
        [SerializeField] private LayerMask gloveHitMask = ~0;

        [Header("Thunder")]
        [SerializeField] private int thunderDamage = 40;
        [SerializeField] private float thunderStunDuration = 1.5f;

        [Header("Thunder VFX")]
        [SerializeField] private GameObject lightningVfxPrefab;
        [SerializeField] private float lightningHeightOffset = 0f;
        [SerializeField] private float lightningVfxLifetime = 2f;

        private NetworkPlayerInventory inventory;
        private NetworkObject activeBombObject;
        private NetworkBomb activeBomb;
        private Coroutine findBombCoroutine;
        private ServerMagnetSystem magnetSystem;

        public event Action<NetworkBomb> LocalBombCookStarted;
        public event Action LocalBombCookEnded;
        public event Action BombThrowAnimationReceived;


        private void Awake()
        {
            inventory = GetComponent<NetworkPlayerInventory>();
            magnetSystem = GetComponent<ServerMagnetSystem>();
        }
        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();

            if (IsServer && magnetSystem != null) magnetSystem.MagnetFinished += HandleMagnetFinished;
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
            if (!IsServer || !IsFiniteAimPoint(aimPoint))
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
                case ItemType.Banana:
                    ServerUseBanana(aimPoint);
                    break;
                case ItemType.BoxingGlove:
                    ServerUseBoxingGlove();
                    break;
                case ItemType.Thunder:
                    ServerUseThunder();
                    break;
                case ItemType.Magnet:
                    ServerUseMagnet();
                    break;
            }
        }

        [Rpc(
            SendTo.Server,
            RequireOwnership = true
        )]
        public void StartBombCookRpc(Vector3 aimPoint)
        {
            if (!IsServer || !IsFiniteAimPoint(aimPoint))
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
            if (!IsServer || !IsFiniteAimPoint(aimPoint))
                return;

            ServerThrowBomb(aimPoint);
        }


        private static bool IsFiniteAimPoint(Vector3 aimPoint)
        {
            return float.IsFinite(aimPoint.x)
                && float.IsFinite(aimPoint.y)
                && float.IsFinite(aimPoint.z);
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

        [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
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

        [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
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

            Vector3 spawnPosition = origin + direction * iceProjectileSpawnDistance;

            Quaternion spawnRotation = Quaternion.LookRotation(direction, Vector3.up);

            NetworkObject projectile = Instantiate(iceProjectilePrefab, spawnPosition, spawnRotation);

            NetworkIceProjectile networkProjectile = projectile.GetComponent<NetworkIceProjectile>();

            if (networkProjectile == null)
            {
                Debug.LogError(
                    "[ICE GUN] NetworkIceProjectile component not found."
                );

                Destroy(projectile.gameObject);
                return;
            }
            if (!inventory.ServerTryConsumeIceAmmo())
            {
                Destroy(projectile.gameObject);
                return;
            }
            projectile.Spawn();

            networkProjectile.ServerInitialize(OwnerClientId, direction * iceProjectileSpeed);
            CombatVfxNetwork.Instance?.ServerPlayGunFire(spawnPosition);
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
            NetworkCombatAudio audio = GetComponent<NetworkCombatAudio>();
            Debug.Log(
                $"[TRAP] Placed. " +
                $"Owner={OwnerClientId}, " +
                $"Position={hit.point}"
            );
        }
        private void ServerUseBanana(Vector3 aimPoint)
        {
            if (!IsServer || bananaTrapPrefab == null)
                return;

            if (!inventory.ServerHasEquippedItem(ItemType.Banana))
                return;

            Vector3 direction = aimPoint - transform.position;
            direction.y = 0f;

            if (direction.sqrMagnitude < 0.001f)
                direction = transform.forward;

            direction.Normalize();

            Vector3 desiredPosition =
                transform.position +
                direction * bananaPlacementDistance;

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
                Debug.LogWarning("[BANANA] No ground found.");
                return;
            }

            NetworkObject banana = Instantiate(
                bananaTrapPrefab,
                hit.point,
                Quaternion.identity
            );

            NetworkBananaTrap bananaTrap = banana.GetComponent<NetworkBananaTrap>();

            if (bananaTrap == null)
            {
                Debug.LogError(
                    "[BANANA] NetworkBananaTrap component missing."
                );

                Destroy(banana.gameObject);
                return;
            }

            if (!inventory.ServerTryConsumeEquippedItem(ItemType.Banana))
            {
                Destroy(banana.gameObject);
                return;
            }

            // NetworkTrap.ServerInitialize() được kế thừa.
            bananaTrap.ServerInitialize(OwnerClientId);

            banana.Spawn();
            NetworkCombatAudio audio = GetComponent<NetworkCombatAudio>();

            audio?.ServerPlaySound(
                CombatSoundType.BananaPlace,
                hit.point
            );
            Debug.Log(
                $"[BANANA] Placed | Owner={OwnerClientId} | " +
                $"Position={hit.point}"
            );
        }

        private void ServerUseBoxingGlove()
        {
            if (!IsServer || !IsSpawned)
                return;

            if (!inventory.ServerHasEquippedItem(ItemType.BoxingGlove))
                return;

            NetworkPlayerState attackerState =
                GetComponent<NetworkPlayerState>();

            if (attackerState == null ||
                !attackerState.IsAlive.Value ||
                attackerState.IsStunned.Value ||
                attackerState.IsInForcedMovement)
                return;

            Vector3 forward = transform.forward;
            forward.y = 0f;

            if (forward.sqrMagnitude < 0.001f)
                return;

            forward.Normalize();

            if (!inventory.ServerTryConsumeEquippedItem(ItemType.BoxingGlove))
                return;

            Vector3 origin = transform.position + Vector3.up * gloveOriginHeight;

            Vector3 hitCenter = origin + forward * gloveRange;
            NetworkPlayerCombatAnimation attackerAnimation = GetComponent<NetworkPlayerCombatAnimation>();
            attackerAnimation?.ServerPlayPunch();
            Collider[] hits = Physics.OverlapSphere(
                hitCenter,
                gloveRadius,
                gloveHitMask,
                QueryTriggerInteraction.Ignore
            );

            NetworkPlayerState closestTarget = null;
            float closestDistance = float.MaxValue;

            foreach (Collider hit in hits)
            {
                NetworkPlayerState target = hit.GetComponentInParent<NetworkPlayerState>();

                if (target == null ||
                    target == attackerState ||
                    !target.IsSpawned ||
                    !target.IsAlive.Value ||
                    target.IsShieldActive.Value)
                    continue;

                Vector3 direction =
                    target.transform.position - transform.position;

                direction.y = 0f;

                float distance = direction.magnitude;

                if (distance < 0.001f)
                    continue;

                // Chỉ đánh Player nằm phía trước.
                float dot = Vector3.Dot(forward, direction.normalized);

                if (dot <= 0.5f)
                    continue;

                if (distance < closestDistance)
                {
                    closestDistance = distance;
                    closestTarget = target;
                }
            }

            if (closestTarget == null)
            {
                Debug.Log($"[GLOVE] Miss | Attacker={OwnerClientId}");
                return;
            }

            Vector3 knockbackDirection = closestTarget.transform.position - transform.position;

            knockbackDirection.y = 0f;
            knockbackDirection.Normalize();

            IKnockbackReceiver receiver = null;

            foreach (MonoBehaviour component in
                     closestTarget.GetComponents<MonoBehaviour>())
            {
                if (component is IKnockbackReceiver candidate)
                {
                    receiver = candidate;
                    break;
                }
            }

            if (receiver == null)
            {
                Debug.LogWarning("[GLOVE] Knockback receiver not found.");
                return;
            }

            bool applied = receiver.ServerApplyKnockback(knockbackDirection);

            if (applied)
            {
                NetworkPlayerCombatAnimation targetAnimation = closestTarget.GetComponent<NetworkPlayerCombatAnimation>();

                targetAnimation?.ServerPlayHit();
                GiftNetworkHandler depositHandler = FindFirstObjectByType<GiftNetworkHandler>();

                if (depositHandler != null)
                {
                    depositHandler.ServerInterruptDeposit(
                        closestTarget.OwnerClientId,
                        "Glove"
                    );
                }
                NetworkCombatAudio audio = GetComponent<NetworkCombatAudio>();

                audio?.ServerPlaySound(
                    CombatSoundType.GlovePunch,
                    closestTarget.transform.position
                );
            }

            Debug.Log(
                $"[GLOVE] Punch | Attacker={OwnerClientId} | " +
                $"Victim={closestTarget.OwnerClientId} | " +
                $"KnockbackApplied={applied}"
            );
        }

        private void ServerUseThunder()
        {
            if (!IsServer || !IsSpawned) return;

            if (!inventory.ServerHasEquippedItem(ItemType.Thunder)) return;

            NetworkPlayerState attackerState = GetComponent<NetworkPlayerState>();

            if (attackerState == null ||
                !attackerState.IsAlive.Value ||
                attackerState.IsStunned.Value ||
                attackerState.IsInForcedMovement)
                return;

            if (!inventory.ServerTryConsumeEquippedItem(ItemType.Thunder)) return;

            int affectedCount = 0;
            foreach (var spawnedObject in NetworkManager.SpawnManager.SpawnedObjectsList)
            {
                if (spawnedObject == null || !spawnedObject.IsSpawned) continue;

                NetworkPlayerState targetState = spawnedObject.GetComponent<NetworkPlayerState>();

                NetworkPlayerHealth targetHealth = spawnedObject.GetComponent<NetworkPlayerHealth>();

                if (targetState == null || targetHealth == null) continue;

                if (spawnedObject == NetworkObject) continue;

                if (!targetState.IsAlive.Value || targetHealth.Health.Value <= 0) continue;

                targetHealth.ServerTakeDamage(thunderDamage);
                PlayThunderVfxRpc(targetState.transform.position);

                GiftNetworkHandler depositHandler = FindFirstObjectByType<GiftNetworkHandler>();

                if (depositHandler != null)
                {
                    depositHandler.ServerInterruptDeposit(
                        targetState.OwnerClientId,
                        "Thunder"
                    );
                }
                if (targetHealth.Health.Value > 0 && targetState.IsAlive.Value)
                {
                    targetState.ServerApplyThunderShock(thunderStunDuration);
                    NetworkCombatAudio audio = GetComponent<NetworkCombatAudio>();
                    if (audio == null) Debug.Log("AUDIO null");
                    if (audio != null) Debug.Log("AUDIO not null");
                    audio?.ServerPlaySound(
                        CombatSoundType.ThunderStrike,
                        targetState.transform.position
                    );
                }

                affectedCount++;

                Debug.Log(
                    $"[THUNDER] Hit | Attacker={OwnerClientId} | " +
                    $"Target={targetState.OwnerClientId} | " +
                    $"HP={targetHealth.Health.Value}"
                );
            }

            Debug.Log(
                $"[THUNDER] Used | Player={OwnerClientId} | " +
                $"Targets={affectedCount}"
            );
        }
        [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
        private void PlayThunderVfxRpc(Vector3 targetPosition)
        {
            if (lightningVfxPrefab == null)
            {
                Debug.LogWarning("[THUNDER VFX] Prefab not assigned.");
                return;
            }

            Vector3 spawnPosition =
                targetPosition + Vector3.up * lightningHeightOffset;

            GameObject effect = Instantiate(
                lightningVfxPrefab,
                spawnPosition,
                Quaternion.identity
            );

            ParticleSystem[] particles =
                effect.GetComponentsInChildren<ParticleSystem>();

            foreach (ParticleSystem particle in particles)
            {
                particle.Play();
            }

            Destroy(effect, lightningVfxLifetime);
        }

        private bool ServerUseMagnet()
        {
            if (!IsServer || !IsSpawned || magnetSystem == null) return false;

            if (!inventory.ServerHasEquippedItem(ItemType.Magnet)) return false;

            NetworkPlayerState playerState = GetComponent<NetworkPlayerState>();

            if (playerState == null || !playerState.IsAlive.Value || playerState.IsStunned.Value || playerState.IsInForcedMovement) return false;

            if (!magnetSystem.ServerActivateMagnet()) return false;

            Debug.Log($"[MAGNET] Started | Player={OwnerClientId}");

            return true;
        }

        private void HandleMagnetFinished()
        {
            if (!IsServer || inventory == null) return;

            bool consumed = inventory.ServerTryConsumeEquippedItem(ItemType.Magnet);

            Debug.Log(
                $"[MAGNET] Expired | Player={OwnerClientId} | Consumed={consumed}"
            );
        }
        public override void OnNetworkDespawn()
        {
            if (IsServer && magnetSystem != null) magnetSystem.MagnetFinished -= HandleMagnetFinished;

            base.OnNetworkDespawn();
        }

        [Rpc(SendTo.Server, RequireOwnership = true)]
        public void RequestBombThrowAnimationRpc()
        {
            if (!IsServer || !IsSpawned)
                return;

            if (activeBomb == null ||
                activeBombObject == null ||
                !activeBombObject.IsSpawned ||
                activeBomb.IsThrown ||
                activeBomb.IsExploded)
                return;

            PlayBombThrowAnimationRpc();
        }

        [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
        private void PlayBombThrowAnimationRpc()
        {
            BombThrowAnimationReceived?.Invoke();
        }
    }
}
